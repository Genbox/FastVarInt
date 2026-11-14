using System.Globalization;
using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Value;

namespace Genbox.FastVarInt.Tests;

// The expected values in Vectors come from the upstream implementations and specifications.
public class IntegerVectorTests
{
    private static readonly string[][] Lines = [.. VectorFile.Read("Published.txt"), .. VectorFile.Read("Integers.txt")];

    // The vectors refer to the encodings by class name.
    private static readonly Dictionary<string, IIntegerEncoding> Codecs = new IIntegerEncoding[]
    {
        Leb128Encoding.Instance,
        VlqEncoding.Instance,
        QuicEncoding.Instance,
        CborEncoding.Instance,
        DlugoszEncoding.Instance,
        SqliteEncoding.Instance,
        PrefixEncoding.Instance,
        GitPackEncoding.Instance,
        Bijou32Encoding.Instance,
        Bijou64Encoding.Instance,
        Varu64Encoding.Instance,
        Vu128Encoding.Instance,
        CompactSizeEncoding.Instance,
        Sqlite4Encoding.Instance
    }.ToDictionary(static x => x.GetType().Name);

    private delegate int EncodeUInt32(uint value, Span<byte> destination);

    private delegate bool TryDecode<T>(ReadOnlySpan<byte> source, out T value, out int bytesRead);

    public static TheoryData<string> GetCodecs() => [.. Codecs.Keys];

    // Accepts exactly these bytes, leaves trailing bytes unread, and rejects every shorter input.
    private static void AssertAccepts<T>(TryDecode<T> tryDecode, byte[] encoded, T value)
    {
        foreach (byte[] trailing in new byte[][] { [], [0x00], [0xFF], [.. Enumerable.Repeat((byte)0xA5, 12)] })
        {
            Assert.True(tryDecode([.. encoded, .. trailing], out T actual, out int bytesRead), Convert.ToHexString(encoded));
            Assert.Equal(value, actual);
            Assert.Equal(encoded.Length, bytesRead);
        }

        for (int length = 0; length < encoded.Length; length++)
            AssertRejects(tryDecode, encoded[..length]);
    }

    private static void AssertRejects<T>(TryDecode<T> tryDecode, byte[] source)
    {
        Assert.False(tryDecode(source, out T value, out int bytesRead), Convert.ToHexString(source));
        Assert.Equal(default, value);
        Assert.Equal(0, bytesRead);
    }

    private static string[][] Select(string kind, string codec)
    {
        string[][] selected = [.. Lines.Where(x => x[0] == kind && x[1] == codec)];
        Assert.NotEmpty(selected);
        return selected;
    }

    private static ulong ParseUInt64(string text) => ulong.Parse(text, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(nameof(Leb128Encoding))]
    [InlineData(nameof(Vu128Encoding))]
    [InlineData(nameof(Bijou32Encoding))]
    public void EncodeDecode_UInt32Overloads_MatchUpstreamVectors(string codec)
    {
        (Func<uint, int> getLength, EncodeUInt32 encode, TryDecode<uint> tryDecode) = codec switch
        {
            nameof(Leb128Encoding) => ((Func<uint, int>)Leb128Encoding.Instance.GetEncodedLength, (EncodeUInt32)Leb128Encoding.Instance.Encode, (TryDecode<uint>)Leb128Encoding.Instance.TryDecode),
            nameof(Vu128Encoding) => (Vu128Encoding.Instance.GetEncodedLength, Vu128Encoding.Instance.Encode, Vu128Encoding.Instance.TryDecode),
            _ => (Bijou32Encoding.Instance.GetEncodedLength, Bijou32Encoding.Instance.Encode, Bijou32Encoding.Instance.TryDecode)
        };

        foreach (string[] line in Select("E", codec))
        {
            ulong value = ParseUInt64(line[2]);
            byte[] expected = VectorFile.FromHex(line[3]);
            AssertDecodes(expected, value);

            if (value > uint.MaxValue)
                continue;

            byte[] exact = new byte[expected.Length];
            Assert.Equal(expected.Length, getLength((uint)value));
            Assert.Equal(expected.Length, encode((uint)value, exact));
            Assert.Equal(expected, exact);

            for (int length = 0; length < expected.Length; length++)
            {
                byte[] tooSmall = new byte[length];
                VectorFile.AssertThrowsTooSmall(() => encode((uint)value, tooSmall));
            }
        }

        foreach (string[] line in Select("D", codec))
            AssertDecodes(VectorFile.FromHex(line[2])[..int.Parse(line[4], CultureInfo.InvariantCulture)], ParseUInt64(line[3]));

        foreach (string[] line in Select("X", codec))
            AssertRejects(tryDecode, VectorFile.FromHex(line[2]));

        // The uint overloads accept what the ulong overloads accept when the value fits in 32 bits.
        void AssertDecodes(byte[] source, ulong value)
        {
            if (value <= uint.MaxValue)
                AssertAccepts(tryDecode, source, (uint)value);
            else
                AssertRejects(tryDecode, source);
        }
    }

