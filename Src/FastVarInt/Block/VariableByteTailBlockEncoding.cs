using System.Buffers.Binary;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;

namespace Genbox.FastVarInt.Block;

/// <summary>Frames full blocks of 128 values with a leading block-value count and a VariableByte tail.</summary>
public abstract class VariableByteTailBlockEncoding : IIntegerBlockEncoding
{
    private protected const int ValuesPerBlock = 128;

    private protected VariableByteTailBlockEncoding() {}

    /// <inheritdoc />
    public int GetMaxEncodedLength(int valueCount) => BlockEncodingHelper.ToMaxLength(valueCount, sizeof(uint) + GetMaxBlocksLength(valueCount / ValuesPerBlock) + VariableByte.GetMaxLength(valueCount % ValuesPerBlock));

    /// <inheritdoc />
    public bool TryEncode(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten)
    {
        bytesWritten = 0;
        int blockValues = values.Length - (values.Length % ValuesPerBlock);

        if (!BinaryPrimitives.TryWriteUInt32LittleEndian(destination, (uint)blockValues))
            return false;

        destination = destination.Slice(sizeof(uint));
        if (!TryEncodeBlocks(values.Slice(0, blockValues), destination, out int blockBytes) || !VariableByte.TryEncode(values.Slice(blockValues), destination.Slice(blockBytes), out int tailBytes))
            return false;

        bytesWritten = sizeof(uint) + blockBytes + tailBytes;
        return true;
    }

    /// <inheritdoc />
    public bool TryGetValueCount(ReadOnlySpan<byte> source, out int valueCount)
    {
        valueCount = 0;
        if (!TryReadBlockValues(source, out int blockValues))
            return false;

        source = source.Slice(sizeof(uint));
        if (!TrySkipBlocks(source, blockValues / ValuesPerBlock, out int blockBytes))
            return false;

        long count = blockValues + (long)VariableByte.CountValues(source.Slice(blockBytes));
        if (count > int.MaxValue)
            return false;

        valueCount = (int)count;
        return true;
    }

    /// <inheritdoc />
    public bool TryDecode(ReadOnlySpan<byte> source, Span<uint> destination, out int valuesWritten, out int bytesRead)
    {
        valuesWritten = 0;
        bytesRead = 0;

        if (!TryReadBlockValues(source, out int blockValues) || destination.Length < blockValues)
            return false;

        ReadOnlySpan<byte> blocks = source.Slice(sizeof(uint));
        if (!TryDecodeBlocks(blocks, destination.Slice(0, blockValues), out int blockBytes) || !VariableByte.TryDecode(blocks.Slice(blockBytes), destination.Slice(blockValues), out int tailValues))
            return false;

        valuesWritten = blockValues + tailValues;
        bytesRead = source.Length;
        return true;
    }

    private protected abstract long GetMaxBlocksLength(int blockCount);
    private protected abstract bool TryEncodeBlocks(ReadOnlySpan<uint> values, Span<byte> destination, out int bytesWritten);
    private protected abstract bool TrySkipBlocks(ReadOnlySpan<byte> source, int blockCount, out int bytesRead);
    private protected abstract bool TryDecodeBlocks(ReadOnlySpan<byte> source, Span<uint> values, out int bytesRead);

    private static bool TryReadBlockValues(ReadOnlySpan<byte> source, out int blockValues)
    {
        blockValues = 0;
        if (source.Length % sizeof(uint) != 0 || !BinaryPrimitives.TryReadUInt32LittleEndian(source, out uint count) || count > int.MaxValue || count % ValuesPerBlock != 0)
            return false;

        blockValues = (int)count;
        return true;
    }
}