namespace Genbox.FastVarInt.Helpers;

// Like LEB128, but the high bit marks the last byte of a value instead of the others. Zero bytes fill the last 32-bit word.
internal static class VariableByte
{
    internal static int GetMaxLength(int valueCount) => BlockEncodingHelper.RoundUpToWord(valueCount * 5);

    internal static int CountValues(ReadOnlySpan<byte> source)
    {
        int count = 0;
        for (int i = 0; i < source.Length; i++)
            count += source[i] >> 7;

        return count;
    }

    internal static bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int offset = 0;

        for (int i = 0; i < values.Length; i++)
        {
            uint value = values[i];
            if (destination.Length - offset < EncodingHelper.Get7BitEncodedLength(value))
                return false;

            while (value >= 0x80)
            {
                destination[offset++] = (byte)(value & 0x7f);
                value >>= 7;
            }

            destination[offset++] = (byte)(value | 0x80);
        }

        int length = BlockEncodingHelper.RoundUpToWord(offset);
        if (destination.Length < length)
            return false;

        destination.Slice(offset, length - offset).Clear();
        bytesWritten = length;
        return true;
    }

    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten)
    {
        valuesWritten = 0;
        int written = 0;
        uint value = 0;
        int shift = 0;

        for (int i = 0; i < source.Length; i++)
        {
            uint bits = source[i] & 0x7fU;

            // The fifth byte has room for four bits.
            if (shift > 28 || (shift == 28 && bits > 0x0f))
                return false;

            value |= bits << shift;
            shift += 7;

            if (source[i] < 0x80)
                continue;

            if (written == destination.Length)
                return false;

            destination[written++] = value;
            value = 0;
            shift = 0;
        }

        // Only the zero bytes that fill the last word can be left.
        if (value != 0 || shift > 3 * 7)
            return false;

        valuesWritten = written;
        return true;
    }
}