    [Fact]
    public void EncodeDecode_Vu128FloatingPoint_MatchesUpstreamVectors()
    {
        Vu128Encoding encoding = Vu128Encoding.Instance;
        byte[] buffer = new byte[encoding.MaxEncodedLength];

        // Bits are compared through references, since passing a value can quiet a signaling NaN on x87.
        foreach (string[] line in Lines.Where(static x => x[0] == "F32"))
        {
            uint bits = uint.Parse(line[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            float value = Unsafe.As<uint, float>(ref bits);
            AssertEncoded(line[2], encoding.GetEncodedLength(value), encoding.Encode(value, buffer));
            AssertAccepts((source, out decoded, out bytesRead) =>
            {
                bool success = encoding.TryDecode(source, out float result, out bytesRead);
                decoded = Unsafe.As<float, uint>(ref result);
                return success;
            }, VectorFile.FromHex(line[2]), bits);
        }

        foreach (string[] line in Lines.Where(static x => x[0] == "F64"))
        {
            ulong bits = ulong.Parse(line[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            double value = Unsafe.As<ulong, double>(ref bits);
            AssertEncoded(line[2], encoding.GetEncodedLength(value), encoding.Encode(value, buffer));
            AssertAccepts((source, out decoded, out bytesRead) =>
            {
                bool success = encoding.TryDecode(source, out double result, out bytesRead);
                decoded = Unsafe.As<double, ulong>(ref result);
                return success;
            }, VectorFile.FromHex(line[2]), bits);
        }

        void AssertEncoded(string hex, int length, int written)
        {
            byte[] expected = VectorFile.FromHex(hex);
            Assert.Equal(expected.Length, length);
            Assert.Equal(expected.Length, written);
            Assert.Equal(expected, buffer[..written]);
        }
    }

    [Fact]
    public void EncodeDecode_ZigZagVectors_MatchExpectedMapping()
    {
        foreach (string[] line in Lines.Where(static x => x[0] == "Z"))
        {
            long value = long.Parse(line[1], CultureInfo.InvariantCulture);
            Assert.Equal(ParseUInt64(line[2]), ZigZag.Encode(value));
            Assert.Equal(value, ZigZag.Decode(ParseUInt64(line[2])));

            if (value is < int.MinValue or > int.MaxValue)
                continue;

            uint encoded = uint.Parse(line[2], CultureInfo.InvariantCulture);
            Assert.Equal(encoded, ZigZag.Encode((int)value));
            Assert.Equal((int)value, ZigZag.Decode(encoded));
        }
    }

    // The point of this format: comparing encoded bytes gives the same order as comparing the values.
    [Fact]
    public void Encode_Sqlite4_KeepsOrder()
    {
        ulong[] values = [.. Select("E", nameof(Sqlite4Encoding)).Select(static x => ParseUInt64(x[2])).Distinct().Order()];

        for (int i = 1; i < values.Length; i++)
            Assert.True(Encode(values[i - 1]).AsSpan().SequenceCompareTo(Encode(values[i])) < 0);

        static byte[] Encode(ulong value)
        {
            byte[] buffer = new byte[Sqlite4Encoding.Instance.MaxEncodedLength];
            return buffer[..Sqlite4Encoding.Instance.Encode(value, buffer)];
        }
    }

    [Theory]
    [MemberData(nameof(GetCodecs))]
    public void Encode_UpstreamVector_WritesExpectedBytes(string codec)
    {
        IIntegerEncoding encoding = Codecs[codec];
        int longest = 0;

        foreach (string[] line in Select("E", codec))
        {
            ulong value = ParseUInt64(line[2]);
            byte[] expected = VectorFile.FromHex(line[3]);
            byte[] exact = new byte[expected.Length];
            longest = Math.Max(longest, expected.Length);

            Assert.True(value <= encoding.MaxValue);
            Assert.Equal(expected.Length, encoding.GetEncodedLength(value));
            Assert.Equal(expected.Length, encoding.Encode(value, exact));
            Assert.Equal(expected, exact);

            byte[] larger = new byte[expected.Length + 8];
            larger.AsSpan().Fill(0xA5);
            Assert.Equal(expected.Length, encoding.Encode(value, larger));
            Assert.Equal(expected, larger[..expected.Length]);
            Assert.All(larger[expected.Length..], static x => Assert.Equal(0xA5, x));

            Assert.True(encoding.TryEncode(value, exact, out int bytesWritten));
            Assert.Equal(expected.Length, bytesWritten);

            for (int length = 0; length < expected.Length; length++)
            {
                byte[] tooSmall = new byte[length];
                Assert.False(encoding.TryEncode(value, tooSmall, out bytesWritten));
                Assert.Equal(0, bytesWritten);
                Assert.Equal(new byte[length], tooSmall);
                VectorFile.AssertThrowsTooSmall(() => encoding.Encode(value, tooSmall));
            }
        }

        Assert.Equal(longest, encoding.MaxEncodedLength);
    }

    [Theory]
    [InlineData(nameof(QuicEncoding))]
    [InlineData(nameof(Bijou32Encoding))]
    public void Encode_ValueOutsideRange_ThrowsArgumentOutOfRangeException(string codec)
    {
        IIntegerEncoding encoding = Codecs[codec];
        string[][] lines = Select("R", codec);

        foreach (string[] line in lines)
        {
            ulong value = ParseUInt64(line[2]);
            Assert.True(value > encoding.MaxValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => encoding.GetEncodedLength(value));
            Assert.Throws<ArgumentOutOfRangeException>(() => encoding.Encode(value, new byte[16]));
            Assert.Throws<ArgumentOutOfRangeException>(() => encoding.TryEncode(value, new byte[16], out _));
        }
    }

    [Theory]
    [MemberData(nameof(GetCodecs))]
    public void TryDecode_UpstreamVector_ReturnsExpectedResult(string codec)
    {
        IIntegerEncoding encoding = Codecs[codec];

        foreach (string[] line in Select("E", codec))
            AssertAccepts(encoding.TryDecode, VectorFile.FromHex(line[3]), ParseUInt64(line[2]));

        // Every CompactSize value has only one accepted form.
        foreach (string[] line in codec == nameof(CompactSizeEncoding) ? [] : Select("D", codec))
        {
            byte[] source = VectorFile.FromHex(line[2]);
            AssertAccepts(encoding.TryDecode, source[..int.Parse(line[4], CultureInfo.InvariantCulture)], ParseUInt64(line[3]));
        }

        foreach (string[] line in Select("X", codec))
            AssertRejects<ulong>(encoding.TryDecode, VectorFile.FromHex(line[2]));
    }
}