using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// Git pack OBJ_OFS_DELTA offset encoding. Bytes carry big-endian 7-bit groups with MSB continuation and a bijective offset added for multi-byte encodings.
/// Reference: Git pack-format documentation, offset encoding, https://git-scm.com/docs/pack-format
/// </summary>
public sealed class GitPackEncoding : IIntegerEncoding
{
    private GitPackEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static GitPackEncoding Instance { get; } = new GitPackEncoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 10;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value) => value switch
    {
        <= 0x7fUL => 1,
        <= 0x407fUL => 2,
        <= 0x20407fUL => 3,
        <= 0x1020407fUL => 4,
        <= 0x081020407fUL => 5,
        <= 0x04081020407fUL => 6,
        <= 0x0204081020407fUL => 7,
        <= 0x010204081020407fUL => 8,
        <= 0x0810204081020407fUL => 9,
        _ => 10
    };

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        unchecked
        {
            int length = GetEncodedLength(value);
            int i = length - 1;
            destination[i] = (byte)(value & 0x7f);

            while (i > 0)
            {
                value = (value >> 7) - 1;
                destination[--i] = (byte)(value | 0x80);
            }

            return length;
        }
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte b = source[0];
        ulong result = b & 0x7fUL;
        int length = 1;

        while (b >= 0x80)
        {
            // Ten bytes always reach this limit, so the length needs no separate check.
            if (result >= ulong.MaxValue >> 7 || length >= source.Length)
                return false;

            b = source[length++];
            result = ((result + 1) << 7) | (b & 0x7fUL);
        }

        value = result;
        bytesRead = length;
        return true;
    }
}