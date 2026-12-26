namespace Formatting;

// The bytes of a text, and the lines and columns that they make. A place is the number of a byte.
class Layout
{
    public const int Level = 4; // the width of one level, and of a tab

    public required List<byte> Source;

    // 0 behind the last one.
    public int At(int place) => place < Source.Count ? Source[place] : 0;

    // How wide the bytes are, behind `column` others on their line.
    public int Width(int from, int to, int column)
    {
        var at = column;
        for (var i = from; i < to; i++)
        {
            int b = Source[i];
            // Columns are counted as C# counts them, in UTF-16.
            if (b == '\t') at += Level - at % Level;
            else if (b < 0x80 || b >= 0xC0) at += b >= 0xF0 ? 2 : 1;
        }
        return at - column;
    }

    // How wide they are where they stand.
    public int WidthHere(int from, int to) => Width(from, to, Width(LineStart(0, from), from, 0));

    // Behind the last line break between the two places, or the first of them.
    public int LineStart(int from, int to)
    {
        var at = to;
        while (at > from && Source[at - 1] != '\n') at--;
        return at;
    }

    // Behind the first line break between the two places, or the last of them.
    public int NextLine(int from, int to)
    {
        for (var i = from; i < to; i++)
            if (Source[i] == '\n') return i + 1;
        return to;
    }

    public int CountLines(int from, int to)
    {
        var lines = 0;
        for (var i = from; i < to; i++) lines += Source[i] == '\n' ? 1 : 0;
        return lines;
    }

    public int PastSpaces(int from)
    {
        var at = from;
        while (At(at) == ' ' || At(at) == '\t') at++;
        return at;
    }

    public bool HasSpace(int from, int to) => Has(from, to, ' ') || Has(from, to, '\t');

    public bool Has(int from, int to, int wanted)
    {
        for (var i = from; i < to; i++)
            if (Source[i] == wanted) return true;
        return false;
    }
}
