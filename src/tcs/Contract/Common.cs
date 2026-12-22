namespace Common;

// IsLibrary: a file of the standard library, of the engine or of an extension. Some forms can be written only there.
record struct SourceFile(string Path, string Text, bool IsLibrary);

// A stretch of a source file: the number of the file in the order they were handed over, its first byte and the byte behind it (UTF-8).
record struct Place(int File, int Start, int End);

// Something the writer has to change. Only Parse and Bind make these.
record struct Error(Place At, string Text);

// A file as the later layers know it. LineStarts holds the first byte of each line, so that a Place can be shown as a line without the text.
record struct FileInfo(string Path, List<int> LineStarts);

static class Lines
{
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
