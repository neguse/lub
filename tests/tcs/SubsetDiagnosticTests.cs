namespace TinyCs.Tests;

// Subset diagnostics derived from spec conformance (tuple / args / attribute /
// interface member / delegate / decimal / Console allowlist)
public class SubsetDiagnosticTests
{
    private static void AssertUnsupportedError(CheckResult result, string kind)
    {
        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            e => e.Contains("unsupported") && e.Contains(kind));
    }

    [Fact]
    public void DeconstructionAssignmentTarget_IsNotFlaggedAsTuple()
    {
        var result = Checker.Check(["""
            public record Point(int X, int Y);
            public class T
            {
                public static int Test()
                {
                    var p = new Point(1, 2);
                    var (a, b) = p;
                    int x;
                    int y;
                    (x, y) = p;
                    return a + b + x + y;
                }
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("Tuple"));
    }

    // Multidimensional arrays are mapped to neither C nor the VM
    [Fact]
    public void MultiDimensionalArray_IsUnsupported()
    {
        var result = Checker.Check(["""
            int[,] b = new int[5, 2];
            b[1, 1] = 3;
            System.Console.WriteLine(b[1, 1]);
            """]);

        AssertUnsupportedError(result, "MultiDimensionalArray");
    }

    // Of the numeric static methods, only Parse / TryParse are mapped
    [Theory]
    [InlineData("float.IsNaN(x)", "float.IsNaN")]
    [InlineData("float.IsInfinity(x)", "float.IsInfinity")]
    [InlineData("int.Max(1, 2) > 0", "int.Max")]
    [InlineData("float.Abs(x) > 0f", "float.Abs")]
    public void NumericStaticMethod_IsUnsupportedApi(string expr, string api)
    {
        var result = Checker.Check([$$"""
            public static class P
            {
                public static bool F(float x) => {{expr}};
            }
            """]);

        Assert.Contains(result.Errors, e => e.Contains("TCS1002") && e.Contains(api));
    }

    [Fact]
    public void NumericParseAndTryParse_AreSupported()
    {
        var result = TestHelper.CompileAndRunVm("""
            public static class P
            {
                public static string F()
                {
                    float.TryParse("2.5", out var f);
                    int.TryParse("x", out var bad);
                    return int.Parse("41") + 1 + ":" + float.Parse("0.5") + ":" + f + ":" + bad;
                }
            }
            """, "P.F()");

        Assert.Equal("42:0.5:2.5:0", result);
    }

    [Fact]
    public void JaggedArray_IsNotMultiDimensional()
    {
        var result = Checker.Check(["""
            int[][] b = new int[2][];
            b[0] = new int[3];
            System.Console.WriteLine(b[0].Length);
            """]);

        Assert.DoesNotContain(result.Errors.Concat(result.Warnings),
            e => e.Contains("MultiDimensionalArray"));
    }

    [Fact]
    public void TopLevelArgsReference_ReportsWarning()
    {
        var result = Checker.Check(["""
            System.Console.WriteLine(args.Length);
            """]);

        AssertUnsupportedError(result, "TopLevelArgs");
    }

    [Fact]
    public void LambdaParameterNamedArgs_IsNotFlagged()
    {
        var result = Checker.Check(["""
            System.Func<string[], int> f = args => args.Length;
            System.Console.WriteLine(f(new[] { "a" }));
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("TopLevelArgs"));
    }

    [Fact]
    public void ConditionalAttribute_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                [System.Diagnostics.Conditional("DEBUG")]
                public static void Log() { }

                public static void Test() => Log();
            }
            """]);

        AssertUnsupportedError(result, "ConditionalAttribute");
    }

    [Fact]
    public void OtherAttributes_AreNotFlagged()
    {
        var result = Checker.Check(["""
            public class T
            {
                [System.Obsolete("old")]
                public static int Test() => 1;
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("ConditionalAttribute"));
    }

    [Fact]
    public void InterfaceDefaultMemberAndExplicitImplementation_ReportWarnings()
    {
        var result = Checker.Check(["""
            public interface IA
            {
                int P { get { return 10; } }
                void M() { }
            }

            public class C : IA
            {
                void IA.M() { }
            }
            """]);

        AssertUnsupportedError(result, "InterfaceDefaultMember");
        AssertUnsupportedError(result, "ExplicitInterfaceImplementation");
    }

    [Fact]
    public void PlainInterfaceContract_IsNotFlagged()
    {
        var result = Checker.Check(["""
            public interface IShape
            {
                int Area();
                int Size { get; set; }
            }

            public class Box : IShape
            {
                public int Size { get; set; }
                public int Area() => Size * Size;
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w =>
            w.Contains("InterfaceDefaultMember") ||
            w.Contains("ExplicitInterfaceImplementation"));
    }

    [Fact]
    public void ConsoleMembersOutsideWriteLineAndWrite_ReportErrors()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void Test()
                {
                    var reader = System.Console.In;
                    System.Console.ReadLine();
                    System.Console.Write("{0}", 1);
                    System.Console.Write("x");
                }
            }
            """]);

        Assert.Contains(result.Errors,
            e => e.Contains("TCS1002") && e.Contains("Console.In"));
        Assert.Contains(result.Errors,
            e => e.Contains("TCS1002") && e.Contains("Console.ReadLine"));
        Assert.Single(result.Errors,
            e => e.Contains("TCS1002") && e.Contains("Console.Write"));
    }

    [Fact]
    public void ParamsParameter_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int F(params int[] xs) => xs.Length;

                public static int Test() => F(1, 2, 3);
            }
            """]);

        AssertUnsupportedError(result, "ParamsParameter");
    }

    [Fact]
    public void PlainArrayParameter_IsNotFlagged()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int F(int[] xs) => xs.Length;

                public static int Test() => F(new[] { 1, 2, 3 });
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("ParamsParameter"));
    }

    // Named arguments fall back to positional passing and run with a different meaning, so they are an error.
    // Other unsupported constructs in the same build are listed as errors too (#19)
    [Fact]
    public void NamedArgument_IsBuildBlockingError()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void F(int x, int y = -1) { }

                public static int Test()
                {
                    static int G() => 1;
                    F(y: 2, x: 1);
                    return G();
                }
            }
            """]);

        Assert.False(result.Success);
        // One per named argument (y: / x:)
        var named = result.Errors.Where(e => e.Contains(
            "error TCS1001: unsupported syntax: NamedArgument")).ToList();
        Assert.Equal(2, named.Count);
        Assert.StartsWith("(8,11)", named[0]);
        Assert.StartsWith("(8,17)", named[1]);
        Assert.Contains(result.Errors,
            e => e.Contains("error TCS1001") && e.Contains("LocalFunctionStatement"));
    }

    [Fact]
    public void StaticConstructor_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                static T() { }

                public static int Test() => 1;
            }
            """]);

        AssertUnsupportedError(result, "StaticConstructor");
    }

    // Only the sign of CompareOrdinal's value is the .NET contract (the value changes with the position in
    // the two-chars-at-a-time comparison). Using the value other than by comparing it with 0 disagrees with the -1 / 0 / 1 of C and the tcs VM
    [Fact]
    public void CompareOrdinalValue_OutsideZeroComparison_IsUnsupported()
    {
        var result = Checker.Check(["""
            public static class T
            {
                public static int Diff(string a, string b) => string.CompareOrdinal(a, b);
                public static bool Less(string a, string b) => string.CompareOrdinal(a, b) < 0;
                public static bool One(string a, string b) => string.CompareOrdinal(a, b) == 1;
            }
            """]);

        var errors = result.Errors.Where(e => e.Contains("CompareOrdinalValue")).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Contains("(3,"));
        Assert.Contains(errors, e => e.Contains("(5,"));
    }

    [Fact]
    public void CompareOrdinalWithRange_IsUnsupportedApi()
    {
        var result = Checker.Check(["""
            public static class T
            {
                public static bool Less(string a, string b) =>
                    string.CompareOrdinal(a, 0, b, 0, 1) < 0;
            }
            """]);

        Assert.Contains(result.Errors, e => e.Contains("TCS1002")
            && e.Contains("string.CompareOrdinal"));
    }

    // checked supports i32 + - * and unary - (plus division and float → int conversion, whose meaning
    // does not change under checked). Other checked operations do not detect overflow
    [Fact]
    public void CheckedOperationOtherThanIntArithmetic_IsUnsupported()
    {
        var result = Checker.Check(["""
            public static class T
            {
                public static int Inc(int a) => checked(a++);
                public static uint Narrow(int a) => checked((uint)a);
                public static int Ok(int a, float f) => checked(a * 2 - (int)f / 3);
            }
            """]);

        var errors = result.Errors.Where(e => e.Contains("CheckedOperation")).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Contains("(3,"));
        Assert.Contains(errors, e => e.Contains("(4,"));
        Assert.DoesNotContain(result.Errors, e => e.Contains("(5,"));
    }

    [Fact]
    public void CheckedStatement_IsUnsupported()
    {
        var result = Checker.Check(["""
            public static class T
            {
                public static int F(int a) { checked { return a + 1; } }
            }
            """]);

        AssertUnsupportedError(result, "CheckedStatement");
    }

    // C# static fields are separate per closed type, and so are those of tcs: a static of `Counter<int>` is `Counter<int>.Made`
    [Fact]
    public void StaticFieldOfGenericType_IsAccepted()
    {
        var result = Checker.Check(["""
            public class Counter<T>
            {
                public static int Made;
                public static int Total { get; set; }
                public const int Limit = 3;
                public static int Twice(int x) => x * 2;
                public static int Custom { get { return 1; } }
            }
            """]);

        Assert.Empty(result.Errors);
    }

    [Fact]
    public void StaticMethodOverloads_AreSupported()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void F() { }
                public static void F(object a, object b) { }

                public static void Test() => F();
            }
            """]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void OverloadMixingStaticAndInstance_IsSupported()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void F() { }
                public void F(int a) { }
            }
            """]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // A method is its name and its parameter types: two methods of one name from two interfaces, and a member spelled like a name with types,
    // are different members (what they do is compared with .NET in tests/tcs-backends, MethodIdentityDifferentialTests)
    [Fact]
    public void ImplementingSameNameFromTwoInterfaces_IsAccepted()
    {
        var result = Checker.Check(["""
            public interface IA { void F(int a); }
            public interface IB { void F(string s); }
            public interface IH<T> { void H(T x); }
            public class T : IA, IB, IH<int>, IH<string>
            {
                public void F(int a) { }
                public void F(string s) { }
                public void H(int x) { }
                public void H(string x) { }
            }
            """]);

        Assert.Empty(result.Errors);
    }

    [Fact]
    public void MemberSpelledLikeAnOverload_IsAccepted()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void F() { }
                public static void F(int a) { }
                public static void F__int() { }
            }
            """]);

        Assert.Empty(result.Errors);
    }

    // The methods of a `--ref` interface are called by their C# names, so two methods that implement its overloads would be one name
    [Fact]
    public void ImplementingOverloadsOfARefInterface_IsMethodOverload()
    {
        var result = Checker.Check(["""
            public class T : Host.IRun
            {
                public void F(int a) { }
                public void F(string s) { }
            }
            """], referenceSources: ["namespace Host { public interface IRun { void F(int a); void F(string s); } }"]);

        AssertUnsupportedError(result, "MethodOverload");
    }

    // A Dictionary or a HashSet whose key no backend has is refused where its type is written (not only where one is made),
    // and where a generic is closed with such a key
    [Theory]
    [InlineData("static int F(Dictionary<Func<int>, int> d) { return d.Count; }", "UnsupportedDictionaryKey(System.Func<int>)")]
    [InlineData("static int F(Dictionary<object, int> d) { return d.Count; }", "UnsupportedDictionaryKey(object)")]
    [InlineData("static int F(Dictionary<int?, int> d) { return d.Count; }", "UnsupportedDictionaryKey(int?)")]
    [InlineData("static int F(HashSet<V> h) { int n = 0; foreach (var x in h) n += x.X; return n; }", "UnsupportedHashSetElement(V)")]
    [InlineData("static int F(List<HashSet<float>> l) { return l.Count; }", "UnsupportedHashSetElement(float)")]
    [InlineData("static int G<T>(List<T> l) { var seen = new HashSet<T>(); foreach (var x in l) seen.Add(x); return seen.Count; } static int F() { return G(new List<V>()); }", "UnsupportedHashSetElement(V)")]
    [InlineData("static int G<T>(List<T> l) { var d = new Dictionary<T, int>(); return d.Count; } static int F() { return G(new List<int?>()); }", "UnsupportedDictionaryKey(int?)")]
    public void KeyNoBackendHas_IsRefusedWhereItsTypeIsWritten(string members, string kind)
    {
        var result = Checker.Check(["using System; using System.Collections.Generic; public struct V { public int X; } public static class P { " + members + " }"]);

        AssertUnsupportedError(result, kind);
    }

    [Theory]
    [InlineData("static int F(Dictionary<string, int> d, HashSet<int> h, Dictionary<P.K, bool> e, HashSet<C?> c, Dictionary<I, int> i, HashSet<bool> b, Dictionary<uint, int> u) { return d.Count + h.Count; }")]
    [InlineData("static int G<T>(List<T> l) { var seen = new HashSet<T>(); foreach (var x in l) seen.Add(x); return seen.Count; } static int F() { return G(new List<int>()) + G(new List<string>()); }")]
    public void KeyTheBackendsHave_IsAccepted(string members)
    {
        var result = Checker.Check(["using System; using System.Collections.Generic; public interface I { } public class C : I { } public static class P { public enum K { A } " + members + " }"]);

        Assert.Empty(result.Errors);
    }

    // string.Join of the elements of a type parameter: an instance whose elements have no text is refused where the generic is written
    [Fact]
    public void JoinOfElementsWithoutText_IsRefusedForThatInstance()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;
            public static class P
            {
                static string J<T>(List<T> xs) { return string.Join(",", xs); }
                public static string Ints() { return J(new List<int> { 1 }); }
                public static string Nullables() { return J(new List<int?> { 1 }); }
            }
            """]);

        AssertUnsupportedError(result, "UnsupportedToString(int?)");
        Assert.Single(result.Errors);
    }

    // A property pattern reads the number of elements of a collection; another member of a built-in type is not one a pattern reads
    [Fact]
    public void PropertyPatternOnACollection_ReadsItsCount()
    {
        var accepted = Checker.Check(["using System.Collections.Generic; public static class P { static bool F(List<int> l, int[] a, Dictionary<string, int> d) { return l is { Count: 0 } && a is { Length: > 1 } && d is { Count: 2 }; } }"]);
        Assert.Empty(accepted.Errors);
        var refused = Checker.Check(["using System.Collections.Generic; public static class P { static bool F(Dictionary<string, int> d) { return d is { Keys: null }; } }"]);
        Assert.False(refused.Success);
    }

    // Host (`--ref`) members do not get types in their names (snake_case), so overloads get the same key.
    // The host declaration tree is not diagnosed, so it is stopped at the caller
    [Fact]
    public void CallingHostOverload_IsMethodOverload()
    {
        var result = Checker.Check(["""
            public static class T
            {
                public static void Test() { Host.Log.Info("a"); }
            }
            """], referenceSources: ["""
            namespace Host
            {
                public static class Log
                {
                    public static void Info(string s) { }
                    public static void Info(string s, int n) { }
                }
            }
            """]);

        AssertUnsupportedError(result, "MethodOverload");
    }

    // Calls in extension method form and same-name methods of the base type also get the same key. Private overloads cannot be called
    [Theory]
    [InlineData("o.Poke(1);", true)]
    [InlineData("new Host.Derived().Dup(\"s\");", true)]
    [InlineData("Host.Log.Hidden(\"s\");", false)]
    public void CallingHostOverload_ReducedExtensionBaseAndPrivate(string statement, bool flagged)
    {
        var result = Checker.Check([$$"""
            using Host;
            public static class T
            {
                public static void Test(Host.Obj o) { {{statement}} }
            }
            """], referenceSources: ["""
            namespace Host
            {
                public class Obj { }
                public static class Ext
                {
                    public static void Poke(this Obj o) { }
                    public static void Poke(this Obj o, int n) { }
                }
                public class Base { public void Dup(int n) { } }
                public class Derived : Base { public void Dup(string s) { } }
                public static class Log
                {
                    public static void Hidden(string s) { }
                    private static void Hidden(string s, int n) { }
                }
            }
            """]);

        if (flagged)
            AssertUnsupportedError(result, "MethodOverload");
        else
            Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // A BCL type not in the list is stopped both where it is written and at its member sites
    [Theory]
    [InlineData("System.Text.StringBuilder? F() => null;", "System.Text.StringBuilder")]
    [InlineData("void F(System.Collections.Generic.LinkedList<int> l) { }", "System.Collections.Generic.LinkedList<T>")]
    [InlineData("int F() => System.Convert.ToInt32(\"1\") + X;", "System.Convert.ToInt32")]
    [InlineData("object? F(object o) => o as System.Exception;", "System.Exception")]
    [InlineData("int F(System.Collections.Generic.IReadOnlyList<int> l) => l.Count;", "System.Collections.Generic.IReadOnlyCollection<T>.Count")]
    public void UnlistedBclType_IsUnsupportedApi(string member, string api)
    {
        var result = Checker.Check([$$"""
            public class T
            {
                static int X;
                {{member}}
            }
            """]);

        Assert.Contains(result.Errors, e => e.Contains($"TCS1002: unsupported API: {api}"));
    }

    // Types and attributes without a runtime representation are not stopped
    [Fact]
    public void ListedTypesAndAttributes_AreNotUnsupportedApi()
    {
        var result = Checker.Check(["""
            using System;
            using System.Collections.Generic;
            [AttributeUsage(AttributeTargets.Class)]
            public class MarkAttribute : Attribute { }
            [Flags]
            public enum E { A = 1, B = 2 }
            [Mark]
            public class T
            {
                public int Sum(IEnumerable<int> xs)
                {
                    var s = 0;
                    foreach (var x in xs) s += x;
                    return s;
                }
                public Func<int, int> F(Action<int> a, Dictionary<int, int>.KeyCollection k)
                {
                    foreach (KeyValuePair<int, int> p in new Dictionary<int, int>()) a(p.Key);
                    return x => k.Count + int.Parse("1") + int.MaxValue;
                }
                public string G(E e, int? n) => e.ToString() + n.HasValue;
            }
            """]);

        Assert.DoesNotContain(result.Errors, e => e.Contains("TCS1002"));
    }

    // Attributes are metadata with no meaning at run time
    [Fact]
    public void AssemblyAttributes_AreNotUnsupportedApi()
    {
        var result = Checker.Check(["""
            [assembly: System.Reflection.AssemblyVersion("1.0")]
            public static class T { public static int F() => 1; }
            """]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void DistinctMethodNames_AreNotFlaggedAsOverloads()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void F() { }
                public static void G() { }

                public static void Test() { F(); G(); }
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("MethodOverload"));
    }

    [Fact]
    public void InterfaceConstField_ReportsWarning()
    {
        var result = Checker.Check(["""
            public interface IX
            {
                const int A = 1;
            }

            public class T
            {
                public static int Test() => IX.A;
            }
            """]);

        AssertUnsupportedError(result, "InterfaceField");
    }

    [Fact]
    public void SystemRandom_ReportsError()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static float Test()
                {
                    var r = new System.Random();
                    return (float)r.NextDouble();
                }
            }
            """]);

        Assert.Contains(result.Errors,
            e => e.Contains("TCS1002") && e.Contains("Random"));
    }

    [Fact]
    public void ConsoleWriteLine_IsNotFlagged()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void Test()
                {
                    System.Console.WriteLine("x");
                    System.Console.WriteLine(42);
                }
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("TCS1002"));
    }

    [Fact]
    public void DelegateAndEventDeclarations_ReportWarnings()
    {
        var result = Checker.Check(["""
            public delegate void Handler(int x);

            public class T
            {
                public event Handler? Changed;

                public static int Test() => 1;
            }
            """]);

        AssertUnsupportedError(result, "DelegateDeclaration");
        AssertUnsupportedError(result, "EventDeclaration");
    }

    [Fact]
    public void ActionAndFuncFields_AreNotFlaggedAsDelegates()
    {
        var result = Checker.Check(["""
            public class T
            {
                public System.Action? OnDone;

                public static int Test() => 1;
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("DelegateDeclaration") ||
                 w.Contains("EventDeclaration"));
    }

    [Fact]
    public void DecimalTypeAndLiteral_ReportWarnings()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static decimal Test()
                {
                    var d = 2.900m;
                    return d;
                }
            }
            """]);

        AssertUnsupportedError(result, "DecimalType");
        AssertUnsupportedError(result, "DecimalLiteral");
    }

    [Fact]
    public void DoubleAndLongTypesAndDoubleLiteral_ReportWarnings()
    {
        var result = Checker.Check(["""
            public class T
            {
                public double Field;
                public long Signed;
                public ulong Unsigned;

                public static double Test(long value, ulong other)
                {
                    double result = 2.5;
                    return result + value + other;
                }
            }
            """]);

        AssertUnsupportedError(result, "DoubleType");
        AssertUnsupportedError(result, "DoubleLiteral");
        AssertUnsupportedError(result, "LongType");
    }

    // Math of System returns double. The value is used as a float, but nothing holds a double: not a variable, an element or a type argument
    [Theory]
    [InlineData("var a = Math.Sqrt(y);")]
    [InlineData("var p = Math.PI;")]
    [InlineData("var a = y > 0 ? Math.Sqrt(y) : 0;")]
    [InlineData("var t = (Math.Sqrt(y), 1);")]
    [InlineData("var a = new[] { Math.Sqrt(y) };")]
    [InlineData("var (a, b) = (Math.Sqrt(y), 2);")]
    [InlineData("Console.WriteLine((float)Id(Math.Sqrt(y)));")]
    public void DoubleHeldByInference_ReportsDoubleType(string statement)
    {
        var result = Checker.Check([DoubleProgram(statement)]);

        AssertUnsupportedError(result, "DoubleType");
    }

    [Theory]
    [InlineData("float a = (float)Math.Sqrt(y);")]
    [InlineData("Console.WriteLine(Math.Sqrt(y) > 0.5f);")]
    [InlineData("Console.WriteLine(\"v=\" + Math.Sqrt(y));")]
    [InlineData("Console.WriteLine((int)(Math.Sqrt(y) * 3));")]
    [InlineData("Func<float, float> f = x => (float)Math.Sqrt(x);")]
    public void DoubleUsedAsAValue_Passes(string statement)
    {
        var result = Checker.Check([DoubleProgram(statement)]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    private static string DoubleProgram(string statement) => $$"""
        using System;
        public static class P
        {
            static T Id<T>(T t) => t;
            public static void Main()
            {
                float y = 4f;
                {{statement}}
            }
        }
        """;

    [Fact]
    public void FloatLiteral_DoesNotReportDoubleLiteral()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static float Test()
                {
                    float value = 1.5f;
                    return value;
                }
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("DoubleType") || w.Contains("DoubleLiteral"));
    }

    [Fact]
    public void FloatAndDoubleLiterals_AreNotFlaggedAsDecimal()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static double Test()
                {
                    float f = 1.5f;
                    double d = 2.5;
                    return f + d;
                }
            }
            """]);

        Assert.DoesNotContain(result.Errors, e => e.Contains("Decimal"));
        Assert.DoesNotContain(result.Warnings, w => w.Contains("Decimal"));
    }

    [Fact]
    public void InterfaceTypeTest_OfClass_NoDiagnostic()
    {
        var result = Checker.Check(["""
            public interface IShape { }
            public class Circle : IShape { }
            public class T
            {
                public static string Test(object x)
                {
                    if (x is IShape) return "shape";
                    if (x as IShape != null) return "as";
                    return x switch
                    {
                        IShape s => "pattern",
                        _ => "other",
                    };
                }
            }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void InterfaceTypeTest_OfRefInterface_IsRejected()
    {
        var result = Checker.Check(
            ["""
            public class T
            {
                public static bool Test(object o) => o is IHost;
                public static object As(object o) => o as IHost;
            }
            """],
            referenceSources: ["public interface IHost { }"]);
        Assert.Equal(2, result.Errors.Count(e => e.Contains("InterfaceTypeTest")));
    }

    // Type tests and casts to a non-generic --ref class / interface use a different name (the tcs VM does not stop them; object-model §10.6)
    [Fact]
    public void RefTypeTestsAndCasts_HaveRefNames()
    {
        var result = Checker.Check(
            ["""
            public class T
            {
                public static bool Test(object o) => o is Host;
                public static Host Cast(object o) => (Host)o;
                public static bool TestI(object o) => o is IHost;
                public static IHost CastI(object o) => (IHost)o;
            }
            """],
            referenceSources: ["public class Host { } public interface IHost { }"]);
        Assert.Contains(result.Errors, e => e.Contains("RefTypeTest(Host)"));
        Assert.Contains(result.Errors, e => e.Contains("RefCast(Host)"));
        Assert.Contains(result.Errors, e => e.Contains("RefInterfaceTypeTest(IHost)"));
        Assert.Contains(result.Errors, e => e.Contains("RefCast(IHost)"));
    }

    [Fact]
    public void ClassTypeTest_NoWarning()
    {
        var result = Checker.Check(["""
            public class Animal { }
            public class T
            {
                public static bool Test(object x) { return x is Animal; }
            }
            """]);
        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("InterfaceTypeTest"));
    }

    // A lone surrogate has no mapping to a UTF-8 octet sequence (il-spec §11)
    [Fact]
    public void LoneSurrogateLiteral_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static string Test() { return "bad\uD800end"; }
            }
            """]);
        AssertUnsupportedError(result, "LoneSurrogateLiteral");
    }

    [Fact]
    public void PairedSurrogateLiteral_NoWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static string Test() { return "ok\U0001F600end"; }
            }
            """]);
        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("LoneSurrogateLiteral"));
    }

    // Instance method group / non-literal alignment are silent wrong-code
    [Fact]
    public void InstanceMethodGroupAndAlignment_ReportErrors()
    {
        var result = Checker.Check(["""
            using System;
            public class T
            {
                public int V;
                public int Get() { return V; }
                public object Grab()
                {
                    Func<int> f = Get;
                    return f;
                }
                public static string Fmt(int x) { return $"{x,5}|{x:D2}"; }
                public static string Bad(int x) { return $"{x,2 + 3}"; }
            }
            """]);
        AssertUnsupportedError(result, "InstanceMethodGroup");
        AssertUnsupportedError(result, "NonConstantAlignment");
        Assert.Single(result.Errors, e => e.Contains("NonConstantAlignment"));
    }

    // `.M` in `x?.M()` is in invocation position (MemberBinding) — it is not treated as a method group
    [Fact]
    public void ConditionalInvocation_IsNotMethodGroup()
    {
        var result = Checker.Check(["""
            public struct V { public int X; public int Sum() { return X; } }
            public class T
            {
                public int Get() { return 1; }
                public static int Run(T t, V? v)
                {
                    int? a = t?.Get();
                    int? b = v?.Sum();
                    return (a ?? 0) + (b ?? 0);
                }
            }
            """]);
        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("InstanceMethodGroup"));
    }

    [Fact]
    public void StaticMethodGroup_NoWarning_AndWorks()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System;
            using System.Collections.Generic;
            using TinySystem.Linq;
            public class T
            {
                public static int Twice(int v) { return v * 2; }
                public static string Test()
                {
                    var xs = new List<int> { 1, 2 };
                    var ys = xs.Select(Twice);
                    return $"{ys[0]}:{ys[1]}";
                }
            }
            """, "T.Test()");
        Assert.Equal("2:4", result);
    }

    // For caller info attributes, the C# compiler fills in the argument at the caller,
    // but tcs does not reproduce this and the default value is passed, so it is an error (#17)
    [Theory]
    [InlineData("CallerArgumentExpression(\"value\")", "CallerArgumentExpression")]
    [InlineData("CallerMemberName", "CallerMemberName")]
    [InlineData("CallerLineNumber", "CallerLineNumber")]
    [InlineData("CallerFilePath", "CallerFilePath")]
    [InlineData("CallerMemberNameAttribute", "CallerMemberName")]
    [InlineData("System.Runtime.CompilerServices.CallerFilePath", "CallerFilePath")]
    [InlineData("global::System.Runtime.CompilerServices.CallerLineNumberAttribute",
        "CallerLineNumber")]
    public void CallerInfoAttribute_ReportsError(string attribute, string kind)
    {
        var type = kind == "CallerLineNumber" ? "int" : "string";
        var dflt = kind == "CallerLineNumber" ? "0" : "\"\"";
        var result = Checker.Check([$$"""
            using System.Runtime.CompilerServices;

            public static class CallerInfoRepro
            {
                public static {{type}} Where(int value,
                    [{{attribute}}] {{type}} text = {{dflt}})
                {
                    return text;
                }

                public static {{type}} Test() => Where(1 + 2);
            }
            """]);

        AssertUnsupportedError(result, $"CallerInfoAttribute({kind})");
    }

    [Fact]
    public void OtherAttributes_AreNotFlaggedAsCallerInfo()
    {
        var result = Checker.Check(["""
            public static class Plain
            {
                [System.Obsolete("old")]
                public static int Where(int value) => value;

                [Game.CallerMemberName]
                public static int Test() => Where(1);
            }
            """], referenceSources: ["""
            namespace Game
            {
                public class CallerMemberNameAttribute : System.Attribute { }
            }
            """]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("CallerInfoAttribute"));
    }

    // Do not build the type reference of a type pattern from the syntax text
    [Fact]
    public void TypeTestWithoutRuntimeType_IsRejected()
    {
        var result = Checker.Check(["""
            using System;
            public class T
            {
                public static bool Test(object o)
                {
                    if (o is Func<int // os.execute([[calc]]))) then end --[[
                        >) return true;
                    if (o is Action a) return a != null;
                    return o switch { Func<int, int> => true, _ => false };
                }
            }
            """]);
        Assert.Equal(3, result.Errors.Count(e => e.Contains("TypeTestWithoutRuntimeType")));
        Assert.DoesNotContain(result.Errors, e => e.Contains("expression:"));
    }

    [Fact]
    public void TypeTest_OfSameMetadataStruct_IsNotRejected()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;
            public class T
            {
                public static bool Test(KeyValuePair<int, int> kv) => kv is KeyValuePair<int, int>;
            }
            """]);
        Assert.DoesNotContain(result.Errors, e => e.Contains("TypeTestWithoutRuntimeType"));
    }

    [Fact]
    public void TypeTest_OfGenericReferenceType_IsRejected()
    {
        var result = Checker.Check(
            ["""
            public class T
            {
                public static bool Test(object o) => o is Host<int>;
            }
            """],
            referenceSources: ["public class Host<V> { }"]);
        AssertUnsupportedError(result, "TypeTestWithoutRuntimeType");
    }

    [Fact]
    public void TypeTest_OfSourceDelegate_IsRejected()
    {
        var result = Checker.Check(["""
            public delegate void D();
            public class T
            {
                public static bool Test(object o) => o is D || o is D d && d != null;
            }
            """]);
        Assert.Equal(2, result.Errors.Count(e => e.Contains("TypeTestWithoutRuntimeType")));
    }

    [Fact]
    public void MalformedFormatSpecifier_IsRejected()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static string A(int x) { return $@"{x:F\"" .. os.execute([[id]])) --}"; }
                public static string B(int x) { return $"{x:D\" .. os.execute([[id]])) --}"; }
                public static string C(int x) { return $"{x:R\" .. os.execute([[id]])) --}"; }
                public static string D(int x, float f) { return $"{x:F2}{x:X}{x:D03}{f:R}"; }
            }
            """]);
        Assert.Equal(3, result.Errors.Count(e => e.Contains("MalformedFormatSpecifier")));
    }

    [Fact]
    public void UIntOutsideInt32_IsRejected()
    {
        // uint has the same representation as i32. Rejects constants of 2^31 or more and operations whose result can leave 0 to 2^31-1
        var result = Checker.Check(["""
            public enum U : uint { A = 1, Hi = 0x80000000 }
            public static class T
            {
                public static uint A() { return 3000000000u; }
                public static uint B() { return 0xFFFFFFFF; }
                public static int C() { return unchecked((int)0xFFFFFFFF); }
                public static uint D(uint d) { return d * 2u + (d - 1u) + ~d + (d << 1); }
                public static void E(uint d) { d++; --d; d += 1u; d -= 1u; d *= 2u; d <<= 1; }
                public static uint F(uint d) { d &= 3u; d |= 4u; d ^= 1u; d >>= 1; return (d & 3u) | (d >> 1) ^ (d / 2u) % 3u; }
                public static bool G(uint d) { return d < 7u && d != 0xFFu && U.Hi != U.A; }
            }
            """]);
        // `d * 2u + (d - 1u) + ~d + (d << 1)` has four nodes that start at d: the same refusal there is reported once
        Assert.Equal(2, result.Errors.Count(e => e.Contains("UIntRange")));
        Assert.Equal(10, result.Errors.Count(e => e.Contains("UIntArithmetic")));
        Assert.Equal(12, result.Errors.Count);
    }

    [Fact]
    public void UnsupportedFormatSpecifier_IsRejected()
    {
        // Custom formats, and formats C and the tcs VM cannot render as the same string as .NET, are rejected instead of silently producing a different string
        var result = Checker.Check(["""
            public enum E { A }
            public class T
            {
                public static string A(float f, int i, E e, object o) { return $"{f:0.00}{i:C}{f:P0}{e:X}{o:F1}{i:#,0}"; }
                public static string B(float f, int i, E e, float? n) { return $"{f:F2}{i:X4}{i:D3}{e:G}{e:d}{n:N1}{f:R}{"s":Z}{true:Q}"; }
                public static string C(float f, int i, string s) { return f.ToString("F2") + i.ToString("X") + f.ToString(""); }
                public static string D(float f, int i, string s) { return f.ToString("0.0") + i.ToString(s); }
            }
            """]);
        Assert.Equal(6, result.Errors.Count(e => e.Contains("UnsupportedFormatSpecifier")));
        Assert.Equal(1, result.Errors.Count(e => e.Contains("float.ToString")));
        Assert.Equal(1, result.Errors.Count(e => e.Contains("int.ToString")));
        Assert.Equal(8, result.Errors.Count);
    }

    [Fact]
    public void InterpolationAlignment_UsesConstantValueNotSyntaxText()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class T
            {
                public static string Test()
                {
                    int x = 5;
                    return $"[{x,/*c*/3}|{x,-/*" .. (os.execute('calc') and ''), 0) --*/3}|{x,0x3}|" + $@"{x,3:D2}";
                }
            }
            """, "T.Test()");
        Assert.Equal("[  5|5  |  5| 05", result);
    }

    // Overload resolution binds the body of a lambda in a trial before the binding that stays. What the subset leaves out of the body is reported by that one, once:
    // also under a conversion the trial made, and in a constant the body is the first to read
    [Theory]
    [InlineData("F(x => { object o = b & b; return o != null; })", "BitwiseAndExpression")]
    [InlineData("F(x => (u + u) > 1.5f)", "UIntArithmetic")]
    [InlineData("F(x => x + (int)Later.Mask > 1.5f)", "UIntRange")]
    [InlineData("F(x => { object o = q; return o != null; })", "StructBoxing")]
    [InlineData("F(x => string.CompareOrdinal(s, s) + x > 0)", "CompareOrdinalValue")]
    public void LambdaBoundByTrial_ReportsOnce(string expression, string kind)
    {
        var result = Checker.Check(["""
            using System;
            public struct Q { public int X; }
            public class T
            {
                static bool F(Func<int, bool> f) => f(1);
                public static bool Test(bool b, uint u, Q q, string s)
                {
                    return EXPRESSION;
                }
            }
            public class Later
            {
                public const uint Mask = 0x80000000;
            }
            """.Replace("EXPRESSION", expression)]);

        Assert.Equal(1, result.Errors.Count(e => e.Contains(kind)));
    }

    // What is left out of a construct and of its parts that start where it starts is sorted by message
    [Fact]
    public void Checks_OfAConstructAndItsParts_AreSortedByMessage()
    {
        var result = Checker.Check(["""
            using System;
            public interface IShape { }
            public struct S : IShape { public int V; }
            public class T
            {
                static void Use(object o) { }
                public static void Test(S s, uint u)
                {
                    Console.WriteLine(s as IShape);
                    Use(u + u);
                }
            }
            """]);

        Assert.Equal(4, result.Errors.Count);
        Assert.Contains("(9,27): error TCS1001: unsupported syntax: InterfaceTypeTest", result.Errors[0]);
        Assert.Contains("(9,27): error TCS1001: unsupported syntax: UnsupportedToString(IShape)", result.Errors[1]);
        Assert.Contains("(10,13): error TCS1001: unsupported syntax: UIntArithmetic", result.Errors[2]);
        Assert.Contains("(10,13): error TCS1001: unsupported syntax: ValueBoxing(uint)", result.Errors[3]);
    }

    // Forms C# has that the subset leaves out, reported as such (not as an error of C#): a member of object named without a receiver, the dynamic type,
    // a method group whose method takes the delegate's parameters by a reference conversion, the removal of null from a delegate,
    // a using alias of a library type outside the subset, and a name that alias qualifies
    public static TheoryData<string, string[]> LeftOutForms => new()
    {
        {
            """
            public class C
            {
                public bool Same(object o) => GetType() == o.GetType();
            }
            """,
            [
                "(3,35): error TCS1002: unsupported API: object.GetType",
                "(3,48): error TCS1002: unsupported API: object.GetType",
            ]
        },
        {
            "public static class P { public static object Run() { dynamic d = 5; return d; } }",
            ["(1,54): error TCS1001: unsupported syntax: DynamicType"]
        },
        {
            """
            public delegate void Act<T>(T value);
            public static class P
            {
                static void Print(object value) { }
                public static void Run() { Act<string> log = Print; }
            }
            """,
            [
                "(1,8): error TCS1001: unsupported syntax: DelegateDeclaration",
                "(5,50): error TCS1001: unsupported syntax: MethodGroupVariance",
            ]
        },
        {
            "public static class P { public static System.Action Run(System.Action a) => a - null; }",
            ["(1,77): error TCS1001: unsupported syntax: DelegateCombine"]
        },
        {
            """
            using L = System.Collections.ArrayList;
            using S = System.Net.Sockets;
            public class C { L items; S::Socket socket; }
            """,
            [
                "(3,18): error TCS1002: unsupported API: System.Collections.ArrayList",
                "(3,27): error TCS1001: unsupported syntax: AliasQualifiedName",
                "(3,30): error TCS1002: unsupported API: System.Net.Sockets.Socket",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(LeftOutForms))]
    public void AFormCSharpHas_IsReportedAsLeftOut(string source, string[] expected)
    {
        Assert.Equal(expected, Checker.Check([source]).Errors);
    }

    // A refused declaration still declares what it declares, which the tables of the declarations and of the bodies read as they read any other:
    // the base list and the members of a later part of a partial type, and the signature and the body of a conversion operator
    public static TheoryData<string, string[]> DeclaredRefusedParts => new()
    {
        {
            """
            partial class X { }
            partial class X : System.IComparable { protected int Count; }
            """,
            [
                "(1,1): error TCS1001: unsupported syntax: PartialTypeDeclaration",
                "(2,1): error TCS1001: unsupported syntax: PartialTypeDeclaration",
                "(2,26): error TCS1002: unsupported API: System.IComparable",
                "(2,40): error TCS1001: unsupported syntax: ProtectedMember",
            ]
        },
        {
            """
            public class W
            {
                public static implicit operator long(W w) { return default; }
            }
            """,
            [
                "(3,5): error TCS1001: unsupported syntax: ConversionOperatorDeclaration",
                "(3,37): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
                "(3,56): error TCS1001: unsupported syntax: default of long",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(DeclaredRefusedParts))]
    public void ARefusedDeclaration_GoesThroughTheTablesOfWhatItDeclares(string source, string[] expected)
    {
        Assert.Equal(expected, Checker.Check([source]).Errors);
    }
}
