namespace TinyCs.Backends.Tests;

// Enum string conversion (ToString / string concatenation / interpolation / Console.WriteLine) gives, like .NET's
// Enum.ToString, the member name; for [Flags] (and format F) the names joined with ", "; for values that cannot be represented,
// the number (#133). Format D gives the number. The same holds for uint / byte / sbyte enums. Members with the same value
// and their order follow .NET's EnumInfo (values in unsigned ascending order). The expected values are the stdout of running the same
// program on CoreCLR
public class EnumToStringDifferentialTests
{
    [CFact]
    public void Enums_ToStringMatchesDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            public enum Color { Red, Green, Blue }
            public enum Dup { A = 1, B = 1, C = 2, D = 0 }
            public enum Neg { M = -1, Z = 0, P = 1 }
            [Flags] public enum Fl { None = 0, A = 1, B = 2, AB = 3, C = 4, Big = 16 }
            [Flags] public enum NoZero { X = 1, Y = 2 }
            [Flags] public enum WithNeg { A = 1, All = -1 }
            [Flags] public enum Ov { A = 1, B = 3, C = 6 }
            [System.Flags] public enum Sorted { Z = 0, Z2 = 0, A = 1, A2 = 1, B = 2 }
            public enum Many { M0, M1, M2, M3, M4, M5, M6, M7, M8, M9, M10, M11, M12, M13, M14, M15, M16, M17, D7 = 7, M19 }
            public enum Many2 { X0 = 5, X1 = 1, X2 = 5, X3 = 2, X4, X5, X6, X7, X8, X9, X10, X11, X12, X13, X14, X15, X16, X17, X18, X19, X20, X21, X22, X23, X24, X25, X26, X27, X28, X29, X30, X31, X32, X33 }
            public enum Empty { }
            public enum U : uint { A = 1, Hi = 0x80000000 }
            [Flags] public enum UF : uint { A = 1, Top = 0x80000000 }
            public enum B : byte { X = 1, Y = 200 }
            public enum S : sbyte { M = -1, N = 3 }
            public class Holder { public Color Tint = Color.Blue; public Color Get() { return Tint; } }
            public static class P
            {
                static Color Pick() { return Color.Green; }
                public static void Main()
                {
                    Color c = Color.Green;
                    Console.WriteLine(c.ToString());
                    Console.WriteLine(Pick().ToString());
                    Console.WriteLine("" + Pick());
                    Console.WriteLine(c);
                    Console.WriteLine(Color.Blue + "|" + ((Color)7) + "|" + ((Color)(-2)));
                    Console.WriteLine(Dup.A + "|" + Dup.B + "|" + ((Dup)0) + "|" + Dup.C);
                    Console.WriteLine(Neg.M + "|" + ((Neg)(-5)));
                    Console.WriteLine(((Fl)0) + "|" + (Fl.A | Fl.B) + "|" + (Fl.A | Fl.C) + "|" + ((Fl)7) + "|" + ((Fl)8) + "|" + ((Fl)21) + "|" + ((Fl)(-1)));
                    Console.WriteLine(((NoZero)0) + "|" + ((NoZero)3) + "|" + ((NoZero)4) + "|" + ((NoZero)5));
                    Console.WriteLine(((WithNeg)(-1)) + "|" + ((WithNeg)(-2)) + "|" + ((WithNeg)1) + "|" + ((WithNeg)0));
                    Console.WriteLine(((Ov)7) + "|" + ((Ov)5) + "|" + ((Ov)3));
                    Console.WriteLine(((Sorted)0) + "|" + ((Sorted)1) + "|" + ((Sorted)3));
                    Console.WriteLine(Many.D7 + "|" + Many.M7 + "|" + Many.M19);
                    Console.WriteLine(Many2.X0 + "|" + Many2.X2 + "|" + ((Many2)1));
                    Console.WriteLine("empty:" + ((Empty)0) + "|" + ((Empty)3));
                    Color? n = Color.Green;
                    Color? none = null;
                    Console.WriteLine(n + "|" + none + "|" + $"{n}" + "|" + n.ToString() + "|" + none.ToString() + "|");
                    Console.WriteLine(n);
                    Console.WriteLine($"{Color.Green}/{Fl.A | Fl.Big}/{c,7}|");
                    string s = "s:";
                    s += c;
                    s += Fl.A | Fl.C;
                    Console.WriteLine(s);
                    var h = new Holder();
                    Console.WriteLine(h.Tint + "|" + h.Get().ToString());
                    Console.WriteLine("fmt:" + c.ToString("G") + "|" + c.ToString("g") + "|" + c.ToString("D") + "|" + c.ToString("d") + "|" + c.ToString("F") + "|" + ((Color)3).ToString("F") + "|" + ((Color)3).ToString("G") + "|" + (Fl.A | Fl.C).ToString("D") + "|" + (Fl.A | Fl.C).ToString("F"));
                    Console.WriteLine($"interp:{c:G}|{c:F}|{c:D}|{(Color)3:F}|{(Color)3:g}|{Fl.AB | Fl.Big:F}|{n:G}|{none:G}|");
                    Console.WriteLine("unsigned:" + U.A + "|" + U.Hi + "|" + (UF)(1 | 0) + "|" + (UF.A | UF.Top) + "|" + ((UF)2));
                    Console.WriteLine("small:" + B.Y + "|" + (int)B.Y + "|" + S.M + "|" + (int)S.M + "|" + (S)3 + "|" + (B)7);
                    Console.WriteLine(Color.Red);
                }
            }
            """, "P");
        Assert.Equal("""
            Green
            Green
            Green
            Green
            Blue|7|-2
            A|A|D|C
            M|-5
            None|AB|A, C|AB, C|8|A, C, Big|-1
            0|X, Y|4|5
            All|-2|A|0
            A, C|5|B
            Z|A2|A2, B
            M7|M7|M19
            X2|X2|X1
            empty:0|3
            Green||Green|Green||
            Green
            Green/A, Big/  Green|
            s:GreenA, C
            Blue|Blue
            fmt:Green|Green|1|1|Green|Green, Blue|3|5|A, C
            interp:Green|Green|1|Green, Blue|3|AB, Big|Green||
            unsigned:A|Hi|A|A, Top|2
            small:Y|200|M|-1|N|7
            Red
            """.ReplaceLineEndings("\n"), output);
    }

    // Every value of a range gets the name .NET gives it: values that are far apart or negative, more than 32 members with
    // equal values (where .NET's binary search picks the name), and [Flags] members with equal values
    [CFact]
    public void Enums_EveryValueOfARangeMatchesDotnet()
    {
        Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public enum Sparse { Low = -1000000, Minus = -3, Zero = 0, Seven = 7, Sixty = 60, High = 1000000, Top = 2147483647 }
            public enum Wide { W0 = 0, W1 = 7, W2 = 14, W3 = 21, W4 = 5, W5 = 12, W6 = 19, W7 = 3, W8 = 10, W9 = 17, W10 = 1, W11 = 8, W12 = 15, W13 = 22, W14 = 6, W15 = 13, W16 = 20, W17 = 4, W18 = 11, W19 = 18, W20 = 2, W21 = 9, W22 = 16, W23 = 0, W24 = 7, W25 = 14, W26 = 21, W27 = 5, W28 = 12, W29 = 19, W30 = 3, W31 = 10, W32 = 17, W33 = 1, W34 = 8, W35 = 15, W36 = 22, W37 = 6, W38 = 13, W39 = 20 }
            [Flags] public enum Bits { None = 0, A = 1, A2 = 1, B = 2, AB = 3, AB2 = 3, C = 4, Hi = 64 }
            public static class P
            {
                public static void Main()
                {
                    var line = new List<string>();
                    for (int v = -5; v <= 70; v++)
                    {
                        line.Clear();
                        line.Add(((Sparse)v).ToString());
                        line.Add(((Wide)v).ToString());
                        line.Add(((Wide)v).ToString("F"));
                        line.Add(((Bits)v).ToString());
                        Console.WriteLine(string.Join("|", line));
                    }
                    Console.WriteLine(Sparse.Low + "|" + Sparse.High + "|" + Sparse.Top + "|" + (Sparse)(-2147483647));
                    var all = new List<Wide>();
                    for (int v = 0; v < 25; v++) all.Add((Wide)v);
                    Console.WriteLine(string.Join(",", all));
                }
            }
            """, "P");
    }

    // A comma after the last attribute of a list changes nothing: the enum is [Flags] all the same
    [CFact]
    public void FlagsWithTrailingComma_ToStringMatchesDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            [Flags,] public enum One { A = 1, B = 2 }
            [Serializable, Flags,] public enum Two { A = 1, B = 2 }
            [type: Flags,] public enum Target { A = 1, B = 2 }
            public static class P
            {
                [Obsolete,] static int F() { return 1; }
                public static void Main()
                {
            #pragma warning disable CS0612
                    Console.WriteLine((One.A | One.B) + "|" + (Two.A | Two.B) + "|" + (Target.A | Target.B) + "|" + F());
            #pragma warning restore CS0612
                }
            }
            """, "P");

        Assert.Equal("A, B|A, B|A, B|1", output);
    }
}
