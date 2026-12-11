namespace TinyCs.Backends.Tests;

// A value whose static type is object is written as the value inside it: a boxed number or bool, a string, and null as the empty string.
// `is string` reads the type of the value inside.
// The same program runs on .NET, C and the tcs VM
public class ObjectToStringDifferentialTests
{
    [CFact]
    public void ObjectIsWrittenAsTheValueInside()
    {
        var output = Backends.AssertParity("""
            using System;
            public static class P
            {
                public static void Main()
                {
                    object i = 3;
                    object f = 1.5f;
                    object b = true;
                    object s = "text";
                    object n = null;
                    Console.WriteLine(i);
                    Console.WriteLine("f=" + f);
                    Console.WriteLine($"b={b} s={s} n={n}|");
                    Console.WriteLine(s.ToString() + i.ToString());
                    Console.Write(f);
                    Console.WriteLine();
                    Console.WriteLine((s is string) + " " + (i is string) + " " + (n is string));
                    if (s is string text) Console.WriteLine(text);
                }
            }
            """, "P");
        Assert.Equal("""
            3
            f=1.5
            b=True s=text n=|
            text3
            1.5
            True False False
            text
            """.ReplaceLineEndings("\n"), output);
    }

    // An explicit ToString on a null object faults, as it throws on .NET. Only the text of a null in interpolation, concatenation and Console is empty
    [CTheory]
    [InlineData("Console.WriteLine(o.ToString());")]
    [InlineData("var s = o.ToString(); Console.WriteLine(s);")]
    [InlineData("Console.WriteLine(\"a\" + o.ToString());")]
    public void ToStringOfANullObject_Faults(string statement)
    {
        Assert.Equal("before", Backends.AssertFaultParity($$"""
            using System;
            public static class P
            {
                public static void Main()
                {
                    object o = null;
                    Console.WriteLine("before");
                    {{statement}}
                    Console.WriteLine("after");
                }
            }
            """, "P"));
    }
}
