using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Block;

namespace Genbox.FastVarInt.Tests;

internal sealed record BlockCodec(IIntegerBlockEncoding Encoding, bool MarksEnd)
{
    // The vectors refer to the encodings by class name.
    internal static readonly Dictionary<string, BlockCodec> All = new[]
    {
        new BlockCodec(Bp32BlockEncoding.Instance, false),
        new BlockCodec(Bp128BlockEncoding.Instance, false),
        new BlockCodec(FastPForBlockEncoding.Instance, false),
        new BlockCodec(StreamVByteBlockEncoding.Instance, true),
        new BlockCodec(Simple8bBlockEncoding.Instance, true),
        new BlockCodec(ParquetDeltaBlockEncoding.Instance, true)
    }.ToDictionary(static x => x.Encoding.GetType().Name);
}