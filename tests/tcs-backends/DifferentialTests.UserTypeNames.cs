namespace TinyCs.Backends.Tests;

// Even if the name of a user type is the same as a TinySystem facade name (Random) or a C# type keyword (@float), it refers to the user type
public class UserTypeNamesDifferentialTests
{
    // A user class Random in the global namespace hides TinySystem.Random (same as C# name lookup)
    [CFact]
    public void UserClassNamedRandom_ShadowsTinySystemRandom()
    {
        var output = Backends.AssertParity("""
            using System.Collections.Generic;
            public class Random
            {
                public int Seed;
                public int Next() => -1;
                public int Next(int max) => max + Seed;
            }
            public static class P
            {
                static Random Make(int seed) => new Random { Seed = seed };
                public static void Main()
                {
                    var r = new Random();
                    Random held = Make(3);
                    var list = new List<Random> { held };
                    System.Console.WriteLine(r.Next() + "," + held.Next(10) + "," + list[0].Seed + "," + (r is Random));
                    TinySystem.Random.Seed(7);
                    System.Console.WriteLine(TinySystem.Random.Shared.Next(1) + "," + new TinySystem.Random(3).Next(1));
                }
            }
            """, "P");
        Assert.Equal("-1,13,3,True\n0,0", output);
    }

    // A static field or property of a user type named MathF is the user's, not the constant of the built-in
    [CTheory]
    [InlineData("class")]
    [InlineData("struct")]
    public void StaticFieldOfUserTypeNamedMathF_IsTheUsers(string kind)
    {
        var output = Backends.AssertParity("public " + kind + """
             MathF
            {
                public static float PI = 7;
                public static float E { get; set; } = 8;
            }
            public static class P
            {
                public static void Main()
                {
                    System.Console.WriteLine(global::MathF.PI + " " + global::MathF.E);
                }
            }
            """, "P");
        Assert.Equal("7 8", output);
    }

    // Static methods of user classes named like built-in types are the user's, called with and without the type name
    [CFact]
    public void StaticMethodsOfUserClassesNamedLikeBuiltIns_AreTheUsers()
    {
        var output = Backends.AssertParity("""
            public class Random
            {
                public static int Next(int max) { return max + 1; }
                public static int Seed(int n) { return n * 2; }
                public static int Shared() { return 5; }
                public static int Twice(int n) { return Next(n) * 2 + Seed(n) + Shared(); }
            }
            public static class Char
            {
                public static bool IsDigit(int c) { return true; }
                public static bool Both(int c) { return IsDigit(c); }
            }
            public static class P
            {
                public static void Main()
                {
                    System.Console.WriteLine(Random.Next(3) + " " + Random.Seed(4) + " " + Random.Shared() + " " + Random.Twice(1) + " " + Char.IsDigit(0) + " " + Char.Both(0));
                }
            }
            """, "P");
        Assert.Equal("4 8 5 11 True True", output);
    }

    // A static method of a user struct named MathF is the user's (its body runs)
    [CFact]
    public void StaticMethodOfUserStructNamedMathF_IsTheUsers()
    {
        var output = Backends.AssertParity("""
            public struct MathF
            {
                public static float Abs(float x) { System.Console.WriteLine("called"); return 93; }
                public static float Sqrt(float x) => 7;
            }
            public static class P
            {
                public static void Main()
                {
                    System.Console.WriteLine(global::MathF.Abs(-7) + " " + global::MathF.Sqrt(81));
                }
            }
            """, "P");
        Assert.Equal("called\n93 7", output);
    }

    // A static field read through the type is the static field, also where a local has the name of the type
    [CFact]
    public void StaticFieldOfATypeALocalIsNamedAfter_IsTheStaticField()
    {
        var output = Backends.AssertParity("""
            public class Color
            {
                public static int Count = 5;
                public int Own = 1;
                public static System.Func<int, int> Twice = x => x * 2;
            }
            public struct Size { public static int Unit = 3; public int W; }
            public static class P
            {
                public static void Main()
                {
                    Color Color = new Color();
                    Size Size = new Size();
                    Color.Count = Color.Count + Color.Own;
                    Size.Unit += Size.W + 1;
                    System.Console.WriteLine(Color.Count + " " + Size.Unit + " " + Color.Twice(4));
                }
            }
            """, "P");
        Assert.Equal("6 4 8", output);
    }

    // A delegate from a static property with a body is called through its getter
    [CFact]
    public void DelegateOfAStaticPropertyWithABody_IsCalledThroughItsGetter()
    {
        var output = Backends.AssertParity("""
            public class Ops
            {
                static int factor = 3;
                public static System.Func<int, int> Scale { get { return x => x * factor; } }
            }
            public static class P
            {
                public static void Main()
                {
                    System.Console.WriteLine(Ops.Scale(4));
                }
            }
            """, "P");
        Assert.Equal("12", output);
    }

    // The same goes for TinySystem.Text.Utf8Bytes (hidden by the user class Utf8Bytes)
    [CFact]
    public void UserClassNamedUtf8Bytes_ShadowsTinySystemText()
    {
        var output = Backends.AssertParity("""
            public class Utf8Bytes { public int N = 3; }
            public static class P
            {
                public static void Main()
                {
                    var u = new Utf8Bytes();
                    Utf8Bytes v = u;
                    var t = new TinySystem.Text.Utf8Bytes("ab");
                    System.Console.WriteLine((u.N + v.N) + "," + t.Length);
                }
            }
            """, "P");
        Assert.Equal("6,2", output);
    }

    // The verbatim identifier class @float is not float. new, type tests, and switch arms
    [CFact]
    public void UserClassNamedFloat_IsTheClass()
    {
        var output = Backends.AssertParity("""
            public class @float { public int N = 4; }
            public static class P
            {
                static int Classify(object o) => o switch { @float => 1, _ => 0 };
                public static void Main()
                {
                    object s = new @float();
                    float g = 1.5f;
                    System.Console.WriteLine((s is @float) + "," + Classify(s) + "," + Classify("x") + "," + Classify(g) + "," + g);
                }
            }
            """, "P");
        Assert.Equal("True,1,0,0,1.5", output);
    }

    // Forms that use @float as the type of variables, arguments, return values, and List elements (#440. The C backend read the display name `@float` as float)
    [CFact]
    public void UserClassNamedFloat_AsDeclaredType()
    {
        var output = Backends.AssertParity("""
            using System.Collections.Generic;
            public class @float { public int N = 4; }
            public static class P
            {
                static @float Make(int n) => new @float { N = n };
                static int Read(@float f) => f.N;
                public static void Main()
                {
                    @float a = Make(7);
                    var list = new List<@float> { a, new @float() };
                    object o = a;
                    var n = o is @float b ? b.N : -1;
                    float g = 2.5f;
                    System.Console.WriteLine(Read(a) + "," + list[1].N + "," + n + "," + g);
                }
            }
            """, "P");
        Assert.Equal("7,4,7,2.5", output);
    }
}
