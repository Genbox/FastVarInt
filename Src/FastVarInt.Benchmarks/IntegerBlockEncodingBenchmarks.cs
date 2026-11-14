using BenchmarkDotNet.Order;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Benchmarks.Code;
using Genbox.FastVarInt.Block;

namespace Genbox.FastVarInt.Benchmarks;

[Orderer(SummaryOrderPolicy.FastestToSlowest)]
public class IntegerBlockEncodingBenchmarks
{
    private uint[] _decoded = null!;
    private byte[] _encoded = null!;
    private int _encodedLength;
    private IIntegerBlockEncoding _encoding = null!;
    private uint[] _values = null!;

    [Params(nameof(Bp32BlockEncoding), nameof(Bp128BlockEncoding), nameof(FastPForBlockEncoding), nameof(StreamVByteBlockEncoding), nameof(Simple8bBlockEncoding), nameof(ParquetDeltaBlockEncoding))]
    public string Encoding { get; set; } = null!;

    [Params("Zero", "Tiny", "U16", "Random", "Outliers", "Tail", "Sorted")]
    public string Distribution { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        _encoding = CreateEncoding(Encoding);
        _values = CreateValues(Distribution);
        _decoded = new uint[_values.Length];
        _encoded = new byte[_encoding.GetMaxEncodedLength(_values.Length)];
        _encodedLength = _encoding.Encode(_values, _encoded);
    }

    [Benchmark]
    public int Encode() => _encoding.Encode(_values, _encoded);

    [Benchmark]
    public uint Decode()
    {
        if (!_encoding.TryDecode(_encoded.AsSpan(0, _encodedLength), _decoded, out int valuesWritten, out int bytesRead) || valuesWritten != _values.Length || bytesRead != _encodedLength)
            throw new InvalidOperationException("Failed to decode benchmark input.");

        uint checksum = 0;
        for (int i = 0; i < _decoded.Length; i++)
            checksum ^= _decoded[i];

        return checksum;
    }

    private static IIntegerBlockEncoding CreateEncoding(string type) => type switch
    {
        nameof(Bp32BlockEncoding) => Bp32BlockEncoding.Instance,
        nameof(Bp128BlockEncoding) => Bp128BlockEncoding.Instance,
        nameof(FastPForBlockEncoding) => FastPForBlockEncoding.Instance,
        nameof(StreamVByteBlockEncoding) => StreamVByteBlockEncoding.Instance,
        nameof(Simple8bBlockEncoding) => Simple8bBlockEncoding.Instance,
        nameof(ParquetDeltaBlockEncoding) => ParquetDeltaBlockEncoding.Instance,
        _ => throw new InvalidOperationException("Unknown block encoding: " + type)
    };

    private static uint[] CreateValues(string distribution)
    {
        Random rng = new Random(42);
        int length = distribution == "Tail" ? 513 : 4096;
        uint[] values = new uint[length];

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = distribution switch
            {
                "Zero" => 0,
                "Tiny" => (uint)rng.Next(0, 128),
                "U16" => (uint)rng.Next(0, 65_536),
                "Random" => RandomHelper.NextUInt32(rng),
                "Outliers" => (uint)(i & 15),
                "Tail" => (uint)rng.Next(0, 1_024),
                "Sorted" => (uint)((i * 100) + rng.Next(0, 100)),
                _ => throw new InvalidOperationException("Unknown distribution: " + distribution)
            };
        }

        if (distribution == "Outliers")
        {
            for (int i = 127; i < values.Length; i += 256)
                values[i] = uint.MaxValue;

            for (int i = 191; i < values.Length; i += 256)
                values[i] = 1U << 31;
        }

        return values;
    }
}