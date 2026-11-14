using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Block;
using Genbox.FastVarInt.Helpers;

namespace Genbox.FastVarInt.Tests;

public class IntegerBlockEncodingTests
{
    public static TheoryData<IIntegerBlockEncoding> GetEncodings()
    {
        TheoryData<IIntegerBlockEncoding> data = new TheoryData<IIntegerBlockEncoding>();
        foreach (BlockCodec codec in BlockCodec.All.Values)
            data.Add(codec.Encoding);

        return data;
    }

    public static TheoryData<IIntegerBlockEncoding, int> GetEncodingsAndBitWidths()
    {
        TheoryData<IIntegerBlockEncoding, int> data = new TheoryData<IIntegerBlockEncoding, int>();

        foreach (BlockCodec codec in BlockCodec.All.Values)
        {
            for (int bitWidth = 0; bitWidth <= 32; bitWidth++)
                data.Add(codec.Encoding, bitWidth);
        }

        return data;
    }

    private static void AssertRoundTrip(IIntegerBlockEncoding encoding, uint[] values)
    {
        byte[] buffer = new byte[encoding.GetMaxEncodedLength(values.Length)];
        int length = encoding.Encode(values, buffer);
        uint[] decoded = new uint[values.Length];

        Assert.True(encoding.TryDecode(buffer.AsSpan(0, length), decoded, out int valuesWritten, out int bytesRead), encoding.GetType().Name + " failed to decode.");
        Assert.Equal(values.Length, valuesWritten);
        Assert.Equal(length, bytesRead);
        Assert.Equal(values, decoded);

        Assert.True(encoding.TryGetValueCount(buffer.AsSpan(0, length), out int valueCount));
        Assert.Equal(values.Length, valueCount);

        Assert.True(encoding.TryEncode(values, new byte[length], out int bytesWritten));
        Assert.Equal(length, bytesWritten);

        for (int tooSmall = 0; tooSmall < length; tooSmall++)
        {
            Assert.False(encoding.TryEncode(values, new byte[tooSmall], out bytesWritten));
            Assert.Equal(0, bytesWritten);
        }
    }

    private static uint[] CreateZeros(int length) => new uint[length];

    private static uint[] CreateBitWidthValues(int length, int bitWidth)
    {
        uint[] values = new uint[length];
        if (bitWidth == 0)
            return values;

        uint max = bitWidth == 32 ? uint.MaxValue : (1U << bitWidth) - 1U;
        uint step = (max / 127U) + 1U;

        unchecked
        {
            for (int i = 0; i < values.Length; i++)
                values[i] = ((uint)i * step) & max;
        }

        values[^1] = max;
        return values;
    }

    private static uint[] CreateSequence(int length, uint multiplier)
    {
        uint[] values = new uint[length];
        for (int i = 0; i < values.Length; i++)
            values[i] = (uint)i * multiplier;

        return values;
    }

    private static uint[] CreateOutliers(int length)
    {
        uint[] values = new uint[length];
        for (int i = 0; i < values.Length; i++)
            values[i] = (uint)(i & 15);

        values[17] = 1U << 28;
        values[127] = uint.MaxValue;
        values[191] = 1U << 31;
        return values;
    }

    // Block n has one value that is n bits wider than the rest.
    private static uint[] CreateExceptionsOfEveryWidth()
    {
        uint[] values = new uint[32 * 128];
        for (int i = 0; i < values.Length; i += 128)
            values[i + 5] = 1U << (i / 128);

        return values;
    }

    // The most exceptions that still beat plain packing, which gives the longest FastPFOR streams.
    private static uint[] CreateMostExceptionsOfEveryWidth()
    {
        uint[] values = new uint[31 * 128];

        for (int i = 0; i < values.Length; i++)
        {
            int highWidth = (i / 128) + 1;
            int exceptions = ((128 * highWidth) - 9) / (8 + highWidth);
            values[i] = i % 128 < exceptions ? uint.MaxValue : uint.MaxValue >> highWidth;
        }

        return values;
    }

