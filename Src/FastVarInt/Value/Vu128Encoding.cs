// Ported from rust-vu128 vu128/vu128.rs (ba6dde03ca5164de3884c034b4081985e7fbe062).
// Copyright (c) 2024 John Millikin. 0BSD; see THIRD-PARTY-NOTICES.txt.

using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;
using static System.Buffers.Binary.BinaryPrimitives;
using static System.Runtime.CompilerServices.Unsafe;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// vu128 efficient variable-length integer encoding. Vu128 supports up to u128 bit, but this implementation is limited to u64 values.
/// Values in the range [0, 2^7) are encoded as a single byte with the same bits as the original value. The MSB is zero.
/// Values in the range [2^7, 2^28) are encoded as a unary length prefix, followed by (length*7) bits in little endian order.
/// Values in the range [2^28, 2^64) are encoded as a binary length prefix, followed by payload bytes, in little-endian order.
/// Reference: John Millikin, vu128: Efficient variable-length integers, https://john-millikin.com/vu128-efficient-variable-length-integers
/// Ported from rust-vu128 at ba6dde0, https://github.com/jmillikin/rust-vu128/tree/ba6dde03ca5164de3884c034b4081985e7fbe062
/// </summary>
public sealed class Vu128Encoding : IIntegerEncoding
{
    /// <summary>The maximum byte count for an encoded unsigned 32-bit value.</summary>
    public const int MaxUInt32EncodedLength = 5;

    private Vu128Encoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Vu128Encoding Instance { get; } = new Vu128Encoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 9;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value)
    {
        if (value <= uint.MaxValue)
            return GetEncodedLength((uint)value);

        const int LenMask = 0b111;
        int len = ((int)ulong.LeadingZeroCount(value) >> 3) ^ LenMask;
        return len + 2;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        if (value <= uint.MaxValue)
            return Encode((uint)value, destination);

        int len = ((int)ulong.LeadingZeroCount(value) >> 3) ^ 0b111;
        destination[0] = (byte)(0xf0 | len);
        EncodingHelper.WriteUInt64LE(value, len + 1, destination.Slice(1));
        return len + 2;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte first = source[0];

        if ((first & 0x80) == 0)
        {
            value = first;
            bytesRead = 1;
            return true;
        }

        if (first < 0xf0)
        {
            if ((first & 0x40) == 0)
            {
                if (source.Length < 2)
                    return false;

                value = ((ulong)source[1] << 6) | (first & 0x3fUL);
                bytesRead = 2;
                return true;
            }

            if ((first & 0x20) == 0)
            {
                if (source.Length < 3)
                    return false;

                value = ((ulong)source[2] << 13) | ((ulong)source[1] << 5) | (first & 0x1fUL);
                bytesRead = 3;
                return true;
            }

            if (source.Length < 4)
                return false;

            value = ((ulong)source[3] << 20) | ((ulong)source[2] << 12) | ((ulong)source[1] << 4) | (first & 0x0fUL);
            bytesRead = 4;
            return true;
        }

        int len = first & 0x0f;
        if (len > 7)
            return false;

        int length = len + 2;
        if (source.Length < length)
            return false;

        value = EncodingHelper.ReadUInt64LE(source.Slice(1), len + 1);

        bytesRead = length;
        return true;
    }

    /// <summary>Gets the encoded byte length of the value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(uint value)
    {
        switch (value)
        {
            case < 0x80:
                return 1;
            case < 0x4000:
                return 2;
            case < 0x200000:
                return 3;
            case < 0x10000000:
                return 4;
        }

        return MaxUInt32EncodedLength;
    }

    /// <summary>Gets the encoded byte length of the value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(float value) => GetEncodedLength(ReverseEndianness(ReadUnaligned<uint>(ref As<float, byte>(ref value))));

    /// <summary>Gets the encoded byte length of the value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(double value) => GetEncodedLength(ReverseEndianness(ReadUnaligned<ulong>(ref As<double, byte>(ref value))));

    /// <summary>Writes a value into the destination and returns the byte count.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(uint value, Span<byte> destination)
    {
        unchecked
        {
            if (value < 0x80)
            {
                destination[0] = (byte)value;
                return 1;
            }

            if (value < 0x4000)
            {
                destination[0] = (byte)(0x80 | (value & 0x3f));
                destination[1] = (byte)(value >> 6);
                return 2;
            }

            if (value < 0x200000)
            {
                destination[0] = (byte)(0xc0 | (value & 0x1f));
                destination[1] = (byte)(value >> 5);
                destination[2] = (byte)(value >> 13);
                return 3;
            }

            if (value < 0x10000000)
            {
                WriteUInt32LittleEndian(destination, 0xe0 | (value & 0x0f) | ((value >> 4) << 8));
                return 4;
            }

            destination[0] = 0xf3;
            WriteUInt32LittleEndian(destination.Slice(1), value);
            return MaxUInt32EncodedLength;
        }
    }

    /// <summary>Writes a value into the destination and returns the byte count.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(float value, Span<byte> destination) => Encode(ReverseEndianness(ReadUnaligned<uint>(ref As<float, byte>(ref value))), destination);

    /// <summary>Writes a value into the destination and returns the byte count.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(double value, Span<byte> destination) => Encode(ReverseEndianness(ReadUnaligned<ulong>(ref As<double, byte>(ref value))), destination);

    /// <summary>Attempts to decode a value and reports the source byte count consumed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out uint value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte first = source[0];

        if ((first & 0x80) == 0)
        {
            value = first;
            bytesRead = 1;
            return true;
        }

        if (first < 0xf0)
        {
            if ((first & 0x40) == 0)
            {
                if (source.Length < 2)
                    return false;

                value = ((uint)source[1] << 6) | (first & 0x3fU);
                bytesRead = 2;
                return true;
            }

            if ((first & 0x20) == 0)
            {
                if (source.Length < 3)
                    return false;

                value = ((uint)source[2] << 13) | ((uint)source[1] << 5) | (first & 0x1fU);
                bytesRead = 3;
                return true;
            }

            if (source.Length < 4)
                return false;

            value = ((uint)source[3] << 20) | ((uint)source[2] << 12) | ((uint)source[1] << 4) | (first & 0x0fU);
            bytesRead = 4;
            return true;
        }

        int len = first & 0x0f;
        if (len > 7)
            return false;

        int length = len + 2;
        if (source.Length < length)
            return false;

        if (len > 3)
        {
            // vu128 permits over-long encodings, so accept zero-padded payloads that still fit in 32 bits.
            ulong wide = EncodingHelper.ReadUInt64LE(source.Slice(1), len + 1);
            if (wide > uint.MaxValue)
                return false;

            value = (uint)wide;
        }
        else
            value = EncodingHelper.ReadUInt32LE(source.Slice(1), len + 1);

        bytesRead = length;
        return true;
    }

    /// <summary>Attempts to decode a value and reports the source byte count consumed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out float value, out int bytesRead)
    {
        value = 0;
        if (!TryDecode(source, out uint bits, out bytesRead))
            return false;

        // Write the bits through an integer reference: loading them as a float quiets signaling NaNs on x87 (.NET Framework x86).
        As<float, uint>(ref value) = ReverseEndianness(bits);
        return true;
    }

    /// <summary>Attempts to decode a value and reports the source byte count consumed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out double value, out int bytesRead)
    {
        value = 0;
        if (!TryDecode(source, out ulong bits, out bytesRead))
            return false;

        As<double, ulong>(ref value) = ReverseEndianness(bits);
        return true;
    }
}