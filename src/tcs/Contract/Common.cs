namespace Common;

// Text: null for bytes that are not UTF-8.
// IsLibrary: a file of the standard library, of the engine or of an extension. Some forms can be written only there.
record struct SourceFile(string Path, string? Text, bool IsLibrary);

// A stretch of a source file: the number of the file, its first byte and the byte behind it (UTF-8).
record struct Place(int File, int Start, int End);

// Where a piece of source stands: its file, and the first byte of its name. The piece is a method with its lambdas, all initial values in a
// class (under the name of the class), the initial value of a static, or the value behind the `=` of a part.
record struct Home(int File, int Start);

// A stretch inside of a piece, counted from its Home: so what was made of a piece stays the same when only something above it has changed.
record struct Span(int Start, int End);

// Something the writer has to change. Only Parse and Bind make these.
record struct Error(Place At, string Text);

// A file as the later layers know it. LineStarts holds the first byte of each line, so that a Place can be shown as a line without the text.
class FileInfo
{
    public required string Path;
    public required List<int> LineStarts;
}

static class Lines
{
    // The first byte of each line.
    public static List<int> StartsOf(List<byte> text)
    {
        List<int> starts = [0];
        for (var i = 0; i < text.Count; i++)
            if (text[i] == '\n') starts.Add(i + 1);
        return starts;
    }

    // The number of the line, from 0, in which a byte stands.
    public static int At(List<int> lineStarts, int start)
    {
        var line = 0;
        var end = lineStarts.Count;
        while (end - line > 1)
        {
            var middle = (line + end) / 2;
            if (lineStarts[middle] <= start) line = middle;
            else end = middle;
        }
        return line;
    }
}
