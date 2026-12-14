namespace TinyCs.Backends.Tests;

// Casts and type tests from object / interface / type parameters. The expected values are the stdout of running the same program on CoreCLR
public class CastsDifferentialTests
{
    private const string CastTypes = """
        using System;
        using System.Collections.Generic;
        public interface I { int M(); }
        public interface J { int N(); }
        public class A : I, J { public int M() { return 1; } public int N() { return 2; } }
        public class B : I { public int M() { return 3; } }
        public class C { public int V = 7; }
        public record R(int V) : I { public int M() { return V; } }
        public class Bx<T> { public T V; }
        public enum E { P, Q }
        public static class P
        {
            static object O(object x) { return x; }
            static C AsC<T>(T x) where T : class { return (C)(object)x; }
            static I AsI<T>(T x) { return (I)(object)x; }
            static J ToJ<T>(T x) where T : I { return (J)x; }
            static bool Is<T>(object o) { return o is Bx<T>; }
            static Bx<T> Get<T>(object o) { return (Bx<T>)o; }
            public static void Main()
            {

        """;

    private static string CastProgram(string body) => CastTypes + body + "\n    }\n}\n";

    [CFact]
    public void Casts_Matching()
    {
        var output = Backends.AssertParity(CastProgram("""
            Console.WriteLine(((I)O(new A())).M());
            I i = new A();
            Console.WriteLine(((J)i).N());
            Console.WriteLine(((A)i).N());
            Console.WriteLine(((C)O(new C())).V);
            I r = new R(4);
            Console.WriteLine(((R)r).V);
            Console.WriteLine((string)O("s"));
            Console.WriteLine((int)O(5));
            Console.WriteLine((float)O(2f));
            Console.WriteLine((float)O(1.5f));
            Console.WriteLine((bool)O(true));
            Console.WriteLine((C)O(null) == null);
            Console.WriteLine((I)O(null) == null);
            Console.WriteLine((string)O(null) == null);
            Console.WriteLine(AsC(new C()).V);
            Console.WriteLine(AsI(new B()).M());
            Console.WriteLine(ToJ(new A()).N());
            Console.WriteLine((int)E.Q + (int)1.5f);
            Console.WriteLine((E)1 == E.Q);
            object up = new A();
            Console.WriteLine(((I)up).M());
            var list = new List<I> { new A() };
            Console.WriteLine(((J)list[0]).N());
            """), "P");
        Assert.Equal(
            "1\n2\n2\n7\n4\ns\n5\n2\n1.5\nTrue\nTrue\nTrue\nTrue\n7\n3\n2\n2\nTrue\n1\n2",
            output.ReplaceLineEndings("\n"));
    }

    [CTheory]
    [InlineData("I x = (I)O(new C());")]
    [InlineData("I i = new B(); J x = (J)i;")]
    [InlineData("C c = new C(); I x = (I)c;")]
    [InlineData("C x = (C)O(new A());")]
    [InlineData("I i = new B(); A x = (A)i;")]
    [InlineData("R x = (R)O(new C());")]
    [InlineData("string x = (string)O(1);")]
    [InlineData("int x = (int)O(\"s\");")]
    [InlineData("int x = (int)O(2f);")]
    [InlineData("int x = (int)O(null);")]
    [InlineData("float x = (float)O(2);")]
    [InlineData("float x = (float)O(null);")]
    [InlineData("bool x = (bool)O(1);")]
    [InlineData("bool x = (bool)O(null);")]
    [InlineData("C x = AsC(new A());")]
    [InlineData("I x = AsI(new C());")]
    [InlineData("J x = ToJ(new B());")]
    public void Casts_MismatchFaults(string body)
    {
        Backends.AssertFaultParity(CastProgram(body + "\nConsole.WriteLine(\"after\");"), "P");
    }

