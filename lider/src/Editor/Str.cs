// String tools used by the editor core.
// Strings are UTF-8 and positions count bytes (same as Lite XL).
// Functions that return the same results as Lua's string functions (sub, find, rep) match their names and arguments.
using LiderCore;

namespace LiderEditor;

static class Str
{
    // Replacement for Lite XL's math.huge (upper limit of lines and columns)
    public const int Huge = 1 << 30;

    public static int Len(string s)
    {
        return s.ByteCount();
    }

    // count bytes from byte start (from 0). Clamps outside the range
    public static string Slice(string s, int start, int count)
    {
        var u = s;
        if (start < 0)
            start = 0;
        if (start > u.ByteCount())
            start = u.ByteCount();
        if (count > u.ByteCount() - start)
            count = u.ByteCount() - start;
        if (count <= 0)
            return "";
        if (start == 0 && count == u.ByteCount())
            return s;
        return u.Slice(start, count);
    }

    // From byte start (from 0) to the end
    public static string From(string s, int start)
    {
        return Slice(s, start, Huge);
    }

    // Lua's string.sub (i and j from 1, negatives count from the end)
    public static string Sub(string s, int i, int j)
    {
        var n = Len(s);
        if (i < 0)
            i = Math.Max(n + i + 1, 1);
        else if (i == 0)
            i = 1;
        if (j < 0)
            j = n + j + 1;
        else if (j > n)
            j = n;
        if (i > j)
            return "";
        return Slice(s, i - 1, j - i + 1);
    }

    // The byte at byte at (from 0) (-1 outside the range)
    public static int Byte(string s, int at)
    {
        var u = s;
        return at >= 0 && at < u.ByteCount() ? u.ByteAt(at) : -1;
    }

    // Whether it is a byte from the 2nd byte onward of a UTF-8 character
    public static bool IsCont(int b)
    {
        return b >= 0x80 && b < 0xC0;
    }

    // Lua's %s
    public static bool IsSpace(int b)
    {
        return b == 32 || (b >= 9 && b <= 13);
    }

    // Byte position of the first occurrence of needle in s from byte from (from 0) onward (-1 if none)
    public static int Find(string s, string needle, int from)
    {
        var h = s;
        var n = needle;
        if (from < 0)
            from = 0;
        if (n.ByteCount() == 0)
            return from <= h.ByteCount() ? from : -1;
        var first = n.ByteAt(0);
        for (var i = from; i + n.ByteCount() <= h.ByteCount(); i++)
        {
            if (h.ByteAt(i) != first)
                continue;
            var j = 1;
            while (j < n.ByteCount() && h.ByteAt(i + j) == n.ByteAt(j))
                j++;
            if (j == n.ByteCount())
                return i;
        }
        return -1;
    }

    // Whether s has prefix at byte from (from 0)
    public static bool At(string s, int from, string prefix)
    {
        var h = s;
        var p = prefix;
        if (from < 0 || from + p.ByteCount() > h.ByteCount())
            return false;
        for (var i = 0; i < p.ByteCount(); i++)
            if (h.ByteAt(from + i) != p.ByteAt(i))
                return false;
        return true;
    }

    public static string Repeat(string s, int n)
    {
        var r = "";
        for (var i = 0; i < n; i++)
            r = $"{r}{s}";
        return r;
    }

    // Byte count of the leading spaces and tabs (Lua's ^[ \t]*)
    public static int IndentLength(string s)
    {
        var u = s;
        var i = 0;
        while (i < u.ByteCount() && (u.ByteAt(i) == 32 || u.ByteAt(i) == 9))
            i++;
        return i;
    }

    // Whether everything from byte from (from 0) onward is whitespace
    public static bool BlankFrom(string s, int from)
    {
        var u = s;
        for (var i = Math.Max(0, from); i < u.ByteCount(); i++)
            if (!IsSpace(u.ByteAt(i)))
                return false;
        return true;
    }

    // Position of the first non-whitespace byte (from 0; -1 if none)
    public static int FirstInk(string s)
    {
        var u = s;
        for (var i = 0; i < u.ByteCount(); i++)
            if (!IsSpace(u.ByteAt(i)))
                return i;
        return -1;
    }

    // Byte count of a character, from its first byte
    public static int RuneBytes(int lead)
    {
        return Utf8.RuneBytes(lead);
    }

    // Codepoint of the character starting at byte at of u
    public static int Decode(string u, int at)
    {
        int lead = u.ByteAt(at);
        var n = Utf8.RuneBytes(lead);
        if (n == 1 || at + n > u.ByteCount())
            return lead;
        var cp = lead & (0x7F >> n);
        for (var i = 1; i < n; i++)
            cp = (cp << 6) | (u.ByteAt(at + i) & 0x3F);
        return cp;
    }

    // Column count (tab is tab columns, full-width is 2 columns)
    public static int Cells(string s, int tab)
    {
        var u = s;
        var cells = 0;
        var at = 0;
        while (at < u.ByteCount())
        {
            int b = u.ByteAt(at);
            if (b < 0x80)
            {
                cells += b == 9 ? tab : 1;
                at++;
                continue;
            }
            cells += Utf8.CellWidth(Decode(u, at));
            at += Math.Max(1, Utf8.RuneBytes(b));
        }
        return cells;
    }

    // Turns tabs into tab columns of spaces
    public static string ExpandTabs(string s, int tab)
    {
        if (!s.Contains("\t"))
            return s;
        return s.Replace("\t", Repeat(" ", tab));
    }

    // Lua's string.lower (ASCII only)
    public static string Lower(string s)
    {
        return s.ToLowerAscii();
    }
}
