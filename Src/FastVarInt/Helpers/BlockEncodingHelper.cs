using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Genbox.FastVarInt.Helpers;

internal static class BlockEncodingHelper
{
    internal const int MaxBitWidth = 32;

    // Checks both the value count and the length calculated from it.
    internal static int ToMaxLength(int valueCount, long length)
    {
        if (valueCount < 0)
            throw new ArgumentOutOfRangeException(nameof(valueCount), valueCount, "The value count must be non-negative.");

        if (length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(valueCount), valueCount, "The maximum encoded length exceeds Int32.MaxValue.");

        return (int)length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetMaxBitWidth(ReadOnlySpan<uint> values)
    {
        uint mask = 0;
        for (int i = 0; i < values.Length; i++)
            mask |= values[i];

        return GetBitWidth(mask);
    }

    // The value count is always 32 or 128, so packed data is always whole words.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetPackedByteLength(int bitWidth, int valueCount) => bitWidth * (valueCount / 8);

    internal static int RoundUpToWord(int length) => (length + 3) & ~3;

    internal static void Pack(ReadOnlySpan<uint> values, int bitWidth, Span<byte> destination)
    {
        if (bitWidth == 8)
        {
            for (int i = 0; i < values.Length; i++)
                destination[i] = unchecked((byte)values[i]);

            return;
        }

        if (bitWidth == 16)
        {
            for (int i = 0; i < values.Length; i++)
                WriteUInt16LittleEndian(destination.Slice(i * sizeof(ushort), sizeof(ushort)), unchecked((ushort)values[i]));

            return;
        }

        if (bitWidth == 32)
        {
            if (BitConverter.IsLittleEndian)
            {
                MemoryMarshal.AsBytes(values).CopyTo(destination);
                return;
            }

            for (int i = 0; i < values.Length; i++)
                WriteUInt32LittleEndian(destination.Slice(i * sizeof(uint), sizeof(uint)), values[i]);

            return;
        }

        PackLanes(values, bitWidth, destination, 1);
    }

    // Inlining this into the BP32 decoder makes 16-bit decoding 70% slower.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Unpack(ReadOnlySpan<byte> source, int bitWidth, Span<uint> destination)
    {
        if (bitWidth == 8)
        {
            for (int i = 0; i < destination.Length; i++)
                destination[i] = source[i];

            return;
        }

        if (bitWidth == 16)
        {
            for (int i = 0; i < destination.Length; i++)
                destination[i] = ReadUInt16LittleEndian(source.Slice(i * sizeof(ushort), sizeof(ushort)));

            return;
        }

        if (bitWidth == 32)
        {
            if (BitConverter.IsLittleEndian)
            {
                source.Slice(0, destination.Length * sizeof(uint)).CopyTo(MemoryMarshal.AsBytes(destination));
                return;
            }

            for (int i = 0; i < destination.Length; i++)
                destination[i] = ReadUInt32LittleEndian(source.Slice(i * sizeof(uint), sizeof(uint)));

            return;
        }

        UnpackLanes(source, bitWidth, destination, 1);
    }

    // Value i goes to lane i % lanes. Each lane is packed on its own, and the 32-bit words of the lanes alternate.
    internal static void PackLanes(ReadOnlySpan<uint> values, int bitWidth, Span<byte> destination, int lanes)
    {
        if (bitWidth == 0)
            return;

        ulong mask = (1UL << bitWidth) - 1UL;

        for (int lane = 0; lane < lanes; lane++)
        {
            ulong buffer = 0;
            int bits = 0;
            int offset = lane * sizeof(uint);

            for (int i = lane; i < values.Length; i += lanes)
            {
                buffer |= (values[i] & mask) << bits;
                bits += bitWidth;
                if (bits < 32)
                    continue;

                WriteUInt32LittleEndian(destination.Slice(offset), unchecked((uint)buffer));
                buffer >>= 32;
                bits -= 32;
                offset += lanes * sizeof(uint);
            }
        }
    }

    internal static void UnpackLanes(ReadOnlySpan<byte> source, int bitWidth, Span<uint> values, int lanes)
    {
        if (bitWidth == 0)
        {
            values.Clear();
            return;
        }

        ulong mask = (1UL << bitWidth) - 1UL;

        for (int lane = 0; lane < lanes; lane++)
        {
            ulong buffer = 0;
            int bits = 0;
            int offset = lane * sizeof(uint);

            for (int i = lane; i < values.Length; i += lanes)
            {
                if (bits < bitWidth)
                {
                    buffer |= (ulong)ReadUInt32LittleEndian(source.Slice(offset)) << bits;
                    bits += 32;
                    offset += lanes * sizeof(uint);
                }

                values[i] = (uint)(buffer & mask);
                buffer >>= bitWidth;
                bits -= bitWidth;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetBitWidth(uint value) => 32 - (int)uint.LeadingZeroCount(value);
}