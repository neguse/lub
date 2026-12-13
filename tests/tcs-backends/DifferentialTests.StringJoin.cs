namespace TinyCs.Backends.Tests;

// string.Join writes each kind of element (string, int, float, bool, char, enum) the way concatenation writes it, for a List, an array,
// the Keys / Values of a Dictionary, a generic method, and strings given as arguments. The same program runs on .NET, C and the tcs VM
public class StringJoinDifferentialTests
{
    [CFact]
    public void Join_EveryKindOfElementMatchesDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public enum Color { Red, Blue }
            [Flags] public enum Bits { A = 1, B = 2 }
            public static class P
            {
                static string J<T>(List<T> xs) { return string.Join("+", xs); }
                public static void Main()
                {
                    Console.WriteLine(string.Join(",", new List<string> { "a", null, "c" }));
                    Console.WriteLine(string.Join(null, new string[] { "a", "b" }));
                    Console.WriteLine(string.Join(", ", new List<int> { 0, -1, int.MaxValue, int.MinValue }));
                    Console.WriteLine(string.Join(",", new byte[] { 0, 200 }));
                    Console.WriteLine(string.Join(",", new float[] { 0.1f, -0f, 1E+10f, float.NaN }));
                    Console.WriteLine(string.Join(",", new List<bool> { true, false }));
                    Console.WriteLine(string.Join(",", new List<char> { 'A', 'b' }) + "|" + string.Join("", new char[] { 'x', 'y', 'z' }));
                    Console.WriteLine(string.Join(",", new List<Color> { Color.Blue, (Color)7 }));
                    Console.WriteLine(string.Join(";", new Bits[] { Bits.A | Bits.B, Bits.B, (Bits)0, (Bits)4 }));
                    var d = new Dictionary<char, float> { { 'k', 1.5f }, { 'l', 2f } };
                    Console.WriteLine(string.Join(",", d.Keys) + "|" + string.Join(",", d.Values));
                    Console.WriteLine(J(new List<int> { 1, 2 }) + "|" + J(new List<char> { 'p', 'q' }) + "|" + J(new List<Color> { Color.Red })
                        + "|" + J(new List<string> { "s", "t" }) + "|" + J(new List<bool> { true }) + "|" + J(new List<float> { 2.5f }));
                    Console.WriteLine(string.Join("-", "a", "b") + "|" + string.Join("-", "a", "b", "c", "d"));
                    Console.WriteLine("[" + string.Join(",", new List<int>()) + "][" + string.Join(",", new List<char>()) + "]");
                }
            }
            """, "P");
        Assert.Equal("""
            a,,c
            ab
            0, -1, 2147483647, -2147483648
            0,200
            0.1,-0,1E+10,NaN
            True,False
            A,b|xyz
            Blue,7
            A, B;B;0;4
            k,l|1.5,2
            1+2|p+q|Red|s+t|True|2.5
            a-b|a-b-c-d
            [][]
            """, output);
    }

    // An element that is not stringified (a T?, object) stops with a diagnostic; `tcs vm` and `tcs c` stop the same way
    [Theory]
    [InlineData("Console.WriteLine(string.Join(\",\", new List<int?> { 1 }));", "UnsupportedToString(int?)")]
    [InlineData("Console.WriteLine(string.Join(\",\", new List<float?>()));", "UnsupportedToString(float?)")]
    [InlineData("Console.WriteLine(string.Join(\",\", new List<object> { 1 }));", "UnsupportedToString(object)")]
    public void Join_ElementsThatAreNotStringified_StopWithDiagnostic(string statement, string rule)
    {
        var program = $$"""
            using System;
            using System.Collections.Generic;
            public static class P
            {
                public static void Main()
                {
                    {{statement}}
                }
            }
            """;
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([program], "P"),
                     () => Backends.EmitC([program], "P"),
                 })
        {
            var error = Assert.Throws<InvalidOperationException>(run);
            Assert.Contains("TCS1001", error.Message);
            Assert.Contains(rule, error.Message);
        }
    }

    // An element type that a generic method only gets when it is closed is refused for that instance, where the generic joins (before either backend)
    [Fact]
    public void Join_UnstringifiedElementOfAClosedGeneric_StopsBothBackends()
    {
        var program = """
            using System;
            using System.Collections.Generic;
            public static class P
            {
                static string J<T>(List<T> xs) { return string.Join(",", xs); }
                public static void Main()
                {
                    Console.WriteLine(J(new List<int?> { 1 }));
                }
            }
            """;
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([program], "P"),
                     () => Backends.EmitC([program], "P"),
                 })
        {
            var error = Assert.ThrowsAny<Exception>(run);
            Assert.Contains("(5,38): error TCS1001: unsupported syntax: UnsupportedToString(int?)", error.Message);
        }
    }
}
