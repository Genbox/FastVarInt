using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;
#if NET8_0_OR_GREATER
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
#endif

namespace Genbox.FastVarInt.Block;

/// <summary>Encodes unsigned 32-bit arrays using BP128: blocks of 128 values with one bit width, interleaved over four lanes for SIMD. Compatible with <c>simdbinarypacking_codec</c> in the FastPFor C++ library.</summary>
public sealed class Bp128BlockEncoding : VariableByteTailBlockEncoding
{
    private const int Lanes = 4;
    private const int BlocksPerGroup = 16;
    private const int ValuesPerGroup = BlocksPerGroup * ValuesPerBlock;

    private Bp128BlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Bp128BlockEncoding Instance { get; } = new Bp128BlockEncoding();

    private protected override long GetMaxBlocksLength(int blockCount) => (((((long)blockCount + BlocksPerGroup) - 1) / BlocksPerGroup) * BlocksPerGroup) + ((long)blockCount * ValuesPerBlock * sizeof(uint));

    private protected override bool TryEncodeBlocks(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int offset = 0;

        while (!values.IsEmpty)
        {
            if (destination.Length - offset < BlocksPerGroup)
                return false;

            Span<byte> widths = destination.Slice(offset, BlocksPerGroup);
            widths.Clear();
            offset += BlocksPerGroup;
            ReadOnlySpan<uint> group = values.Slice(0, Math.Min(values.Length, ValuesPerGroup));
            values = values.Slice(group.Length);

            for (int block = 0; block < group.Length / ValuesPerBlock; block++)
            {
                ReadOnlySpan<uint> blockValues = group.Slice(block * ValuesPerBlock, ValuesPerBlock);
                int bitWidth = GetMaxBitWidth(blockValues);
                int byteLength = GetPackedByteLength(bitWidth, ValuesPerBlock);
                if (destination.Length - offset < byteLength)
                    return false;

                // Upstream puts the first of four widths in the top byte of a little-endian word.
                widths[block ^ 3] = (byte)bitWidth;
                PackBlock(blockValues, bitWidth, destination.Slice(offset, byteLength));
                offset += byteLength;
            }
        }

        bytesWritten = offset;
        return true;
    }

    private protected override bool TrySkipBlocks(ReadOnlySpan<byte> source, int blockCount, out int bytesRead)
    {
        bytesRead = 0;
        int offset = 0;

        for (; blockCount > 0; blockCount -= BlocksPerGroup)
        {
            if (source.Length - offset < BlocksPerGroup)
                return false;

            int widths = 0;
            for (int block = 0; block < Math.Min(BlocksPerGroup, blockCount); block++)
                widths += source[offset + (block ^ 3)];

            int length = BlocksPerGroup + GetPackedByteLength(widths, ValuesPerBlock);
            if (source.Length - offset < length)
                return false;

            offset += length;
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
            if (source.Length - offset < BlocksPerGroup)
                return false;

            ReadOnlySpan<byte> widths = source.Slice(offset, BlocksPerGroup);
            offset += BlocksPerGroup;
            Span<uint> group = values.Slice(0, Math.Min(values.Length, ValuesPerGroup));
            values = values.Slice(group.Length);

            for (int block = 0; block < group.Length / ValuesPerBlock; block++)
            {
                int bitWidth = widths[block ^ 3];
                int byteLength = GetPackedByteLength(bitWidth, ValuesPerBlock);
                if (bitWidth > MaxBitWidth || source.Length - offset < byteLength)
                    return false;

                UnpackBlock(source.Slice(offset, byteLength), bitWidth, group.Slice(block * ValuesPerBlock, ValuesPerBlock));
                offset += byteLength;
            }
        }

        bytesRead = offset;
        return true;
    }

    private static void PackBlock(ReadOnlySpan<uint> values, int bitWidth, Span<byte> destination)
    {
#if NET8_0_OR_GREATER
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian && bitWidth != 0)
        {
            ReadOnlySpan<Vector128<uint>> rows = MemoryMarshal.Cast<uint, Vector128<uint>>(values);
            Span<Vector128<uint>> words = MemoryMarshal.Cast<byte, Vector128<uint>>(destination);
            Vector128<uint> word = Vector128<uint>.Zero;
            int bits = 0;
            int index = 0;

            for (int i = 0; i < rows.Length; i++)
            {
                Vector128<uint> row = rows[i];
                word |= row << bits;
                bits += bitWidth;
                if (bits < 32)
                    continue;

                words[index++] = word;
                bits -= 32;

                // Vector shifts wrap at 32, so a full shift needs its own case.
                word = bits == 0 ? Vector128<uint>.Zero : row >>> (bitWidth - bits);
            }

            return;
        }
#endif

        PackLanes(values, bitWidth, destination, Lanes);
    }

    private static void UnpackBlock(ReadOnlySpan<byte> source, int bitWidth, Span<uint> values)
    {
#if NET8_0_OR_GREATER
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian && bitWidth != 0)
        {
            ReadOnlySpan<Vector128<uint>> words = MemoryMarshal.Cast<byte, Vector128<uint>>(source);
            Span<Vector128<uint>> rows = MemoryMarshal.Cast<uint, Vector128<uint>>(values);
            Vector128<uint> valueMask = Vector128.Create(uint.MaxValue >> (32 - bitWidth));
            Vector128<uint> word = words[0];
            int bits = 0;
            int index = 1;

            for (int i = 0; i < rows.Length; i++)
            {
                Vector128<uint> row = word >>> bits;
                bits += bitWidth;

                if (bits >= 32)
                {
                    bits -= 32;

                    // The last value ends exactly at the end of the last word.
                    if (index < words.Length)
                        word = words[index++];

                    if (bits != 0)
                        row |= word << (bitWidth - bits);
                }

                rows[i] = row & valueMask;
            }

            return;
        }
#endif

        UnpackLanes(source, bitWidth, values, Lanes);
    }
}