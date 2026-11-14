// The width selection is ported from FastPFor headers/fastpfor.h (f6afa88940365002b5d63e13dbf962fb53237b0e).
// Copyright Daniel Lemire. Apache-2.0; see THIRD-PARTY-NOTICES.txt.

using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;
using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;

namespace Genbox.FastVarInt.Block;

/// <summary>Encodes unsigned 32-bit arrays using FastPFOR: blocks of 128 values that store outliers separately. Compatible with <c>fastpfor128_codec</c> in the FastPFor C++ library.</summary>
public sealed class FastPForBlockEncoding : VariableByteTailBlockEncoding
{
    // Page layout, where each part starts on a 32-bit word:
    // - The offset of the metadata in words
    // - The packed low bits of every block
    // - The metadata length in bytes, then per block: bit width, exception count and, if there are exceptions, the widest width and their positions
    // - A bitmap with bit n - 1 set if there are exceptions with n high bits
    // - Per such n: the exception count, then the packed high bits. One high bit is always 1 and is not stored.
    private const int BlocksPerPage = 512;
    private const int ValuesPerPage = BlocksPerPage * ValuesPerBlock;

    private FastPForBlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static FastPForBlockEncoding Instance { get; } = new FastPForBlockEncoding();

    private protected override long GetMaxBlocksLength(int blockCount) => ((blockCount / BlocksPerPage) * GetMaxPageLength(BlocksPerPage)) + GetMaxPageLength(blockCount % BlocksPerPage);

    private protected override bool TryEncodeBlocks(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int offset = 0;

        while (!values.IsEmpty)
        {
            ReadOnlySpan<uint> page = values.Slice(0, Math.Min(values.Length, ValuesPerPage));
            if (!TryEncodePage(page, destination.Slice(offset), out int pageLength))
                return false;

            values = values.Slice(page.Length);
            offset += pageLength;
        }

        bytesWritten = offset;
        return true;
    }

    private protected override bool TrySkipBlocks(ReadOnlySpan<byte> source, int blockCount, out int bytesRead)
    {
        bytesRead = 0;
        int offset = 0;
        Span<ExceptionStream> exceptions = stackalloc ExceptionStream[MaxBitWidth + 1];

        for (; blockCount > 0; blockCount -= BlocksPerPage)
        {
            if (!TryReadPageLayout(source.Slice(offset), exceptions, out _, out _, out int pageLength))
                return false;

            offset += pageLength;
        }

        bytesRead = offset;
        return true;
    }

    private protected override bool TryDecodeBlocks(ReadOnlySpan<byte> source, Span<uint> values, out int bytesRead)
    {
        bytesRead = 0;
        int offset = 0;

        while (!values.IsEmpty)
        {
            Span<uint> page = values.Slice(0, Math.Min(values.Length, ValuesPerPage));
            if (!TryDecodePage(source.Slice(offset), page, out int pageLength))
                return false;

            values = values.Slice(page.Length);
            offset += pageLength;
        }

        bytesRead = offset;
        return true;
    }

    // Exceptions are only used when they beat plain packing, so only rounding them up to words can add to the size of the plain blocks.
    // Every block adds exceptions of at most one width, and each width needs a count and up to one partly filled word.
    private static long GetMaxPageLength(int blockCount)
    {
        if (blockCount == 0)
            return 0;

        int blocksAndMetadata = RoundUpToWord((blockCount * (2 + (ValuesPerBlock * sizeof(uint)))) + 3);
        return (3 * sizeof(uint)) + blocksAndMetadata + (Math.Min(blockCount, MaxBitWidth - 1) * 2 * sizeof(uint));
    }

