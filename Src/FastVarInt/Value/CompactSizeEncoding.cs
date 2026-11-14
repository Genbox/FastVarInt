using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// Bitcoin CompactSize encoding. Values below 253 take one byte; larger ones follow a marker byte as a 2, 4 or 8 byte little-endian integer.
/// Like Bitcoin Core, the decoder rejects values that are longer than necessary. Its separate 32 MiB limit on sizes is not applied.
/// Reference: Bitcoin Core src/serialize.h, https://github.com/bitcoin/bitcoin/blob/v28.0/src/serialize.h
/// </summary>
public sealed class CompactSizeEncoding : IIntegerEncoding
{
    private CompactSizeEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static CompactSizeEncoding Instance { get; } = new CompactSizeEncoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 9;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value) => value switch
    {
        < 253 => 1,
        <= ushort.MaxValue => 3,
        <= uint.MaxValue => 5,
        _ => 9
    };

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        if (value < 253)
        {
            destination[0] = (byte)value;
            return 1;
        }

        if (value <= ushort.MaxValue)
        {
            destination[0] = 253;
            WriteUInt16LittleEndian(destination.Slice(1), (ushort)value);
            return 3;
        }

        if (value <= uint.MaxValue)
        {
            destination[0] = 254;
            WriteUInt32LittleEndian(destination.Slice(1), (uint)value);
            return 5;
        }

        destination[0] = 255;
        WriteUInt64LittleEndian(destination.Slice(1), value);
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

        ulong decoded;
        int length;

        switch (source[0])
        {
            case < 253:
                value = source[0];
                bytesRead = 1;
                return true;
            case 253:
                if (source.Length < 3)
                    return false;

                decoded = ReadUInt16LittleEndian(source.Slice(1));
                length = 3;
                break;
            case 254:
                if (source.Length < 5)
                    return false;

                decoded = ReadUInt32LittleEndian(source.Slice(1));
                length = 5;
                break;
            default:
                if (source.Length < 9)
                    return false;

                decoded = ReadUInt64LittleEndian(source.Slice(1));
                length = 9;
                break;
        }

        if (GetEncodedLength(decoded) != length)
            return false;

        value = decoded;
        bytesRead = length;
        return true;
    }
}