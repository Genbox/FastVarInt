using System.Globalization;

namespace Genbox.FastVarInt.Tests;

internal static class VectorFile
{
    private static readonly char[] Parentheses = ['(', ')'];

    internal static string[][] Read(string name)
    {
        using Stream stream = typeof(VectorFile).Assembly.GetManifestResourceStream(name)!;
        using StreamReader reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n').Select(static x => x.Trim()).Where(static x => x.Length != 0 && x[0] != '#').Select(static x => x.Split(' '))];
    }

    // "-" is empty input, and (00*16) repeats a group of bytes.
    internal static byte[] FromHex(string text)
    {
        if (text == "-")
            return [];

        List<byte> bytes = [];

        foreach (string part in text.Split(Parentheses))
        {
            string[] group = part.Split('*');
            int count = group.Length == 1 ? 1 : int.Parse(group[1], CultureInfo.InvariantCulture);
            for (int i = 0; i < count; i++)
                bytes.AddRange(Convert.FromHexString(group[0]));
        }

        return [.. bytes];
    }

    internal static void AssertThrowsTooSmall(Action action)
    {
        Exception? exception = Record.Exception(action);
        Assert.True(exception is ArgumentException or IndexOutOfRangeException, "Expected a too-small destination to throw.");
    }
}