    private static bool TryEncodePage(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;

        int blockCount = values.Length / ValuesPerBlock;
        Span<BlockWidths> blocks = stackalloc BlockWidths[blockCount];
        Span<int> exceptionCounts = stackalloc int[MaxBitWidth + 1];
        exceptionCounts.Clear();
        int packedLength = 0;
        int metadataLength = 0;

        for (int block = 0; block < blockCount; block++)
        {
            BlockWidths widths = SelectBitWidth(values.Slice(block * ValuesPerBlock, ValuesPerBlock));
            blocks[block] = widths;
            packedLength += GetPackedByteLength(widths.BitWidth, ValuesPerBlock);
            metadataLength += widths.ExceptionCount == 0 ? 2 : 3 + widths.ExceptionCount;
            exceptionCounts[widths.WidestWidth - widths.BitWidth] += widths.ExceptionCount;
        }

        int metadataOffset = sizeof(uint) + packedLength;
        int bitmapOffset = metadataOffset + sizeof(uint) + RoundUpToWord(metadataLength);
        int length = bitmapOffset + sizeof(uint);
        uint bitmap = 0;
        Span<BitStream> exceptions = stackalloc BitStream[MaxBitWidth + 1];

        for (int width = 2; width <= MaxBitWidth; width++)
        {
            if (exceptionCounts[width] == 0)
                continue;

            bitmap |= 1U << (width - 1);
            exceptions[width] = new BitStream(length + sizeof(uint));
            length += sizeof(uint) + (int)GetExceptionLength(exceptionCounts[width], width);
        }

        if (destination.Length < length)
            return false;

        WriteUInt32LittleEndian(destination, (uint)(metadataOffset / sizeof(uint)));
        WriteUInt32LittleEndian(destination.Slice(metadataOffset), (uint)metadataLength);
        WriteUInt32LittleEndian(destination.Slice(bitmapOffset), bitmap);

        for (int width = 2; width <= MaxBitWidth; width++)
        {
            if (exceptionCounts[width] != 0)
                WriteUInt32LittleEndian(destination.Slice(exceptions[width].Offset - sizeof(uint)), (uint)exceptionCounts[width]);
        }

        int packedOffset = sizeof(uint);
        Span<byte> metadata = destination.Slice(metadataOffset + sizeof(uint), bitmapOffset - metadataOffset - sizeof(uint));
        int index = 0;

        for (int block = 0; block < blockCount; block++)
        {
            ReadOnlySpan<uint> blockValues = values.Slice(block * ValuesPerBlock, ValuesPerBlock);
            BlockWidths widths = blocks[block];
            int byteLength = GetPackedByteLength(widths.BitWidth, ValuesPerBlock);
            Pack(blockValues, widths.BitWidth, destination.Slice(packedOffset, byteLength));
            packedOffset += byteLength;

            metadata[index++] = widths.BitWidth;
            metadata[index++] = widths.ExceptionCount;
            if (widths.ExceptionCount == 0)
                continue;

            metadata[index++] = widths.WidestWidth;
            int highWidth = widths.WidestWidth - widths.BitWidth;

            for (int i = 0; i < blockValues.Length; i++)
            {
                uint high = blockValues[i] >> widths.BitWidth;
                if (high == 0)
                    continue;

                metadata[index++] = (byte)i;
                if (highWidth > 1)
                    exceptions[highWidth].Write(destination, high, highWidth);
            }
        }

        metadata.Slice(index).Clear();

        for (int width = 2; width <= MaxBitWidth; width++)
        {
            if (exceptionCounts[width] != 0)
                exceptions[width].Flush(destination);
        }

        bytesWritten = length;
        return true;
    }

    private static bool TryDecodePage(ReadOnlySpan<byte> source, Span<uint> values, out int bytesRead)
    {
        Span<ExceptionStream> exceptions = stackalloc ExceptionStream[MaxBitWidth + 1];
        if (!TryReadPageLayout(source, exceptions, out ReadOnlySpan<byte> packed, out ReadOnlySpan<byte> metadata, out bytesRead))
            return false;

        for (int start = 0; start < values.Length; start += ValuesPerBlock)
        {
            if (metadata.Length < 2)
                return false;

            int bitWidth = metadata[0];
            int exceptionCount = metadata[1];
            if (bitWidth > MaxBitWidth)
                return false;

            int byteLength = GetPackedByteLength(bitWidth, ValuesPerBlock);
            if (packed.Length < byteLength)
                return false;

            Span<uint> blockValues = values.Slice(start, ValuesPerBlock);
            Unpack(packed.Slice(0, byteLength), bitWidth, blockValues);
            packed = packed.Slice(byteLength);

            if (exceptionCount == 0)
            {
                metadata = metadata.Slice(2);
                continue;
            }

            if (metadata.Length < 3 + exceptionCount)
                return false;

            int highWidth = metadata[2] - bitWidth;
            if (metadata[2] > MaxBitWidth || highWidth < 1)
                return false;

            if (highWidth > 1)
            {
                if (exceptions[highWidth].Remaining < (uint)exceptionCount)
                    return false;

                exceptions[highWidth].Remaining -= (uint)exceptionCount;
            }

            for (int i = 0; i < exceptionCount; i++)
            {
                int position = metadata[3 + i];

                // High bits are never zero, so a value that already has some was patched before.
                if (position >= ValuesPerBlock || blockValues[position] >> bitWidth != 0)
                    return false;

                uint high = highWidth == 1 ? 1 : exceptions[highWidth].Bits.Read(source, highWidth);
                if (high == 0)
                    return false;

                blockValues[position] |= high << bitWidth;
            }

            metadata = metadata.Slice(3 + exceptionCount);
        }

        for (int width = 2; width <= MaxBitWidth; width++)
        {
            if (exceptions[width].Remaining != 0)
                return false;
        }

        return packed.IsEmpty && metadata.IsEmpty;
    }

