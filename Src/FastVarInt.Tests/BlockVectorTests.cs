using System.Globalization;
using Genbox.FastVarInt.Abstracts;

namespace Genbox.FastVarInt.Tests;

// Vectors/Blocks.txt is written by the upstream implementations. Vectors/Framing.txt is derived by hand and describes the layouts.
public class BlockVectorTests
{
    private static readonly string[][] Packed = VectorFile.Read("Blocks.txt");
    private static readonly string[][] Framing = VectorFile.Read("Framing.txt");

    private static void AssertEncodesAndDecodes(BlockCodec format, uint[] values, byte[] expected)
    {
        IIntegerBlockEncoding encoding = format.Encoding;
        byte[] exact = new byte[expected.Length];
        Assert.Equal(expected.Length, encoding.Encode(values, exact));
        Assert.Equal(Convert.ToHexString(expected), Convert.ToHexString(exact));
        Assert.True(encoding.GetMaxEncodedLength(values.Length) >= expected.Length);
        Assert.Throws<ArgumentException>(() => encoding.Encode(values, new byte[expected.Length - 1]));
        AssertDecodes(format, values, expected);
    }

    private static void AssertDecodes(BlockCodec format, uint[] values, byte[] source)
    {
        (IIntegerBlockEncoding encoding, bool marksEnd) = format;
        uint[] decoded = new uint[values.Length];

        foreach (byte[] trailing in marksEnd ? new byte[][] { [], [0x00], [.. Enumerable.Repeat((byte)0xA5, 20)] } : [[]])
        {
            byte[] extended = [.. source, .. trailing];
            Assert.True(encoding.TryGetValueCount(extended, out int valueCount));
            Assert.Equal(values.Length, valueCount);

            Assert.True(encoding.TryDecode(extended, decoded, out int valuesWritten, out int bytesRead));
            Assert.Equal(values, decoded);
            Assert.Equal(values.Length, valuesWritten);
            Assert.Equal(source.Length, bytesRead);
        }

        for (int length = 0; length < source.Length; length++)
        {
            byte[] cut = source[..length];

            if (marksEnd)
                AssertRejects(encoding, cut, values.Length);
            else
                AssertRejectsOrDecodesFewer(encoding, values, cut);
        }

        if (values.Length != 0)
            AssertRejects(encoding, source, values.Length - 1);
    }

    // A stream that is cut between the last values is a valid stream with fewer values.
    private static void AssertRejectsOrDecodesFewer(IIntegerBlockEncoding encoding, uint[] values, byte[] source)
    {
        if (encoding.TryGetValueCount(source, out int valueCount))
            Assert.InRange(valueCount, (values.Length / 128) * 128, values.Length);
        else
            Assert.Equal(0, valueCount);

        uint[] decoded = new uint[values.Length];

        if (!encoding.TryDecode(source, decoded, out int valuesWritten, out int bytesRead))
        {
            Assert.Equal(0, valuesWritten);
            Assert.Equal(0, bytesRead);
            return;
        }

        Assert.Equal(valueCount, valuesWritten);
        Assert.InRange(valuesWritten, (values.Length / 128) * 128, values.Length - 1);
        Assert.Equal(values[..valuesWritten], decoded[..valuesWritten]);
    }

    private static void AssertRejects(IIntegerBlockEncoding encoding, byte[] source, int capacity)
    {
        Assert.False(encoding.TryDecode(source, new uint[capacity], out int valuesWritten, out int bytesRead), Convert.ToHexString(source));
        Assert.Equal(0, valuesWritten);
        Assert.Equal(0, bytesRead);
    }

    private static uint[] ParseSparse(string[] line)
    {
        uint[] values = new uint[int.Parse(line[2], CultureInfo.InvariantCulture)];
        if (line[3] == "-")
            return values;

        foreach (string item in line[3].Split(','))
        {
            string[] pair = item.Split('=');
            values[int.Parse(pair[0], CultureInfo.InvariantCulture)] = uint.Parse(pair[1], CultureInfo.InvariantCulture);
        }

        return values;
    }

    private static string[][] Select(string[][] lines, string kind, string codec)
    {
        string[][] selected = [.. lines.Where(x => x[0] == kind && x[1] == codec)];
        Assert.NotEmpty(selected);
        return selected;
    }

    public static TheoryData<string> GetCodecs() => new TheoryData<string>(BlockCodec.All.Keys);

    [Theory]
    [MemberData(nameof(GetCodecs))]
    public void EncodeDecode_DocumentedFraming_MatchesVectors(string codec)
    {
        BlockCodec format = BlockCodec.All[codec];

        foreach (string[] line in Select(Framing, "E", codec))
            AssertEncodesAndDecodes(format, ParseSparse(line), VectorFile.FromHex(line[4]));

        foreach (string[] line in Select(Framing, "D", codec))
        {
            byte[] source = VectorFile.FromHex(line[4]);
            Assert.Equal(source.Length, int.Parse(line[5], CultureInfo.InvariantCulture));
            AssertDecodes(format, ParseSparse(line), source);
        }

        foreach (string[] line in Select(Framing, "X", codec))
            AssertRejects(format.Encoding, VectorFile.FromHex(line[2]), 1024);

        foreach (string[] line in Select(Framing, "N", codec))
        {
            byte[] source = VectorFile.FromHex(line[2]);
            AssertRejects(format.Encoding, source, 1024);
            Assert.False(format.Encoding.TryGetValueCount(source, out int valueCount), line[2]);
            Assert.Equal(0, valueCount);
        }
    }

    [Theory]
    [MemberData(nameof(GetCodecs))]
    public void EncodeDecode_StreamFromUpstream_MatchesVectors(string codec)
    {
        foreach (string[] line in Select(Packed, "E", codec))
            AssertEncodesAndDecodes(BlockCodec.All[codec], [.. line[2].Split(',').Select(static x => uint.Parse(x, CultureInfo.InvariantCulture))], VectorFile.FromHex(line[3]));
    }

    // Damaged data must be rejected or give other values, but never throw or report more than it has.
    [Theory]
    [MemberData(nameof(GetCodecs))]
    public void TryDecode_DamagedStream_NeverThrows(string codec)
    {
        IIntegerBlockEncoding encoding = BlockCodec.All[codec].Encoding;
        uint[] decoded = new uint[1024];

        foreach (string[] line in Select(Framing, "E", codec))
        {
            byte[] source = VectorFile.FromHex(line[4]);

            for (int i = 0; i < Math.Min(source.Length, 256); i++)
            {
                byte original = source[i];

                foreach (byte value in new byte[] { 0x00, 0x01, 0x21, 0x7f, 0x80, 0xff })
                {
                    source[i] = value;
                    bool counted = encoding.TryGetValueCount(source, out int valueCount);

                    if (encoding.TryDecode(source, decoded, out int valuesWritten, out int bytesRead))
                    {
                        Assert.True(counted);
                        Assert.Equal(valueCount, valuesWritten);
                        Assert.InRange(bytesRead, 1, source.Length);
                    }
                    else
                        Assert.Equal((0, 0), (valuesWritten, bytesRead));
                }

                source[i] = original;
            }
        }
    }
}