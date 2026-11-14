using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;
using Genbox.FastVarInt.Value;
using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;

namespace Genbox.FastVarInt.Block;

/// <summary>
/// Encodes 32-bit arrays using DELTA_BINARY_PACKED from Apache Parquet: bit-packed differences between neighbours. Works well for sorted or slowly changing values.
/// The values are the bits of Parquet INT32 values, so <see cref="uint.MaxValue" /> is -1. INT64 columns are not supported.
/// See the <see href="https://github.com/apache/parquet-format/blob/master/Encodings.md#delta-encoding-delta_binary_packed--5">Apache Parquet DELTA_BINARY_PACKED specification</see>.
/// </summary>
/// <remarks>The encoded data marks its own end, so the source can have other bytes after it.</remarks>
public sealed class ParquetDeltaBlockEncoding : IIntegerBlockEncoding
{
    // Layout: block size, miniblocks per block, value count and first value, then the blocks.
    // A block has its smallest difference, one width byte per miniblock, and the miniblocks with what each difference is above the smallest.
    // The encoder writes the sizes that other writers use. The decoder takes any valid ones.
    private const int ValuesPerBlock = 128;
    private const int ValuesPerPack = 32;
    private const int PacksPerBlock = ValuesPerBlock / ValuesPerPack;

    private ParquetDeltaBlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static ParquetDeltaBlockEncoding Instance { get; } = new ParquetDeltaBlockEncoding();

    /// <inheritdoc />
    public int GetMaxEncodedLength(int valueCount)
    {
        // The block size takes two bytes, the miniblock count one, and every other number at most five.
        long deltas = Math.Max(0, valueCount - 1L);
        long blocks = ((deltas + ValuesPerBlock) - 1) / ValuesPerBlock;
        long packs = ((deltas + ValuesPerPack) - 1) / ValuesPerPack;
        return ToMaxLength(valueCount, 2 + 1 + 5 + 5 + (blocks * (5 + PacksPerBlock)) + (packs * ValuesPerPack * sizeof(uint)));
    }

    /// <inheritdoc />
    public bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int offset = 0;
        uint previous = values.IsEmpty ? 0 : values[0];

        if (!TryWriteVarint(ValuesPerBlock, destination, ref offset) || !TryWriteVarint(PacksPerBlock, destination, ref offset) || !TryWriteVarint((uint)values.Length, destination, ref offset) || !TryWriteVarint(ZigZag.Encode(unchecked((int)previous)), destination, ref offset))
            return false;

        Span<uint> deltas = stackalloc uint[ValuesPerBlock];

        int start = 1;

        while (start < values.Length)
        {
            ReadOnlySpan<uint> blockValues = values.Slice(start, Math.Min(ValuesPerBlock, values.Length - start));
            start += blockValues.Length;
            Delta.Encode(blockValues, deltas, previous);
            previous = blockValues[blockValues.Length - 1];

            int minDelta = int.MaxValue;
            for (int i = 0; i < blockValues.Length; i++)
                minDelta = Math.Min(minDelta, unchecked((int)deltas[i]));

            for (int i = 0; i < blockValues.Length; i++)
                deltas[i] = unchecked(deltas[i] - (uint)minDelta);

            // The last miniblock is filled up with zeros.
            deltas.Slice(blockValues.Length).Clear();

            if (!TryWriteVarint(ZigZag.Encode(minDelta), destination, ref offset) || destination.Length - offset < PacksPerBlock)
                return false;

            Span<byte> widths = destination.Slice(offset, PacksPerBlock);
            widths.Clear();
            offset += PacksPerBlock;

            for (int pack = 0; pack * ValuesPerPack < blockValues.Length; pack++)
            {
                ReadOnlySpan<uint> packValues = deltas.Slice(pack * ValuesPerPack, ValuesPerPack);
                int bitWidth = GetMaxBitWidth(packValues);
                int byteLength = GetPackedByteLength(bitWidth, ValuesPerPack);
                if (destination.Length - offset < byteLength)
                    return false;

                widths[pack] = (byte)bitWidth;
                Pack(packValues, bitWidth, destination.Slice(offset, byteLength));
                offset += byteLength;
            }
        }

