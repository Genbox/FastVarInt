namespace Genbox.FastVarInt;

/// <summary>
/// Signed integer transform used by Protocol Buffers sint32/sint64 before base-128 varint encoding.
/// Reference: Protocol Buffers encoding guide at https://protobuf.dev/programming-guides/encoding/#signed-ints.
/// </summary>
public static class ZigZag
{
    /// <summary>Maps a signed integer to an unsigned integer, with small magnitudes mapped to small values.</summary>
    public static ulong Encode(long value) => unchecked(((ulong)value << 1) ^ (ulong)(value >> 63));

    /// <summary>Maps a signed integer to an unsigned integer, with small magnitudes mapped to small values.</summary>
    public static uint Encode(int value) => unchecked(((uint)value << 1) ^ (uint)(value >> 31));

    /// <summary>Restores the signed integer represented by a ZigZag value.</summary>
    public static long Decode(ulong value) => unchecked((long)(value >> 1) ^ -((long)value & 1));

    /// <summary>Restores the signed integer represented by a ZigZag value.</summary>
    public static int Decode(uint value) => unchecked((int)(value >> 1) ^ -((int)value & 1));
}