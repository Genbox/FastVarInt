namespace Genbox.FastVarInt.Abstracts;

/// <summary>Adds the non-throwing counterpart of <see cref="IIntegerEncoding.Encode" /> to every integer encoding.</summary>
public static class IntegerEncodingExtensions
{
    /// <summary>Attempts to write a value into the destination.</summary>
    /// <param name="encoding">The encoding to use.</param>
    /// <param name="value">The value to encode.</param>
    /// <param name="destination">A buffer for the encoded bytes. It is left unchanged on failure.</param>
    /// <param name="bytesWritten">The number of bytes written on success; zero on failure.</param>
    /// <returns><see langword="false" /> if the destination is too small.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is greater than <see cref="IIntegerEncoding.MaxValue" />.</exception>
    public static bool TryEncode(this IIntegerEncoding encoding, ulong value, Span<byte> destination, out int bytesWritten)
    {
        if (encoding is null)
            throw new ArgumentNullException(nameof(encoding));

        // Skips the exact length calculation when any value fits.
        if (destination.Length < encoding.MaxEncodedLength && destination.Length < encoding.GetEncodedLength(value))
        {
            bytesWritten = 0;
            return false;
        }

        bytesWritten = encoding.Encode(value, destination);
        return true;
    }
}