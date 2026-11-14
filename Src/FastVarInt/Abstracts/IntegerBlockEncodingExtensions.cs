namespace Genbox.FastVarInt.Abstracts;

/// <summary>Adds the throwing counterpart of <see cref="IIntegerBlockEncoding.TryEncode" /> to every block encoding.</summary>
public static class IntegerBlockEncodingExtensions
{
    /// <summary>Encodes values into the destination.</summary>
    /// <param name="encoding">The encoding to use.</param>
    /// <param name="values">The values to encode.</param>
    /// <param name="destination">A buffer for the encoded bytes. <see cref="IIntegerBlockEncoding.GetMaxEncodedLength" /> bytes are always enough.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination" /> is too small. It may be partially written.</exception>
    public static int Encode(this IIntegerBlockEncoding encoding, ReadOnlySpan<uint> values, Span<byte> destination)
    {
        if (encoding is null)
            throw new ArgumentNullException(nameof(encoding));

        if (!encoding.TryEncode(values, destination, out int bytesWritten))
            throw new ArgumentException("The destination is too small for the encoded values.", nameof(destination));

        return bytesWritten;
    }
}