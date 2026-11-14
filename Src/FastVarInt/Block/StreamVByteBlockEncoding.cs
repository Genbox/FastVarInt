using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;
using static System.Buffers.Binary.BinaryPrimitives;
using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;
#if NET8_0_OR_GREATER
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace Genbox.FastVarInt.Block;

/// <summary>Encodes unsigned 32-bit arrays using Stream VByte: 1 to 4 bytes per value, with the lengths stored apart from the data. Works well for short arrays. Compatible with <c>streamvbyte_codec</c> in the FastPFor C++ library.</summary>
/// <remarks>The encoded data marks its own end, so the source can have other bytes after it.</remarks>
public sealed class StreamVByteBlockEncoding : IIntegerBlockEncoding
{
    // Layout: a 32-bit value count, one key byte per four values, the values, then zeros up to a 32-bit boundary.
    // A key has two bits per value, lowest first, with the byte length minus one.
    private const int ValuesPerKey = 4;

    private static readonly byte[] GroupLengths = CreateGroupLengths();
#if NET8_0_OR_GREATER
    private static readonly byte[] Shuffles = CreateShuffles();
#endif

    private StreamVByteBlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static StreamVByteBlockEncoding Instance { get; } = new StreamVByteBlockEncoding();

    /// <inheritdoc />
    public int GetMaxEncodedLength(int valueCount) => ToMaxLength(valueCount, (sizeof(uint) + GetKeyLength(valueCount) + ((long)valueCount * sizeof(uint)) + 3) & ~3L);

    /// <inheritdoc />
    public bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;

        int keyLength = GetKeyLength(values.Length);
        if (destination.Length - sizeof(uint) < keyLength)
            return false;

        WriteUInt32LittleEndian(destination, (uint)values.Length);
        Span<byte> keys = destination.Slice(sizeof(uint), keyLength);
        keys.Clear();
        int offset = sizeof(uint) + keyLength;

        for (int i = 0; i < values.Length; i++)
        {
            uint value = values[i];
            int length = GetByteLength(value);
            keys[i / ValuesPerKey] |= (byte)((length - 1) << ((i % ValuesPerKey) * 2));

            // Three more values take at least three bytes, so there is always room for a whole word before them.
            if (i < values.Length - 3)
            {
                if (destination.Length - offset < sizeof(uint))
                    return false;

                WriteUInt32LittleEndian(destination.Slice(offset), value);
            }
            else
            {
                if (destination.Length - offset < length)
                    return false;

                for (int j = 0; j < length; j++)
                    destination[offset + j] = unchecked((byte)(value >> (j * 8)));
            }

            offset += length;
        }

        int padding = -offset & 3;
        if (destination.Length - offset < padding)
            return false;

        destination.Slice(offset, padding).Clear();
        bytesWritten = offset + padding;
        return true;
    }

    /// <inheritdoc />
    public bool TryGetValueCount(ReadOnlySpan<byte> source, out int valueCount) => TryReadLayout(source, out valueCount, out _);

    /// <inheritdoc />
    public bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten, out int bytesRead)
    {
        valuesWritten = 0;
        bytesRead = 0;

        if (!TryReadLayout(source, out int valueCount, out int length) || destination.Length < valueCount)
            return false;

        int keyLength = GetKeyLength(valueCount);
        ReadOnlySpan<byte> keys = source.Slice(sizeof(uint), keyLength);
        ReadOnlySpan<byte> data = source.Slice(sizeof(uint) + keyLength, length - sizeof(uint) - keyLength);
        int offset = 0;
        int i = 0;

#if NET8_0_OR_GREATER
        if (Ssse3.IsSupported)
        {
            // A shuffle spreads the bytes of four values out over four words.
            for (; i <= valueCount - ValuesPerKey && data.Length - offset >= Vector128<byte>.Count; i += ValuesPerKey)
            {
                byte key = keys[i / ValuesPerKey];
                Vector128<byte> shuffle = Vector128.LoadUnsafe(ref MemoryMarshal.GetArrayDataReference(Shuffles), (nuint)key * 16);
                Vector128<byte> bytes = Vector128.Create(data.Slice(offset, Vector128<byte>.Count));
                Ssse3.Shuffle(bytes, shuffle).AsUInt32().CopyTo(destination.Slice(i, ValuesPerKey));
                offset += GroupLengths[key];
            }
        }
#endif

        for (; i < valueCount; i++)
        {
            int extraBytes = (keys[i / ValuesPerKey] >> ((i % ValuesPerKey) * 2)) & 3;

            if (i < valueCount - 3)
                destination[i] = ReadUInt32LittleEndian(data.Slice(offset)) & (uint.MaxValue >> (24 - (extraBytes * 8)));
            else
                destination[i] = EncodingHelper.ReadUInt32LE(data.Slice(offset), extraBytes + 1);

            offset += extraBytes + 1;
        }

        valuesWritten = valueCount;
        bytesRead = length;
        return true;
    }

    private static int GetKeyLength(int valueCount) => (int)((((long)valueCount + ValuesPerKey) - 1) / ValuesPerKey);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetByteLength(uint value) => value switch
    {
        <= 0xff => 1,
        <= 0xffff => 2,
        <= 0xffffff => 3,
        _ => 4
    };

    // Adding up the keys first means the decoder needs no length check per value.
    private static bool TryReadLayout(ReadOnlySpan<byte> source, out int valueCount, out int length)
    {
        valueCount = 0;
        length = 0;

        if (!TryReadUInt32LittleEndian(source, out uint count) || count > int.MaxValue)
            return false;

        int keyLength = GetKeyLength((int)count);
        if (source.Length - sizeof(uint) < keyLength)
            return false;

        ReadOnlySpan<byte> keys = source.Slice(sizeof(uint), keyLength);
        int fullKeys = (int)count / ValuesPerKey;
        long total = sizeof(uint) + (long)keyLength;

        for (int i = 0; i < fullKeys; i++)
            total += GroupLengths[keys[i]];

        for (int i = 0; i < (int)count % ValuesPerKey; i++)
            total += ((keys[fullKeys] >> (i * 2)) & 3) + 1;

        total = (total + 3) & ~3L;
        if (total > source.Length)
            return false;

        valueCount = (int)count;
        length = (int)total;
        return true;
    }

    private static byte[] CreateGroupLengths()
    {
        byte[] lengths = new byte[256];
        for (int key = 0; key < lengths.Length; key++)
            lengths[key] = (byte)(ValuesPerKey + (key & 3) + ((key >> 2) & 3) + ((key >> 4) & 3) + (key >> 6));

        return lengths;
    }

#if NET8_0_OR_GREATER
    private static byte[] CreateShuffles()
    {
        byte[] shuffles = new byte[256 * 16];

        for (int key = 0; key < 256; key++)
        {
            byte next = 0;

            for (int i = 0; i < 16; i++)
            {
                int length = ((key >> (i / 4 * 2)) & 3) + 1;

                // An index with the high bit set gives a zero byte.
                shuffles[(key * 16) + i] = i % 4 < length ? next++ : (byte)0xff;
            }
        }

        return shuffles;
    }
#endif
}