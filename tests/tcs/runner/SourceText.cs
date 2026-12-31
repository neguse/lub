using System.Text;

namespace TcsTests;

record SourceText(string Path, string Text, bool IsLibrary)
{
    // The number of the first byte of each character, and at the end how many bytes there are. tcs counts bytes, and the C# compiler characters.
    public static int[] StartsOf(string text)
    {
        var bytes = new int[text.Length + 1];
        for (var i = 0; i < text.Length; i++)
            bytes[i + 1] = bytes[i] + (char.IsLowSurrogate(text[i]) ? 0 : char.IsHighSurrogate(text[i]) ? 4 : Encoding.UTF8.GetByteCount(text.AsSpan(i, 1)));
        return bytes;
    }

    public string NameIn(string root) => System.IO.Path.GetRelativePath(root, Path).Replace('\\', '/');
    public bool IsIn(string folder) => Path.Replace('\\', '/').Contains($"/{folder}/");
}
