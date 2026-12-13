namespace TinyCs.Backends.Tests;

// A method is its owner, its name and its parameter types, whatever else its type declares: members spelled like a name with types,
// one name from two interfaces, one generic interface implemented twice, members of a generic type whose parameter types meet when it is closed,
// members spelled like a closed generic. The expected values are the stdout of running the same program on CoreCLR
public class MethodIdentityDifferentialTests
{
    [CFact]
    public void MembersSpelledLikeOverloads_AreOtherMembers()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public class T
            {
                public int F__int = 7;
                public static int Id_of_int = 9;
                public static string F() { return "F()"; }
                public static string F(int a) { return "F(int)"; }
                public static string F__int_arr() { return "F__int_arr()"; }
                public static string F(int[] a) { return "F(int[])"; }
                public static string F(List<int> a, out int n) { n = a.Count; return "F(List<int>,out)"; }
                public static U Id<U>(U u) { return u; }
                public static U Id<U>(U u, int times) { return u; }
                public static string Id_of_string() { return "Id_of_string()"; }
            }
            public static class P
            {
                public static void Main()
                {
                    int n;
                    Console.WriteLine(T.F() + " " + T.F(1) + " " + T.F__int_arr() + " " + T.F(new int[2]) + " " + T.F(new List<int> { 1, 2 }, out n) + " " + n);
                    Console.WriteLine(new T().F__int + T.Id_of_int + T.Id(1) + T.Id(2, 3));
                    Console.WriteLine(T.Id("a") + T.Id("b", 1) + T.Id_of_string());
                    Func<int, string> one = T.F;
                    Func<string> none = T.F;
                    Console.WriteLine(one(1) + none());
                }
            }
            """, "P");
        Assert.Equal("F() F(int) F__int_arr() F(int[]) F(List<int>,out) 2\n19\nabId_of_string()\nF(int)F()", output);
    }

    [CFact]
    public void OneNameFromTwoInterfaces_AreTwoMethods()
    {
        var output = Backends.AssertParity("""
            using System;
            public interface IA { string F(int a); }
            public interface IB { string F(string s); }
            public interface IHandle<T> { string Handle(T x); }
            public class T : IA, IB, IHandle<int>, IHandle<string>
            {
                public string F(int a) { return "int " + a; }
                public string F(string s) { return "string " + s; }
                public string Handle(int x) { return "handle int " + x; }
                public string Handle(string x) { return "handle string " + x; }
            }
            public static class P
            {
                public static void Main()
                {
                    var t = new T();
                    IA a = t;
                    IB b = t;
                    IHandle<int> hi = t;
                    IHandle<string> hs = t;
                    Console.WriteLine(a.F(1) + ", " + b.F("x") + ", " + hi.Handle(2) + ", " + hs.Handle("y") + ", " + t.F(3) + ", " + t.Handle("z"));
                }
            }
            """, "P");
        Assert.Equal("int 1, string x, handle int 2, handle string y, int 3, handle string z", output);
    }

    [CFact]
    public void MembersOfAClosedType_WithTheSameClosedParameterTypes_AreTwoMethods()
    {
        var output = Backends.AssertParity("""
            using System;
            public interface IPut<T> { string Put(T x); string Put(int n, int m); }
            public class Box<T> : IPut<T>
            {
                public string Put(T x) { return "T " + x; }
                public string Put(int n, int m) { return "int " + (n + m); }
                public string Twice(T x) { return Put(x) + Put(x); }
            }
            public static class P
            {
                public static void Main()
                {
                    var b = new Box<string>();
                    IPut<string> p = b;
                    var i = new Box<int>();
                    IPut<int> q = i;
                    Console.WriteLine(b.Put("a") + ", " + p.Put("b") + ", " + p.Put(1, 2) + ", " + i.Twice(4) + ", " + q.Put(5, 6));
                }
            }
            """, "P");
        Assert.Equal("T a, T b, int 3, T 4T 4, int 11", output);
    }
}
