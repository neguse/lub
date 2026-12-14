namespace TinyCs.Backends.Tests;

// An abstract class cannot be created and, without class inheritance, has no subclass: what a program can use of it is its static members,
// its nested types and its type (a variable of it holds null). The expected values are the stdout of running the same program on CoreCLR
public class AbstractClassDifferentialTests
{
    [CFact]
    public void AbstractClass_StaticMembersNestedTypesAndTheType()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public abstract class Registry
            {
                public static List<string> Names = new List<string>();
                public const int Max = 4;
                public static int Add(string n) { Names.Add(n); return Names.Count; }
                public static string Last => Names[Names.Count - 1];
                public int Unused() => 1;
                public abstract class Inner { public static int V = 5; }
            }
            public abstract record Shape(int Sides) { public static int Made; }
            public abstract class Holder<T> { public static T Id(T x) => x; }
            public interface INamed { string Name(); }
            public abstract class Named : INamed { public string Name() => "n"; }
            public static class P
            {
                public static void Main()
                {
                    Console.WriteLine(Registry.Add("a") + Registry.Add("b"));
                    Console.WriteLine(Registry.Last + Registry.Max);
                    Registry r = null;
                    Console.WriteLine(r == null);
                    Console.WriteLine(Registry.Inner.V);
                    Shape.Made++;
                    Console.WriteLine(Shape.Made);
                    Console.WriteLine(Holder<int>.Id(7) + Holder<string>.Id("s"));
                    object o = "x";
                    Console.WriteLine(o is Registry);
                    Console.WriteLine(o is Named);
                    INamed n = null;
                    Console.WriteLine(n is Named);
                    var list = new List<Registry> { null, null };
                    var array = new Shape[3];
                    Console.WriteLine(list.Count + array.Length);
                    Console.WriteLine(array[0] == null);
                }
            }
            """, "P");
        Assert.Equal("3\nb4\nTrue\n5\n1\n7s\nFalse\nFalse\nFalse\n5\nTrue", output);
    }
}
