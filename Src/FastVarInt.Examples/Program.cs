using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Block;
using Genbox.FastVarInt.Value;

namespace Genbox.FastVarInt.Examples;

internal static class Program
{
    private static void Main()
    {
        EncodeOneInteger();
        EncodeSignedInteger();
        EncodeArray();
        EncodeSortedArray();
        CompareBlockEncodings();
    }

    // Small numbers take fewer bytes than large ones.
    private static void EncodeOneInteger()
    {
        PrintTitle("One integer with LEB128");

        Leb128Encoding encoding = Leb128Encoding.Instance;
        Span<byte> buffer = new byte[encoding.MaxEncodedLength];

        int length = encoding.Encode(150UL, buffer);
        Console.WriteLine($"Encoded: 150 -> {Convert.ToHexString(buffer[..length])}");

        // Decoding returns false for invalid data instead of throwing.
        if (encoding.TryDecode(buffer[..length], out ulong value, out int bytesRead))
            Console.WriteLine($"Decoded: {value} from {bytesRead} bytes");
    }

    // The encodings take unsigned integers. ZigZag maps signed ones to them, so that small negative numbers stay small.
    private static void EncodeSignedInteger()
    {
        PrintTitle("Signed integers with ZigZag");

        foreach (long value in new long[] { 0, -1, 1, -42 })
        {
            ulong unsigned = ZigZag.Encode(value);
            Console.WriteLine($"{value,3} -> {unsigned,2} -> {ZigZag.Decode(unsigned),3}");
        }
    }

    // Block encodings take a whole array, which is faster and often smaller than one integer at a time.
    private static void EncodeArray()
    {
        PrintTitle("An array with BP128");

        uint[] values = [.. Enumerable.Range(0, 256).Select(static x => (uint)x)];
        Bp128BlockEncoding encoding = Bp128BlockEncoding.Instance;

        // The maximum length is always enough. The actual length is usually much smaller.
        byte[] buffer = new byte[encoding.GetMaxEncodedLength(values.Length)];
        int length = encoding.Encode(values, buffer);
        Console.WriteLine($"Encoded: {values.Length * sizeof(uint)} -> {length} bytes");

        // BP128 data does not mark its own end, so pass exactly the encoded bytes.
        ReadOnlySpan<byte> encoded = buffer.AsSpan(0, length);

        // The count comes from the data. Limit it before allocating if you do not trust the source.
        if (!encoding.TryGetValueCount(encoded, out int valueCount))
            return;

        uint[] decoded = new uint[valueCount];
        if (encoding.TryDecode(encoded, decoded, out int valuesWritten, out _))
            Console.WriteLine($"Decoded: {valuesWritten} values, equal to the original: {values.AsSpan().SequenceEqual(decoded)}");
    }

    // The differences between sorted values are much smaller than the values.
    private static void EncodeSortedArray()
    {
        PrintTitle("A sorted array with Delta and BP128");

        uint[] values = [.. Enumerable.Range(0, 1024).Select(static x => 1_000_000 + ((uint)x * 10))];
        Bp128BlockEncoding encoding = Bp128BlockEncoding.Instance;
        byte[] buffer = new byte[encoding.GetMaxEncodedLength(values.Length)];
        Console.WriteLine($"Without Delta: {encoding.Encode(values, buffer)} bytes");

        uint[] deltas = new uint[values.Length];
        Delta.Encode(values, deltas);
        int length = encoding.Encode(deltas, buffer);
        Console.WriteLine($"With Delta:    {length} bytes");

        // Decode in the opposite order: first the block encoding, then the differences. Delta can work in place.
        uint[] decoded = new uint[values.Length];
        if (!encoding.TryDecode(buffer.AsSpan(0, length), decoded, out _, out _))
            return;

        Delta.Decode(decoded, decoded);
        Console.WriteLine($"Equal to the original: {values.AsSpan().SequenceEqual(decoded)}");
    }

    // All block encodings share an interface, so it is easy to find the smallest one for your data.
    private static void CompareBlockEncodings()
    {
        PrintTitle("Size of 1024 small values with a few large ones");

        uint[] values = [.. Enumerable.Range(0, 1024).Select(static x => x % 100 == 0 ? uint.MaxValue : (uint)x % 16)];
        IIntegerBlockEncoding[] encodings =
        [
            Bp32BlockEncoding.Instance,
            Bp128BlockEncoding.Instance,
            FastPForBlockEncoding.Instance,
            StreamVByteBlockEncoding.Instance,
            Simple8bBlockEncoding.Instance,
            ParquetDeltaBlockEncoding.Instance
        ];

        Console.WriteLine($"{"Not encoded",-25} {values.Length * sizeof(uint),5} bytes");

        foreach (IIntegerBlockEncoding encoding in encodings)
        {
            byte[] buffer = new byte[encoding.GetMaxEncodedLength(values.Length)];
            Console.WriteLine($"{encoding.GetType().Name,-25} {encoding.Encode(values, buffer),5} bytes");
        }
    }

    private static void PrintTitle(string title)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        Console.WriteLine(new string('-', title.Length));
    }
}