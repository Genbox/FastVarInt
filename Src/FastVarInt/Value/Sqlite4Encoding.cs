using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// SQLite4 varint: a 1-9 byte encoding whose first byte gives the length. Encoded values compare as bytes in the same order as the numbers, so they work as sorted keys.
/// It is not compatible with the SQLite3 varint in <see cref="SqliteEncoding" />.
/// Reference: SQLite4 Variable-Length Integers, https://sqlite.org/src4/doc/trunk/www/varint.wiki
/// </summary>
public sealed class Sqlite4Encoding : IIntegerEncoding
{
    // The first value of the 2, 3 and 4 byte forms.
    private const int TwoByteStart = 241;
    private const int ThreeByteStart = 2288;
    private const int FourByteStart = 67824;

    private Sqlite4Encoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Sqlite4Encoding Instance { get; } = new Sqlite4Encoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 9;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value) => value switch
    {
        < TwoByteStart => 1,
        < ThreeByteStart => 2,
        < FourByteStart => 3,
        _ => 1 + GetPayloadLength(value)
    };

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        if (value < TwoByteStart)
        {
            destination[0] = (byte)value;
            return 1;
        }

        if (value < ThreeByteStart)
        {
            uint offset = (uint)value - 240;
            destination[0] = (byte)(241 + (offset >> 8));
            destination[1] = unchecked((byte)offset);
            return 2;
        }

        if (value < FourByteStart)
        {
            destination[0] = 249;
            EncodingHelper.WriteUInt64BE(value - ThreeByteStart, 2, destination.Slice(1));
            return 3;
        }

        int length = GetPayloadLength(value);
        destination[0] = (byte)(247 + length);
        EncodingHelper.WriteUInt64BE(value, length, destination.Slice(1));
        return 1 + length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        int first = source[0];

        if (first < 241)
        {
            value = (ulong)first;
            bytesRead = 1;
            return true;
        }

        if (first < 249)
        {
            if (source.Length < 2)
                return false;

            value = (ulong)(240 + ((first - 241) << 8) + source[1]);
            bytesRead = 2;
            return true;
        }

        int length = first - 247;
        if (source.Length < 1 + length)
            return false;

        value = EncodingHelper.ReadUInt64BE(source.Slice(1), length);
        if (first == 249)
            value += ThreeByteStart;

        bytesRead = 1 + length;
        return true;
    }

    // Only for values from FourByteStart, which always need at least three payload bytes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetPayloadLength(ulong value) => (71 - (int)ulong.LeadingZeroCount(value)) / 8;
}