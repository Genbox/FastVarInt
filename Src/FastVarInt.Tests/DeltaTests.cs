namespace Genbox.FastVarInt.Tests;

public class DeltaTests
{
    [Fact]
    public void EncodeDecode_InPlaceAndInParts_RestoresValues()
    {
        uint[] values = [.. Enumerable.Range(0, 1_000).Select(static x => (uint)(x * x))];
        uint[] whole = new uint[values.Length];
        Delta.Encode(values, whole);

        uint[] buffer = [.. values];
        Delta.Encode(buffer.AsSpan(600), buffer.AsSpan(600), values[599]);
        Delta.Encode(buffer.AsSpan(0, 600), buffer.AsSpan(0, 600));
        Assert.Equal(whole, buffer);

        Delta.Decode(buffer.AsSpan(0, 600), buffer.AsSpan(0, 600));
        Delta.Decode(buffer.AsSpan(600), buffer.AsSpan(600), buffer[599]);
        Assert.Equal(values, buffer);
    }

    [Fact]
    public void EncodeDecode_UInt32_MatchesDifferences()
    {
        uint[] values = [3, 5, 5, 2, uint.MaxValue, 0];
        uint[] expected = [3, 2, 0, 4294967293, 4294967293, 1];
        uint[] deltas = [7, 7, 7, 7, 7, 7, 7];

        Delta.Encode(values, deltas);
        Assert.Equal([.. expected, 7], deltas);

        uint[] decoded = [7, 7, 7, 7, 7, 7, 7];
        Delta.Decode(expected, decoded);
        Assert.Equal([.. values, 7], decoded);
    }

    [Fact]
    public void EncodeDecode_UInt64_MatchesDifferences()
    {
        ulong[] values = [3, 5, 5, 2, ulong.MaxValue, 0, 1UL << 40];
        ulong[] expected = [3, 2, 0, 18446744073709551613, 18446744073709551613, 1, 1UL << 40];
        ulong[] deltas = new ulong[7];

        Delta.Encode(values, deltas);
        Assert.Equal(expected, deltas);

        Delta.Decode(deltas, deltas);
        Assert.Equal(values, deltas);
    }
}