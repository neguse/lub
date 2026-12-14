namespace TinyCs.Backends.Tests;

// sbyte, short and ushort are three types: an overload on each is a method of its own, a generic method has an instance for each,
// and sbyte converts to short implicitly. The expected values are the stdout of running the same program on CoreCLR
public class SmallIntegerTypesDifferentialTests
{
    [CFact]
    public void SByteShortAndUShort_AreThreeTypes()
    {
        var output = Backends.AssertParity("""
            using System;
            public static class P
            {
                static string F(short x) { return "short " + x; }
                static string F(sbyte x) { return "sbyte " + x; }
                static string F(ushort x) { return "ushort " + x; }
                static string Show<T>(T x) { return "<" + x + ">"; }
                public static void Main()
                {
                    short s = -1;
                    sbyte b = -2;
                    ushort u = 3;
                    Console.WriteLine(F(s) + " " + F(b) + " " + F(u));
                    Console.WriteLine(Show(s) + Show(b) + Show(u));
                    short widened = b;
                    Console.WriteLine(widened + F((short)b));
                }
            }
            """, "P");
        Assert.Equal("short -1 sbyte -2 ushort 3\n<-1><-2><3>\n-2short -2", output);
    }
}