    private static uint[] CreateRandom(int length)
    {
        Random random = new Random(42);
        uint[] values = new uint[length];
        byte[] bytes = new byte[sizeof(uint)];

        for (int i = 0; i < values.Length; i++)
        {
            random.NextBytes(bytes);
            values[i] = BitConverter.ToUInt32(bytes, 0);
        }

        return values;
    }

    [Theory]
    [MemberData(nameof(GetEncodings))]
    public void EncodeDecode_CommonValueSets_RestoresValues(IIntegerBlockEncoding encoding)
    {
        uint[][] sets =
        [
            [],
            [1],
            CreateSequence(127, 3),
            CreateSequence(128, 1),
            CreateSequence(129, 5),
            CreateSequence(256, 7),
            CreateSequence(1_000, 11),
            CreateZeros(128),
            CreateOutliers(256),
            CreateExceptionsOfEveryWidth(),
            CreateMostExceptionsOfEveryWidth(),
            CreateRandom(513)
        ];

        foreach (uint[] values in sets)
            AssertRoundTrip(encoding, values);
    }

    [Theory]
    [MemberData(nameof(GetEncodingsAndBitWidths))]
    public void EncodeDecode_EveryBitWidth_RestoresValues(IIntegerBlockEncoding encoding, int bitWidth) => AssertRoundTrip(encoding, CreateBitWidthValues(256, bitWidth));

    // The differences go between the smallest and largest, so every miniblock needs 32 bits.
    [Theory]
    [InlineData(34)]
    [InlineData(98)]
    [InlineData(127)]
    public void GetMaxEncodedLength_IncompressibleValuesInParquetDelta_OnlyReservesHeaderSpace(int count)
    {
        uint[] values = new uint[count];
        for (int i = 1; i < count; i++)
            values[i] = unchecked(values[i - 1] + (i % 2 == 1 ? 0x7fffffffU : 0x80000000U));

        // The value count and first value take one byte each here, but can take five.
        int maxLength = ParquetDeltaBlockEncoding.Instance.GetMaxEncodedLength(count);
        Assert.Equal(maxLength - 8, ParquetDeltaBlockEncoding.Instance.Encode(values, new byte[maxLength]));
    }

    // FastPFOR also reserves space for exceptions, and Parquet for the longest numbers in its headers.
    [Fact]
    public void GetMaxEncodedLength_IncompressibleValues_IsExact()
    {
        foreach (int count in new[] { 1, 127, 256, 300, 2176 })
        {
            uint[] values = new uint[count];
            Array.Fill(values, uint.MaxValue);

            foreach (IIntegerBlockEncoding encoding in new IIntegerBlockEncoding[] { Bp32BlockEncoding.Instance, Bp128BlockEncoding.Instance, StreamVByteBlockEncoding.Instance, Simple8bBlockEncoding.Instance })
            {
                int maxLength = encoding.GetMaxEncodedLength(count);
                Assert.Equal(maxLength, encoding.Encode(values, new byte[maxLength]));
            }
        }
    }

    [Theory]
    [MemberData(nameof(GetEncodings))]
    public void GetMaxEncodedLength_ResultAboveInt32_Throws(IIntegerBlockEncoding encoding) => Assert.Throws<ArgumentOutOfRangeException>(() => encoding.GetMaxEncodedLength(int.MaxValue));

    // Newer frameworks use SIMD instead, so nothing else tests this code there.
    [Fact]
    public void PackLanes_EveryBitWidth_MatchesBp128()
    {
        for (int bitWidth = 0; bitWidth <= 32; bitWidth++)
        {
            uint[] values = CreateBitWidthValues(128, bitWidth);
            byte[] stream = new byte[Bp128BlockEncoding.Instance.GetMaxEncodedLength(values.Length)];
            int length = Bp128BlockEncoding.Instance.Encode(values, stream);
            byte[] expected = stream[20..length];

            byte[] packed = new byte[expected.Length];
            BlockEncodingHelper.PackLanes(values, bitWidth, packed, 4);
            Assert.Equal(expected, packed);

            uint[] unpacked = new uint[values.Length];
            BlockEncodingHelper.UnpackLanes(packed, bitWidth, unpacked, 4);
            Assert.Equal(values, unpacked);
        }
    }
}