        bytesWritten = offset;
        return true;
    }

    /// <inheritdoc />
    public bool TryGetValueCount(ReadOnlySpan<byte> source, out int valueCount) => TryReadHeader(source, out valueCount, out _, out _, out _, out _);

    /// <inheritdoc />
    public bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten, out int bytesRead)
    {
        valuesWritten = 0;
        bytesRead = 0;

        if (!TryReadHeader(source, out int valueCount, out int packsPerBlock, out int valuesPerPack, out uint previous, out int offset) || destination.Length < valueCount)
            return false;

        Span<uint> remaining = destination.Slice(0, valueCount);

        if (valueCount != 0)
        {
            remaining[0] = previous;
            remaining = remaining.Slice(1);
        }

        while (!remaining.IsEmpty)
        {
            // Some writers, such as DuckDB, calculate INT32 differences in 64 bits, so only the decoded difference can be cut to 32 bits.
            if (!Leb128Encoding.Instance.TryDecode(source.Slice(offset), out ulong encodedMinDelta, out int minDeltaLength))
                return false;

            offset += minDeltaLength;
            if (source.Length - offset < packsPerBlock)
                return false;

            uint minDelta = unchecked((uint)ZigZag.Decode(encodedMinDelta));
            ReadOnlySpan<byte> widths = source.Slice(offset, packsPerBlock);
            offset += packsPerBlock;

            // Widths after the last value can be anything, and have no data.
            for (int pack = 0; pack < widths.Length && !remaining.IsEmpty; pack++)
            {
                int bitWidth = widths[pack];
                long byteLength = (valuesPerPack / 8L) * bitWidth;
                if (bitWidth > MaxBitWidth || source.Length - offset < byteLength)
                    return false;

                Span<uint> packValues = remaining.Slice(0, Math.Min(valuesPerPack, remaining.Length));
                remaining = remaining.Slice(packValues.Length);
                Unpack(source.Slice(offset, (int)byteLength), bitWidth, packValues);
                offset += (int)byteLength;

                for (int i = 0; i < packValues.Length; i++)
                {
                    previous = unchecked(previous + minDelta + packValues[i]);
                    packValues[i] = previous;
                }
            }
        }

        valuesWritten = valueCount;
        bytesRead = offset;
        return true;
    }

    private static bool TryReadHeader(ReadOnlySpan<byte> source, out int valueCount, out int packsPerBlock, out int valuesPerPack, out uint firstValue, out int bytesRead)
    {
        valueCount = 0;
        packsPerBlock = 0;
        valuesPerPack = 0;
        firstValue = 0;
        bytesRead = 0;

        int offset = 0;
        if (!TryReadVarint(source, ref offset, out uint blockSize) || !TryReadVarint(source, ref offset, out uint packs) || !TryReadVarint(source, ref offset, out uint count) || !TryReadVarint(source, ref offset, out uint encodedFirst))
            return false;

        if (blockSize is 0 or > int.MaxValue || blockSize % 128 != 0 || packs == 0 || blockSize % packs != 0 || (blockSize / packs) % ValuesPerPack != 0 || count > int.MaxValue)
            return false;

        valueCount = (int)count;
        packsPerBlock = (int)packs;
        valuesPerPack = (int)(blockSize / packs);
        firstValue = unchecked((uint)ZigZag.Decode(encodedFirst));
        bytesRead = offset;
        return true;
    }

    private static bool TryWriteVarint(uint value, Span<byte> destination, ref int offset)
    {
        if (destination.Length - offset < EncodingHelper.Get7BitEncodedLength(value))
            return false;

        offset += Leb128Encoding.Instance.Encode(value, destination.Slice(offset));
        return true;
    }

    private static bool TryReadVarint(ReadOnlySpan<byte> source, ref int offset, out uint value)
    {
        bool success = Leb128Encoding.Instance.TryDecode(source.Slice(offset), out value, out int bytesRead);
        offset += bytesRead;
        return success;
    }
}