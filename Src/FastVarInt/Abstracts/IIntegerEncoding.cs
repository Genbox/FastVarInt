namespace Genbox.FastVarInt.Abstracts;

/// <summary>Encodes and decodes unsigned 64-bit integers in a variable-length format.</summary>
/// <remarks>Implementations must be safe for concurrent use, because each encoding is shared through a single instance.</remarks>
public interface IIntegerEncoding
{
    /// <summary>Gets the largest value the format can encode.</summary>
    ulong MaxValue { get; }

    /// <summary>Gets the maximum number of bytes needed for one encoded value.</summary>
    int MaxEncodedLength { get; }

    /// <summary>Gets the encoded byte length of a value.</summary>
    /// <param name="value">The value to measure.</param>
    /// <returns>The number of bytes <see cref="Encode" /> writes for the value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is greater than <see cref="MaxValue" />.</exception>
    int GetEncodedLength(ulong value);

    /// <summary>Writes a value into the destination and returns the byte count.</summary>
    /// <param name="value">The value to encode.</param>
    /// <param name="destination">A buffer with at least <see cref="GetEncodedLength" /> bytes for the value.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is greater than <see cref="MaxValue" />.</exception>
    /// <remarks>A destination that is too small throws <see cref="ArgumentOutOfRangeException" /> or <see cref="IndexOutOfRangeException" />, and may be partially written.</remarks>
    int Encode(ulong value, Span<byte> destination);

    /// <summary>Attempts to decode a value and reports how many source bytes were consumed.</summary>
    /// <param name="source">The encoded bytes. Bytes after the value are ignored.</param>
    /// <param name="value">The decoded value on success; zero on failure.</param>
    /// <param name="bytesRead">The consumed byte count on success; zero on failure.</param>
    /// <returns>Whether a value was decoded. Truncated and invalid input both return <see langword="false" />.</returns>
    /// <remarks>Some formats accept encodings longer than necessary, so <paramref name="bytesRead" /> can be greater than <see cref="GetEncodedLength" /> for the value.</remarks>
    bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead);
}