    // Finds the parts of a page and checks that they are inside the source.
    private static bool TryReadPageLayout(ReadOnlySpan<byte> source, scoped Span<ExceptionStream> exceptions, out ReadOnlySpan<byte> packed, out ReadOnlySpan<byte> metadata, out int length)
    {
        packed = default;
        metadata = default;
        length = 0;

        if (source.Length < sizeof(uint))
            return false;

        long offset = ReadUInt32LittleEndian(source) * (long)sizeof(uint);
        if (offset < sizeof(uint) || offset + sizeof(uint) > source.Length)
            return false;

        int metadataOffset = (int)offset;
        uint metadataLength = ReadUInt32LittleEndian(source.Slice(metadataOffset));
        offset += sizeof(uint) + ((metadataLength + 3L) & ~3L);
        if (offset + sizeof(uint) > source.Length)
            return false;

        packed = source.Slice(sizeof(uint), metadataOffset - sizeof(uint));
        metadata = source.Slice(metadataOffset + sizeof(uint), (int)metadataLength);
        exceptions.Clear();
        uint bitmap = ReadUInt32LittleEndian(source.Slice((int)offset));
        offset += sizeof(uint);

        for (int width = 2; width <= MaxBitWidth; width++)
        {
            if ((bitmap & (1U << (width - 1))) == 0)
                continue;

            if (offset + sizeof(uint) > source.Length)
                return false;

            uint count = ReadUInt32LittleEndian(source.Slice((int)offset));
            offset += sizeof(uint);
            exceptions[width] = new ExceptionStream((int)offset, count);
            offset += GetExceptionLength(count, width);
            if (offset > source.Length)
                return false;
        }

        length = (int)offset;
        return true;
    }

    private static long GetExceptionLength(long count, int bitWidth) => (((count * bitWidth) + 31) / 32) * sizeof(uint);

    // The costs are estimates in bits. They decide the encoded bytes, so they must stay the same as upstream.
    private static BlockWidths SelectBitWidth(ReadOnlySpan<uint> values)
    {
        Span<int> histogram = stackalloc int[MaxBitWidth + 1];
        histogram.Clear();

        for (int i = 0; i < values.Length; i++)
            histogram[GetBitWidth(values[i])]++;

        int maxBitWidth = MaxBitWidth;
        while (histogram[maxBitWidth] == 0)
            maxBitWidth--;

        int bestBitWidth = maxBitWidth;
        int bestCost = maxBitWidth * ValuesPerBlock;
        int bestExceptionCount = 0;
        int exceptionCount = 0;

        for (int bitWidth = maxBitWidth - 1; bitWidth >= 0; bitWidth--)
        {
            exceptionCount += histogram[bitWidth + 1];
            int highWidth = maxBitWidth - bitWidth;

            // A position and the high bits per exception, and the widest width. A single high bit is not stored.
            int cost = (bitWidth * ValuesPerBlock) + (exceptionCount * (8 + (highWidth == 1 ? 0 : highWidth))) + 8;
            if (cost >= bestCost)
                continue;

            bestCost = cost;
            bestBitWidth = bitWidth;
            bestExceptionCount = exceptionCount;
        }

        return new BlockWidths((byte)bestBitWidth, (byte)bestExceptionCount, (byte)maxBitWidth);
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly struct BlockWidths(byte bitWidth, byte exceptionCount, byte widestWidth)
    {
        internal byte BitWidth { get; } = bitWidth;
        internal byte ExceptionCount { get; } = exceptionCount;
        internal byte WidestWidth { get; } = widestWidth;
    }

    [StructLayout(LayoutKind.Auto)]
    private struct ExceptionStream(int offset, uint count)
    {
        internal BitStream Bits = new BitStream(offset);
        internal uint Remaining = count;
    }

    // Packs values of one width a word at a time. The pages interleave many of these.
    [StructLayout(LayoutKind.Auto)]
    private struct BitStream(int offset)
    {
        private ulong _buffer;
        private int _bits;

        internal int Offset { get; private set; } = offset;

        internal void Write(Span<byte> destination, uint value, int bitWidth)
        {
            _buffer |= (ulong)value << _bits;
            _bits += bitWidth;
            if (_bits < 32)
                return;

            WriteWord(destination);
            _buffer >>= 32;
            _bits -= 32;
        }

        internal void Flush(Span<byte> destination)
        {
            if (_bits != 0)
                WriteWord(destination);
        }

        internal uint Read(ReadOnlySpan<byte> source, int bitWidth)
        {
            if (_bits < bitWidth)
            {
                _buffer |= (ulong)ReadUInt32LittleEndian(source.Slice(Offset)) << _bits;
                Offset += sizeof(uint);
                _bits += 32;
            }

            uint value = (uint)(_buffer & ((1UL << bitWidth) - 1UL));
            _buffer >>= bitWidth;
            _bits -= bitWidth;
            return value;
        }

        private void WriteWord(Span<byte> destination)
        {
            WriteUInt32LittleEndian(destination.Slice(Offset), unchecked((uint)_buffer));
            Offset += sizeof(uint);
        }
    }
}