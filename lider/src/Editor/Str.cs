// Byte-level text tools of the editor core.
// Positions count bytes from 0, and a position outside the text is clamped (the core passes Huge for "to the end").
using LiderCore;

namespace LiderEditor;

static class Str
{
    // Replacement for Lite XL's math.huge (upper limit of lines and columns)
    public const int Huge = 1 << 30;

    // count bytes from byte start
    public static string Slice(string s, int start, int count)
    {
        var from = Math.Clamp(start, 0, s.ByteCount());
        var size = Math.Clamp(count, 0, s.ByteCount() - from);
        return s.Slice(from, size);
    }

    // From byte start to the end
    public static string From(string s, int start) => s.Slice(Math.Clamp(start, 0, s.ByteCount()));

    // The byte at byte at (-1 outside the text)
    public static int Byte(string s, int at) => at >= 0 && at < s.ByteCount() ? s.ByteAt(at) : -1;

    // Position of the first byte of the character that byte at belongs to
    public static int CharStart(string s, int at)
    {
        while (at < s.ByteCount() && (s.ByteAt(at) & 0xC0) == 0x80)
            at--;
        return at;
    }

    // Lua's %s
    public static bool IsSpace(int b) => b == ' ' || (b >= 9 && b <= 13);

    // Whether s has part at byte at
    public static bool At(string s, int at, string part)
    {
        if (at < 0 || at + part.ByteCount() > s.ByteCount())
            return false;
        for (var i = 0; i < part.ByteCount(); i++)
            if (s.ByteAt(at + i) != part.ByteAt(i))
                return false;
        return true;
    }

    // Byte count of the leading spaces and tabs (Lua's ^[ \t]*)
    public static int IndentLength(string s)
    {
        var i = 0;
        while (i < s.ByteCount() && (s.ByteAt(i) == ' ' || s.ByteAt(i) == '\t'))
            i++;
        return i;
    }

    // Whether everything from byte from onward is whitespace
    public static bool BlankFrom(string s, int from)
    {
        for (var i = Math.Max(0, from); i < s.ByteCount(); i++)
            if (!IsSpace(s.ByteAt(i)))
                return false;
        return true;
    }

    // Position of the first non-whitespace byte (-1 if none)
    public static int FirstInk(string s)
    {
        for (var i = 0; i < s.ByteCount(); i++)
            if (!IsSpace(s.ByteAt(i)))
                return i;
        return -1;
    }

    // Column count (a tab is tab columns, full-width is 2 columns)
    public static int Columns(string s, int tab)
    {
        var cells = 0;
        for (var at = 0; at < s.ByteCount(); at = s.NextAt(at))
            cells += s.ByteAt(at) == '\t' ? tab : Cells.OfCode(s.CodeAt(at));
        return cells;
    }
}
