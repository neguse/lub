// Where a place in a text is in another version of it: behind as many characters that are not white space, so at the same one if nothing else has changed.
// Lines count from 1, and columns count from 1 by byte position.

namespace LiderEditor;

class Ink
{
    public required List<string> Before;
    public required List<string> After;
    // How many bytes that are not white space stand in front of each line, and in the whole text
    public required List<int> InkBefore;
    public required List<int> InkAfter;

    public static Ink Make(List<string> before, List<string> after) => new Ink { Before = before, After = after, InkBefore = Count(before), InkAfter = Count(after) };

    static List<int> Count(List<string> lines)
    {
        List<int> counts = [0];
        var n = 0;
        foreach (var line in lines)
        {
            n += InkOf(line, line.ByteCount());
            counts.Add(n);
        }
        return counts;
    }

    static int InkOf(string line, int bytes)
    {
        var n = 0;
        for (var i = 0; i < bytes; i++)
            if (!Str.IsSpace(line.ByteAt(i)))
                n++;
        return n;
    }

    // Where (line, col) of the text before is in the one after
    public (int Line, int Col) Moved(int line, int col)
    {
        var text = Before[line - 1];
        var here = InkOf(text, col - 1);
        var n = InkBefore[line - 1] + here;
        var isInFront = col <= text.ByteCount() && !Str.IsSpace(text.ByteAt(col - 1));
        // Behind the last character in front of it on its line, or in front of the one behind it
        if (here > 0 && (!isInFront || !Str.IsSpace(text.ByteAt(col - 2))))
        {
            var (l, c) = At(n - 1);
            return (l, Math.Min(c, After[l - 1].ByteCount()) + 1);
        }
        if (isInFront)
            return At(n);
        // Nothing stands in front of it on its line: as many lines below the last text as before
        var last = line - 1;
        while (last > 0 && InkBefore[last - 1] == n)
            last--;
        var above = n == 0 ? 0 : At(n - 1).Line;
        var below = n >= InkAfter[After.Count] ? After.Count : At(n).Line;
        var to = Math.Min(above + line - last, below);
        return (to, Math.Min(col, Str.IndentLength(After[to - 1]) + 1));
    }

    // Where byte number n (from 0) of those that are not white space stands. Behind the last one it is the end of the text
    (int Line, int Col) At(int n)
    {
        var line = 1;
        var end = After.Count;
        while (line < end)
        {
            var middle = (line + end) / 2;
            if (InkAfter[middle] > n)
                end = middle;
            else
                line = middle + 1;
        }
        var text = After[line - 1];
        var rest = n - InkAfter[line - 1];
        var at = 0;
        while (at < text.ByteCount() && (rest > 0 || Str.IsSpace(text.ByteAt(at))))
        {
            if (!Str.IsSpace(text.ByteAt(at)))
                rest--;
            at++;
        }
        return (line, at + 1);
    }
}
