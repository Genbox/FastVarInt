namespace Genbox.FastVarInt;

/// <summary>
/// Replaces each value with its difference from the one before it. Sorted values become small, which makes them much shorter in every encoding.
/// Differences wrap around, so any values can be restored, but a decrease becomes a very large number. Use <see cref="ZigZag" /> on the differences of values that go both ways.
/// </summary>
public static class Delta
{
    /// <summary>Writes the difference between each value and the one before it.</summary>
    /// <param name="values">The values to transform.</param>
    /// <param name="destination">A buffer with at least as many elements as <paramref name="values" />. It can be the same memory as <paramref name="values" />, but must not overlap it otherwise.</param>
    /// <param name="previous">The value before the first one. Pass the last value of the previous part when working in parts.</param>
    /// <exception cref="ArgumentException"><paramref name="destination" /> is too small.</exception>
    public static void Encode(ReadOnlySpan<uint> values, Span<uint> destination, uint previous = 0)
    {
        destination = Prepare(values.Length, destination);

        for (int i = 0; i < destination.Length; i++)
        {
            uint value = values[i];
            destination[i] = unchecked(value - previous);
            previous = value;
        }
    }

    /// <inheritdoc cref="Encode(ReadOnlySpan{uint}, Span{uint}, uint)" />
    public static void Encode(ReadOnlySpan<ulong> values, Span<ulong> destination, ulong previous = 0)
    {
        destination = Prepare(values.Length, destination);

        for (int i = 0; i < destination.Length; i++)
        {
            ulong value = values[i];
            destination[i] = unchecked(value - previous);
            previous = value;
        }
    }

    /// <summary>Restores the values from their differences.</summary>
    /// <param name="deltas">The differences to add up.</param>
    /// <param name="destination">A buffer with at least as many elements as <paramref name="deltas" />. It can be the same memory as <paramref name="deltas" />, but must not overlap it otherwise.</param>
    /// <param name="previous">The value that was passed when encoding.</param>
    /// <exception cref="ArgumentException"><paramref name="destination" /> is too small.</exception>
    public static void Decode(ReadOnlySpan<uint> deltas, Span<uint> destination, uint previous = 0)
    {
        destination = Prepare(deltas.Length, destination);

        for (int i = 0; i < destination.Length; i++)
        {
            previous = unchecked(previous + deltas[i]);
            destination[i] = previous;
        }
    }

    /// <inheritdoc cref="Decode(ReadOnlySpan{uint}, Span{uint}, uint)" />
    public static void Decode(ReadOnlySpan<ulong> deltas, Span<ulong> destination, ulong previous = 0)
    {
        destination = Prepare(deltas.Length, destination);

        for (int i = 0; i < destination.Length; i++)
        {
            previous = unchecked(previous + deltas[i]);
            destination[i] = previous;
        }
    }

    private static Span<T> Prepare<T>(int length, Span<T> destination)
    {
        if (destination.Length < length)
            throw new ArgumentException("The destination is too small.", nameof(destination));

        return destination.Slice(0, length);
    }
}