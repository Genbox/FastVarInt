namespace Genbox.FastVarInt.Abstracts;

/// <summary>Encodes and decodes arrays of unsigned 32-bit integers in a block format.</summary>
/// <remarks>Implementations must be safe for concurrent use, because each encoding is shared through a single instance.</remarks>
public interface IIntegerBlockEncoding
{
    /// <summary>Gets a conservative byte buffer size for the specified number of values.</summary>
    /// <param name="valueCount">The non-negative number of values to encode.</param>
    /// <returns>The maximum encoded byte count, including framing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="valueCount" /> is negative, or the result exceeds <see cref="int.MaxValue" />.</exception>
    int GetMaxEncodedLength(int valueCount);

    /// <summary>Attempts to encode values into the destination.</summary>
    /// <param name="values">The values to encode.</param>
    /// <param name="destination">A buffer for the encoded bytes. <see cref="GetMaxEncodedLength" /> bytes are always enough. It may be partially written on failure.</param>
    /// <param name="bytesWritten">The number of bytes written on success; zero on failure.</param>
    /// <returns><see langword="false" /> if the destination is too small.</returns>
    bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten);

    /// <summary>Attempts to read the value count without decoding the values.</summary>
    /// <param name="source">Exactly the encoded bytes, unless the encoding states that its data marks its own end.</param>
    /// <param name="valueCount">The value count on success; zero on failure.</param>
    /// <returns>Whether the count was read. The values themselves are not validated.</returns>
    /// <remarks>The count comes from the data. Limit it before allocating a buffer for untrusted input.</remarks>
    bool TryGetValueCount(ReadOnlySpan<byte> source, out int valueCount);

    /// <summary>Attempts to decode a sequence of values.</summary>
    /// <param name="source">Exactly the encoded bytes, because extra bytes can be read as more values. An encoding whose data marks its own end ignores bytes after it and says so.</param>
    /// <param name="destination">A buffer with at least as many elements as <see cref="TryGetValueCount" /> reports.</param>
    /// <param name="valuesWritten">The decoded value count on success; zero on failure.</param>
    /// <param name="bytesRead">The consumed byte count on success; zero on failure.</param>
    /// <returns>Whether the sequence was decoded successfully.</returns>
    /// <remarks>The destination may be partially modified on failure. Unless the data marks its own end, a sequence that is cut off can decode successfully with fewer values, so keep track of its length.</remarks>
    bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten, out int bytesRead);
}