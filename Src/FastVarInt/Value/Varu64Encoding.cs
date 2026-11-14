using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// VARU64 tag-byte-framed unsigned 64-bit integer encoding. The first byte either stores values 0-247 directly or encodes the following big-endian payload length.
/// Reference: Aljoscha Meyer varu64-rs specification, https://github.com/AljoschaMeyer/varu64-rs
/// </summary>
public sealed class Varu64Encoding : IIntegerEncoding
{
    private Varu64Encoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Varu64Encoding Instance { get; } = new Varu64Encoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 9;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value) => value switch
    {
        < 248 => 1,
        < 256 => 2,
        < 65536 => 3,
        < 16777216 => 4,
        < 4294967296 => 5,
        < 1099511627776 => 6,
        < 281474976710656 => 7,
        < 72057594037927936 => 8,
        _ => 9
    };

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        if (value < 248)
        {
            destination[0] = (byte)value;
            return 1;
        }

        if (value < 256)
        {
            destination[0] = 248;
            EncodingHelper.WriteUInt64BE(value, 1, destination.Slice(1));
            return 2;
        }

        if (value < 65536)
        {
            destination[0] = 249;
            EncodingHelper.WriteUInt64BE(value, 2, destination.Slice(1));
            return 3;
        }

        if (value < 16777216)
        {
            WriteUInt32BigEndian(destination, (250U << 24) | (uint)value);
            return 4;
        }

        if (value < 4294967296)
        {
            destination[0] = 251;
            EncodingHelper.WriteUInt64BE(value, 4, destination.Slice(1));
            return 5;
        }

        if (value < 1099511627776)
        {
            destination[0] = 252;
            EncodingHelper.WriteUInt64BE(value, 5, destination.Slice(1));
            return 6;
        }

        if (value < 281474976710656)
        {
            destination[0] = 253;
            EncodingHelper.WriteUInt64BE(value, 6, destination.Slice(1));
            return 7;
        }

        if (value < 72057594037927936)
        {
            WriteUInt64BigEndian(destination, (254UL << 56) | value);
            return 8;
        }

        destination[0] = 255;
        EncodingHelper.WriteUInt64BE(value, 8, destination.Slice(1));
        return 9;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte tag = source[0];

        if (tag < 248)
        {
            value = tag;
            bytesRead = 1;
            return true;
        }

        int payloadLength = tag - 247;
        if (source.Length < 1 + payloadLength)
            return false;

        // A value that fits a shorter form is not canonical: its first payload byte is zero, or below 248 for a single byte.
        if (source[1] < (payloadLength == 1 ? 248 : 1))
            return false;

        value = EncodingHelper.ReadUInt64BE(source.Slice(1), payloadLength);
        bytesRead = 1 + payloadLength;
        return true;
    }
}