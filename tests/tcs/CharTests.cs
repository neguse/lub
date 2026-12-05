namespace TinyCs.Tests;

// T251: char is an integer code unit (il-spec §3). Makes literal / s[i] / arithmetic / comparison /
// switch / pattern / stringification (concatenation, interpolation, ToString, WriteLine) / Char.* /
// char arguments of string methods / foreach (char c in s) / List<char> /
// Dictionary<char, V> / const / default match real .NET
public class CharTests
{
    [Fact]
    public void Char_IsIntegerCodeUnit_AcrossTheSurface()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;
            using System.Collections.Generic;
            public class T
            {
                public const char Sep = ',';
                public static string Test()
                {
                    var o = "";
                    char c = 'a';
                    char d = (char)(c + 1);
                    int code = c;
                    int diff = 'z' - c;
                    bool range = c >= 'a' && c <= 'z';
                    char u = char.ToUpper(c);
                    string s = "Hello, World 42";
                    char first = 'H';
                    int digits = 0, letters = 0, spaces = 0;
                    foreach (char ch in new char[] { 'a', '4', ' ', 'B', '2', ' ', 'c' })
                    {
                        if (char.IsDigit(ch)) digits++;
                        else if (char.IsLetter(ch)) letters++;
                        else if (char.IsWhiteSpace(ch)) spaces++;
                    }
                    var parts = s.Split(Sep);
                    var has = s.Contains('4');
                    var rep = s.Replace('l', 'L');
                    var sw = "";
                    switch (first) { case 'H': sw = "h"; break; case 'x': sw = "x"; break; default: sw = "?"; break; }
                    var kind = c is >= 'a' and <= 'z' ? "lower" : "other";
                    var list = new List<char> { 'x', 'y' };
                    var dict = new Dictionary<char, int>();
                    dict['k'] = 5;
                    char def = default(char);
                    char z = '\0';
                    var sb = "";
                    for (char k = 'a'; k <= 'e'; k++) sb += k;
                    o += (d + ":" + code + ":" + diff + ":" + range + ":" + u + ":" + first + ":" + digits + "," + letters + "," + spaces) + "/";
                    o += (parts.Length + ":" + has + ":" + rep + ":" + sw + ":" + kind + ":" + list[1] + ":" + dict['k'] + ":" + (int)def + ":" + (z == 0) + ":" + sb + ":" + c.ToString() + ":" + $"{u}{d}" + ":" + (first == 'H') + ":" + char.ToLower('Q') + ":" + char.IsUpper(first) + ":" + s.StartsWith('H') + ":" + s.EndsWith('2')) + "/";
                    return o;
                }
            }
            """, "T.Test()");
        Assert.Equal("b:97:25:True:A:H:2,3,2/" +
            "2:True:HeLLo, WorLd 42:h:lower:y:5:0:True:abcde:a:Ab:True:q:True:True:True/",
            result);
    }

    // A non-ASCII char literal cannot be mapped to 1 byte, so it is TCS1001 (write it as a string literal)
    [Fact]
    public void NonAsciiCharLiteral_ReportsDiagnostic()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static char Test() => 'é';
            }
            """]);
        Assert.False(result.Success);
        Assert.Single(result.Errors, e => e.Contains("NonAsciiCharLiteral"));
    }

    // A char literal holds exactly one character, as in C#. An unescaped quote closes it, so `''` is empty (CS1011) and `'''` is an empty literal and then an unclosed one.
    // The end of the file leaves it unclosed (CS1010)
    [Theory]
    [InlineData("'''; }", "A.cs(1,51): error CS1011")]
    [InlineData("''; }", "A.cs(1,51): error CS1011")]
    [InlineData("'ab'; }", "A.cs(1,51): error CS1012")]
    [InlineData("'a", "A.cs(1,51): error CS1010")]
    public void MalformedCharLiteral_IsError(string rest, string error)
    {
        var result = Checker.Check(["public class T { public static int Test() => (int)" + rest], ["A.cs"]);
        Assert.Contains(result.Errors, e => e.StartsWith(error, StringComparison.Ordinal));
    }

    // Escaped quotes and newlines, a double quote, and a raw tab are each one character
    [Fact]
    public void CharLiteral_EscapesAndRawTab_AreOneCharacter()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test() => (int)'\'' + " " + (int)'\n' + " " + (int)'\r' + " " + (int)'"' + " " + (int)'\\' + " " + (int)'TAB' + " " + (int)'\u0041';
            }
            """.Replace("TAB", "\t"), "T.Test()");
        Assert.Equal("39 10 13 34 92 9 65", result);
    }

    [Fact]
    public void CharArithmetic_WrapsLikeInt_AndFormats()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    char c = 'x';
                    int n = c * 2 + 1;
                    char next = (char)(c + 2);
                    var caesar = "";
                    foreach (char ch in new char[] { 'a', 'b', 'z' })
                        caesar += (char)('a' + (ch - 'a' + 3) % 26);
                    return n + "|" + next + "|" + caesar + "|" + (c > 'a') + "|" + (c == 120);
                }
            }
            """, "T.Test()");
        Assert.Equal("241|z|dec|True|True", result);
    }
}
