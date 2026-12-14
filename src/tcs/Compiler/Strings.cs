using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Byte-level string utilities (the subset's string has no position APIs)
public static class Strings
{
    public static int ByteLength(string s)
    {
        return new Utf8Bytes(s).Length;
    }

    // From byte start onward
    public static string From(string s, int start)
    {
        var u = new Utf8Bytes(s);
        if (start >= u.Length) return "";
        return u.Slice(start, u.Length - start).ToString();
    }

    // The first n bytes
    public static string Prefix(string s, int n)
    {
        var u = new Utf8Bytes(s);
        if (n >= u.Length) return s;
        return u.Slice(0, n).ToString();
    }

    public static bool IsAsciiLetterOrDigit(int c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
    }

    private static HashSet<string>? _keywords;

    // The keywords of C# (an identifier spelled like one is written with @)
    public static bool IsKeyword(string s)
    {
        if (_keywords == null)
        {
            var k = new HashSet<string>();
            string all = "abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while";
            foreach (var w in all.Split(' ')) k.Add(w);
            _keywords = k;
        }
        return _keywords.Contains(s);
    }
}
