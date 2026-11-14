using static Genbox.FastVarInt.Helpers.BlockEncodingHelper;

namespace Genbox.FastVarInt.Block;

/// <summary>Encodes unsigned 32-bit arrays using BP32: blocks of 128 values in four packs, each with its own bit width. Compatible with <c>BP32_codec</c> in the FastPFor C++ library.</summary>
public sealed class Bp32BlockEncoding : VariableByteTailBlockEncoding
{
    private const int PacksPerBlock = 4;
    private const int ValuesPerPack = ValuesPerBlock / PacksPerBlock;

    private Bp32BlockEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static Bp32BlockEncoding Instance { get; } = new Bp32BlockEncoding();

    private protected override long GetMaxBlocksLength(int blockCount) => blockCount * (PacksPerBlock + (long)(ValuesPerBlock * sizeof(uint)));

    private protected override bool TryEncodeBlocks(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int offset = 0;

        for (int start = 0; start < values.Length; start += ValuesPerBlock)
        {
            if (destination.Length - offset < PacksPerBlock)
                return false;

            Span<byte> widths = destination.Slice(offset, PacksPerBlock);
            offset += PacksPerBlock;

            for (int pack = 0; pack < PacksPerBlock; pack++)
            {
                ReadOnlySpan<uint> packValues = values.Slice(start + (pack * ValuesPerPack), ValuesPerPack);
                int bitWidth = GetMaxBitWidth(packValues);
                int byteLength = GetPackedByteLength(bitWidth, ValuesPerPack);
                if (destination.Length - offset < byteLength)
                    return false;

                // Stored in reverse, because upstream puts the first width in the top byte of a little-endian word.
                widths[3 - pack] = (byte)bitWidth;
                Pack(packValues, bitWidth, destination.Slice(offset, byteLength));
                offset += byteLength;
            }
        }

        bytesWritten = offset;
        return true;
    }

    private protected override bool TrySkipBlocks(ReadOnlySpan<byte> source, int blockCount, out int bytesRead)
    {
        bytesRead = 0;
        int offset = 0;

        for (int block = 0; block < blockCount; block++)
        {
            if (source.Length - offset < PacksPerBlock)
                return false;

            int widths = source[offset] + source[offset + 1] + source[offset + 2] + source[offset + 3];
            int length = PacksPerBlock + GetPackedByteLength(widths, ValuesPerPack);
            if (source.Length - offset < length)
                return false;

            offset += length;
        }

        bytesRead = offset;
        return true;
    }

    private protected override bool TryDecodeBlocks(ReadOnlySpan<byte> source, Span<uint> values, out int bytesRead)
    {
        bytesRead = 0;
        int offset = 0;

        for (int start = 0; start < values.Length; start += ValuesPerBlock)
        {
            if (source.Length - offset < PacksPerBlock)
                return false;

            ReadOnlySpan<byte> widths = source.Slice(offset, PacksPerBlock);
            offset += PacksPerBlock;

            for (int pack = 0; pack < PacksPerBlock; pack++)
            {
                int bitWidth = widths[3 - pack];
                int byteLength = GetPackedByteLength(bitWidth, ValuesPerPack);
                if (bitWidth > MaxBitWidth || source.Length - offset < byteLength)
                    return false;

                Unpack(source.Slice(offset, byteLength), bitWidth, values.Slice(start + (pack * ValuesPerPack), ValuesPerPack));
                offset += byteLength;
            }
        }

        bytesRead = offset;
        return true;
    }
}