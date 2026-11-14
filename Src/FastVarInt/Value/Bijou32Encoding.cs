using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// bijou32 bijective offset u32 encoding with tag-byte framing and per-tier offsets.
/// Reference: Ink &amp; Switch bijou32 specification, https://github.com/inkandswitch/bijou/blob/bd61f821a5c0689f258dca355e472146930d3583/specs/bijou32.md.
/// </summary>
public sealed class Bijou32Encoding : IIntegerEncoding
{
    private const int TagThreshold = 252;

    private static readonly uint[] Offsets =
    [
        0U,
        252U,
        508U,
        66_044U,
        16_843_260U
    ];

    private Bijou32Encoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Bijou32Encoding Instance { get; } = new Bijou32Encoding();

    /// <inheritdoc />
    public ulong MaxValue => uint.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 5;

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is greater than <see cref="uint.MaxValue" />.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value)
    {
        if (value > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), value, "bijou32 supports values up to 2^32-1.");

        return GetEncodedLength((uint)value);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is greater than <see cref="uint.MaxValue" />.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        if (value > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), value, "bijou32 supports values up to 2^32-1.");

        return Encode((uint)value, destination);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        if (!TryDecode(source, out uint decoded, out bytesRead))
        {
            value = 0;
            return false;
        }

        value = decoded;
        return true;
    }

    /// <summary>Gets the encoded byte length of the value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(uint value)
    {
        if (value < TagThreshold)
            return 1;

        int tier = (39 - (int)uint.LeadingZeroCount(value)) / 8;
        return value < Offsets[tier] ? tier : tier + 1;
    }

    /// <summary>Writes a value into the destination and returns the byte count.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(uint value, Span<byte> destination)
    {
        if (value < TagThreshold)
        {
            destination[0] = (byte)value;
            return 1;
        }

        int length = GetEncodedLength(value);
        int tier = length - 1;
        destination[0] = (byte)((TagThreshold + tier) - 1);
        EncodingHelper.WriteUInt32BE(value - Offsets[tier], tier, destination.Slice(1));
        return length;
    }

    /// <summary>Attempts to decode a value and reports the source byte count consumed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out uint value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte tag = source[0];

        if (tag < TagThreshold)
        {
            value = tag;
            bytesRead = 1;
            return true;
        }

        return tag switch
        {
            0xfc => TryDecodeTier(source, 1, Offsets[1], out value, out bytesRead),
            0xfd => TryDecodeTier(source, 2, Offsets[2], out value, out bytesRead),
            0xfe => TryDecodeTier(source, 3, Offsets[3], out value, out bytesRead),
            _ => TryDecodeTier(source, 4, Offsets[4], out value, out bytesRead)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryDecodeTier(ReadOnlySpan<byte> source, int tier, uint offset, out uint value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;
        if (source.Length < tier + 1)
            return false;

        uint payload = EncodingHelper.ReadUInt32BE(source.Slice(1), tier);
        if (uint.MaxValue - offset < payload)
            return false;

        value = offset + payload;
        bytesRead = tier + 1;
        return true;
    }
}