    [CTheory]
    [InlineData("var x = (int[])O(null);", "UnverifiableCast(int[])")]
    [InlineData("var x = (object[])O(new string[1]);", "UnverifiableCast(object[])")]
    [InlineData("var x = (Action)O(null);", "UnverifiableCast(System.Action)")]
    [InlineData("var x = (E)O(1);", "UnverifiableCast(E)")]
    [InlineData("var x = (char)O(1);", "UnverifiableCast(char)")]
    [InlineData("var x = (byte)O(1);", "UnverifiableCast(byte)")]
    [InlineData("var x = (int?)O(1);", "UnverifiableCast(int?)")]
    [InlineData("var x = O(1) is int[];", "UnverifiableTypeTest(int[])")]
    [InlineData("var x = O(1) is E;", "UnverifiableTypeTest(E)")]
    [InlineData("var x = O(1) is char;", "UnverifiableTypeTest(char)")]
    [InlineData("object x = 'a';", "ValueBoxing(char)")]
    [InlineData("object x = E.Q;", "ValueBoxing(E)")]
    [InlineData("byte b = 1; object x = b;", "ValueBoxing(byte)")]
    [InlineData("O('a');", "ValueBoxing(char)")]
    [InlineData("var l = new List<object> { E.Q };", "ValueBoxing(E)")]
    public void Casts_Unverifiable_BothBackendsStopWithDiagnostic(string body, string syntaxName)
    {
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([CastProgram(body)], "P"),
                     () => Backends.EmitC([CastProgram(body)], "P"),
                 })
        {
            var ex = Assert.Throws<InvalidOperationException>(run);
            Assert.Contains($"error TCS1001: unsupported syntax: {syntaxName}", ex.Message);
        }
    }

    // A closed generic class and a Dictionary carry their type arguments at run time: a cast checks them, and a type test compares them,
    // also where a type parameter is closed by the generic method's instance
    [CFact]
    public void Casts_GenericClassesAndDictionaries()
    {
        var output = Backends.AssertParity(CastProgram("""
            object a = new Bx<int> { V = 3 };
            object b = new Bx<string> { V = "s" };
            object d = new Dictionary<string, int> { { "k", 4 } };
            Console.WriteLine(((Bx<int>)a).V + ((Bx<string>)b).V + ((Dictionary<string, int>)d)["k"]);
            Console.WriteLine((a is Bx<int>) + " " + (a is Bx<string>) + " " + (b is Bx<int>) + " " + (d is Dictionary<string, int>) + " " + (d is Dictionary<int, int>));
            Console.WriteLine(Is<int>(a) + " " + Is<string>(a) + " " + Is<string>(b) + " " + Get<int>(a).V + Get<string>(b).V);
            Console.WriteLine(a is Bx<int> { V: 3 } ? "pat" : "no");
            Console.WriteLine(d switch { Dictionary<int, int> => "ints", Dictionary<string, int> m => "strings" + m.Count, _ => "other" });
            I i = new A();
            Console.WriteLine((i is Bx<int>) + " " + ((Bx<int>)O(null) == null) + " " + ((Dictionary<int, int>)O(null) == null) + " " + (O(null) is Bx<int>));
            """), "P");
        Assert.Equal("3s4\nTrue False False True False\nTrue False True 3s\npat\nstrings1\nFalse True True False", output);
    }

    [CTheory]
    [InlineData("var x = (Bx<int>)O(new Bx<string>());")]
    [InlineData("var x = (Bx<string>)O(new C());")]
    [InlineData("I i = new A(); var x = (Bx<int>)i;")]
    [InlineData("var x = Get<string>(O(new Bx<int>()));")]
    [InlineData("var x = (Dictionary<int, int>)O(new Dictionary<int, string>());")]
    [InlineData("var x = (Dictionary<int, int>)O(new Bx<int>());")]
    public void Casts_GenericClassesAndDictionaries_MismatchFaults(string body)
    {
        Backends.AssertFaultParity(CastProgram(body + "\nConsole.WriteLine(\"after\");"), "P");
    }

    // A List, Queue, HashSet and Dictionary<K, bool> carry their type arguments in C, which casts and tests them as .NET does. The VM keeps a Queue<T>
    // as a List<T> and a HashSet<T> as a Dictionary<T, bool>, so it cannot tell these types apart and refuses the cast and the test (only the VM stops)
    private const string SharedCollections = """
        object l = new List<int> { 1, 2 };
        object q = new Queue<string>();
        object h = new HashSet<int> { 7 };
        object f = new Dictionary<int, bool> { { 1, true } };
        Console.WriteLine(((List<int>)l).Count + " " + ((Queue<string>)q).Count + " " + ((HashSet<int>)h).Count + " " + ((Dictionary<int, bool>)f)[1]);
        Console.WriteLine((l is List<int>) + " " + (l is List<string>) + " " + (q is List<string>) + " " + (q is Queue<string>) + " " + (h is HashSet<int>) + " " + (h is Dictionary<int, bool>) + " " + (f is HashSet<int>));
        Console.WriteLine(IsList<int>(l) + " " + IsList<float>(l) + " " + (l switch { List<string> => "strings", List<int> x => "ints" + x.Count, _ => "other" }));
        """;

    [CFact]
    public void Casts_CollectionsTheVmSharesARuntimeTypeFor_COnly()
    {
        var program = CastProgram(SharedCollections).Replace("static object O(object x) { return x; }",
            "static object O(object x) { return x; } static bool IsList<T>(object o) { return o is List<T>; }");
        Assert.Equal("2 0 1 True\nTrue False False True True False False\nTrue False ints2", Backends.AssertCParity(program, "P"));
        var vm = Assert.Throws<InvalidOperationException>(() => Backends.EmitVm([program], "P"));
        foreach (var name in new[] { "UnverifiableCast(System.Collections.Generic.List<int>)", "UnverifiableCast(System.Collections.Generic.Queue<string>)",
                     "UnverifiableCast(System.Collections.Generic.HashSet<int>)", "UnverifiableCast(System.Collections.Generic.Dictionary<int, bool>)",
                     "UnverifiableTypeTest(System.Collections.Generic.List<string>)", "UnverifiableTypeTest(System.Collections.Generic.HashSet<int>)",
                     "UnverifiableTypeTest(System.Collections.Generic.List<T>)" })
            Assert.Contains("error TCS1001: unsupported syntax: " + name, vm.Message);
    }

    [CTheory]
    [InlineData("var x = (List<int>)O(new List<string>());")]
    [InlineData("var x = (List<string>)O(new List<int>());")]
    [InlineData("var x = (List<I>)O(new List<A>());")]
    [InlineData("var x = (List<int>)O(new Queue<int>());")]
    [InlineData("var x = (Queue<int>)O(new List<int>());")]
    [InlineData("var x = (HashSet<int>)O(new Dictionary<int, bool>());")]
    [InlineData("var x = (Dictionary<int, bool>)O(new HashSet<int>());")]
    public void Casts_CollectionsTheVmSharesARuntimeTypeFor_MismatchFaultsInC(string body)
    {
        Backends.AssertCFaultParity(CastProgram(body + "\nConsole.WriteLine(\"after\");"), "P");
    }

    [CFact]
    public void Casts_TypeParameter_BothBackendsStopWithDiagnostic()
    {
        const string program = """
            public static class P
            {
                static T Get<T>(object o) { return (T)o; }
                static bool Is<T>(object o) { return o is T; }
                public static void Main() { }
            }
            """;
        foreach (var run in new Func<object>[]
                 {
                     () => Backends.EmitVm([program], "P"),
                     () => Backends.EmitC([program], "P"),
                 })
        {
            var ex = Assert.Throws<InvalidOperationException>(run);
            Assert.Contains("UnverifiableCast(T)", ex.Message);
            Assert.Contains("UnverifiableTypeTest(T)", ex.Message);
        }
    }

    // String conversion and matching against the same type do not turn the value into an object
    [CFact]
    public void Casts_StringifiedValuesStayAllowed()
    {
        var output = Backends.AssertParity(CastProgram("""
            char c = 'a';
            E e = E.Q;
            byte b = 2;
            Console.WriteLine("x" + c + e + b);
            Console.WriteLine($"{c}{e}{b}");
            Console.WriteLine(e);
            Console.WriteLine(c);
            Console.WriteLine(b);
            var bx = new Bx<int>();
            Console.WriteLine(bx is Bx<int>);
            var l = new List<int>();
            Console.WriteLine(l is List<int>);
            """), "P");
        Assert.Equal("xaQ2\naQ2\nQ\na\n2\nTrue\nTrue", output.ReplaceLineEndings("\n"));
    }
}
