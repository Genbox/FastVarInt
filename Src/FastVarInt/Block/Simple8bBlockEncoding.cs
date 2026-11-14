using Genbox.FastVarInt.Abstracts;
using static System.Buffers.Binary.BinaryPrimitives;
using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;

namespace Genbox.FastVarInt.Block;

/// <summary>Encodes unsigned 32-bit arrays using Simple8b: as many values as fit in each 64-bit word, up to 240 zeros. Works well for small values with a few larger ones. Compatible with <c>simple8b_codec</c> in the FastPFor C++ library.</summary>
/// <remarks>The encoded data marks its own end, so the source can have other bytes after it.</remarks>
public sealed class Simple8bBlockEncoding : IIntegerBlockEncoding
{
    // Layout: a 32-bit value count, then 64-bit words. The top four bits of a word select how many values it has and their width.
    // The first value is in the highest bits. Only the last word can have fewer values.
    private const int PayloadBits = 60;
    private const int MaxValuesPerWord = 240;

    private Simple8bBlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Simple8bBlockEncoding Instance { get; } = new Simple8bBlockEncoding();

    private static ReadOnlySpan<byte> ValueCounts => [240, 120, 60, 30, 20, 15, 12, 10, 8, 7, 6, 5, 4, 3, 2, 1];
    private static ReadOnlySpan<byte> BitWidths => [0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 15, 20, 30, 60];

    /// <inheritdoc />
    public int GetMaxEncodedLength(int valueCount) => ToMaxLength(valueCount, sizeof(uint) + ((long)valueCount * sizeof(ulong)));

    /// <inheritdoc />
    public bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;

        if (!TryWriteUInt32LittleEndian(destination, (uint)values.Length))
            return false;

        int offset = sizeof(uint);

        while (!values.IsEmpty)
        {
            int selector = SelectWord(values);
            int count = Math.Min(ValueCounts[selector], values.Length);
            int bitWidth = BitWidths[selector];
            ulong word = (ulong)selector << PayloadBits;

            if (bitWidth != 0)
            {
                int shift = PayloadBits;

                for (int i = 0; i < count; i++)
                {
                    shift -= bitWidth;
                    word |= (ulong)values[i] << shift;
                }
            }

            if (!TryWriteUInt64LittleEndian(destination.Slice(offset), word))
                return false;

            offset += sizeof(ulong);
            values = values.Slice(count);
        }

        bytesWritten = offset;
        return true;
    }

    /// <inheritdoc />
    public bool TryGetValueCount(ReadOnlySpan<byte> source, out int valueCount)
    {
        valueCount = 0;

        if (!TryReadUInt32LittleEndian(source, out uint count) || count > int.MaxValue || count > ((source.Length - sizeof(uint)) / sizeof(ulong)) * (long)MaxValuesPerWord)
            return false;

        valueCount = (int)count;
        return true;
    }

    /// <inheritdoc />
    public bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten, out int bytesRead)
    {
        valuesWritten = 0;
        bytesRead = 0;

        if (!TryGetValueCount(source, out int valueCount) || destination.Length < valueCount)
            return false;

        Span<uint> remaining = destination.Slice(0, valueCount);
        int offset = sizeof(uint);

        while (!remaining.IsEmpty)
        {
            if (!TryReadUInt64LittleEndian(source.Slice(offset), out ulong word))
                return false;

            offset += sizeof(ulong);
            int selector = (int)(word >> PayloadBits);
            int bitWidth = BitWidths[selector];
            Span<uint> values = remaining.Slice(0, Math.Min(ValueCounts[selector], remaining.Length));
            remaining = remaining.Slice(values.Length);

            if (bitWidth == 0)
            {
                values.Clear();
                continue;
            }

            ulong mask = (1UL << bitWidth) - 1UL;

            // Only the widest form has room for values above 32 bits.
            if (bitWidth == PayloadBits && (word & mask) > uint.MaxValue)
                return false;

            int shift = PayloadBits;

            for (int i = 0; i < values.Length; i++)
            {
                shift -= bitWidth;
                values[i] = (uint)((word >> shift) & mask);
            }
        }

        valuesWritten = valueCount;
        bytesRead = offset;
        return true;
    }

    // Finds the word with the most values. The candidates are ordered by width, so a value that does not fit only moves the choice forward.
    private static int SelectWord(ReadOnlySpan<uint> values)
    {
        int selector = 0;

        for (int i = 0; i < Math.Min(ValueCounts[selector], values.Length); i++)
        {
            int bitWidth = GetBitWidth(values[i]);
            while (i < ValueCounts[selector] && bitWidth > BitWidths[selector])
                selector++;
        }

        return selector;
    }
}