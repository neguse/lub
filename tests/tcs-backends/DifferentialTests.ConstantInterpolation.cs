namespace TinyCs.Backends.Tests;

// An interpolated string whose holes are all non-null string constants with no alignment or format is a constant (C# 10).
// It can initialize a const, be a parameter default, a case label and a constant pattern, and other constants can be built from it
public class ConstantInterpolationDifferentialTests
{
    [CFact]
    public void Interpolation_OfStringConstantsIsConstant()
    {
        var output = Backends.AssertParity("""
            using System;
            public class P
            {
                const string A = "ab";
                const string B = "cd";
                const string Plain = $"abc";
                const string Empty = $"";
                const string Hole = $"{A}c";
                const string Nested = $"{$"{A}"}d";
                const string FromConst = $"{Hole}-{Nested}";
                const string Name = $"{nameof(P)}";
                const string Joined = $"{A}" + $"{B}";
                const string Operation = $"{(A + B)}";
                const string Braces = $"{{x}}{A}";
                const string Verbatim = $@"{A}\n";

                static string Default(string s = $"{A}c") => s;

                static string Case(string s)
                {
                    switch (s)
                    {
                        case $"{A}c": return "case";
                        default: return "default";
                    }
                }

                static string Arm(string s) => s switch { $"{B}{A}" => "arm", _ => "other" };

                public static void Main()
                {
                    Console.WriteLine(Plain + "|[" + Empty + "]|" + Hole + "|" + Nested + "|" + FromConst + "|" + Name);
                    Console.WriteLine(Joined + "|" + Operation + "|" + Braces + "|" + Verbatim);
                    Console.WriteLine(Default() + "|" + Default("x"));
                    Console.WriteLine(Case("abc") + "|" + Case("ab"));
                    Console.WriteLine(Arm("cdab") + "|" + Arm("abcd"));
                    string v = "abc";
                    Console.WriteLine(v is $"{A}c");
                    Console.WriteLine(v is $"{B}");
                }
            }
            """, "P");
        Assert.Equal("abc|[]|abc|abd|abc-abd|P\nabcd|abcd|{x}ab|ab\\n\nabc|x\ncase|default\narm|other\nTrue\nFalse", output);
    }
}
