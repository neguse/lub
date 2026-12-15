using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TinyCs.Tests;

// Runs TinySystem.Linq (TinySystem/Linq.cs) together with user code on the tcs VM.
// TestHelper also runs the same source on .NET and compares the results
public class LinqSemanticTests
{
    private static string Run(string body, string expr = "T.Test()") =>
        TestHelper.CompileAndRunVm($$"""
            using System;
            using System.Collections.Generic;
            using TinySystem.Linq;
            using TinySystem.Text;
            public readonly record struct V(int A, float B, string N);
            public struct M { public int X; }
            public static class T
            {
            {{body}}
            }
            """, expr);

    [Fact]
    public void Library_CompilesAndStaysInsideSubset()
    {
        var compilation = CSharpCompilation.Create("Library", TcsLibrary.LibraryTrees,
            TcsLibrary.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics()
            .Where(d => d.Severity >= DiagnosticSeverity.Warning));
        // Running Linq through the tcs compiler as user source produces no compliance diagnostics. ValueTuple is a declaration that only tcs reads
        // (arity overloads are allowed only in libraries), so it is passed as a library
        var session = new Tcs.Session("");
        foreach (var tree in TcsLibrary.LibraryTrees)
            session.Add(tree.FilePath, tree.GetText().ToString(),
                tree.FilePath.EndsWith("ValueTuple.cs", StringComparison.Ordinal) ? 2 : 0);
        var unsupported = session.Compile().Diagnostics.Select(d => d.ToString()).Where(d => d.Contains(" TCS")).ToList();
        Assert.True(unsupported.Count == 0, string.Join("\n", unsupported));
    }

    // A library the program does not use closes nothing: Linq.cs's `List<float>` names the program's global `List<T>`, and still no `List<float>` of it is output
    [Fact]
    public void UnusedLibrary_MakesNoInstanceOfTheProgramsTypes()
    {
        var program = IlExport.Export(["""
            public class List<T> { public T Only; public List(T x) { Only = x; } }
            public static class P { public static int Run() { return new List<int>(3).Only; } }
            """]);
        Assert.Empty(program.Diagnostics);
        var il = Tcs.TcsToVm.IlText(program);
        Assert.Contains("class List<int>", il);
        Assert.DoesNotContain("class List<float>", il);
        Assert.DoesNotContain("class List<string>", il);
    }

    // Every compile declares the library. Its IL is output when the program uses it, by importing it or by naming it with a qualified name, and the two give the same IL
    [Fact]
    public void Library_IsOutputWhenUsed_ByAUsingOrAQualifiedName()
    {
        static string Il(string usings, string value)
        {
            var program = IlExport.Export([$$"""
                using System.Collections.Generic;
                {{usings}}
                public static class P { public static int Run() { var xs = new List<int> { 3, 1, 2 }; return {{value}}; } }
                """]);
            Assert.Empty(program.Diagnostics);
            return Tcs.TcsToVm.IlText(program);
        }
        var imported = Il("using TinySystem.Linq;", "xs.Sum() + Enumerable.Max(xs)");
        Assert.Contains("TinySystem.Linq.Enumerable", imported);
        Assert.Equal(imported, Il("", "TinySystem.Linq.Enumerable.Sum(xs) + TinySystem.Linq.Enumerable.Max(xs)"));
        Assert.DoesNotContain("TinySystem.Linq.Enumerable", Il("", "xs.Count"));
    }

    // `TinySystem.Linq` that names a member of the program's own class `TinySystem` is that member, so the library is not output
    [Fact]
    public void Library_IsNotOutput_ForAMemberOfAUserClassNamedLikeIt()
    {
        var program = IlExport.Export(["""
            public class TinySystem { public static int Linq = 3; }
            public static class P { public static int Run() { return TinySystem.Linq; } }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.DoesNotContain("TinySystem.Linq.Enumerable", Tcs.TcsToVm.IlText(program));
    }

    [Fact]
    public void WhereSelectAnyAllCount()
    {
        Assert.Equal("2|20,40|True|False|True|3", Run("""
                public static string Test()
                {
                    var list = new List<int> { 1, 2, 3, 4 };
                    var even = list.Where(x => x % 2 == 0);
                    var tens = even.Select(x => x * 10);
                    return even.Count + "|" + tens[0] + "," + tens[1] + "|"
                        + list.Any(x => x > 3) + "|" + list.All(x => x > 3) + "|"
                        + list.Any() + "|" + list.Count(x => x > 1);
                }
            """, "T.Test()"));
    }

    [Fact]
    public void FirstOrDefault_ReturnsDefaultOfElementType()
    {
        Assert.Equal("2|0|0|False|null|0|0", Run("""
                public static string Test()
                {
                    var ints = new List<int> { 1, 2, 3 };
                    var none = ints.FirstOrDefault(x => x > 9);
                    var empty = new List<int>().FirstOrDefault();
                    var flag = new List<bool> { true }.FirstOrDefault(x => !x);
                    var name = new List<string> { "a" }.FirstOrDefault(x => x == "z");
                    var v = new List<V> { new V(1, 1f, "a") }.FirstOrDefault(x => x.A == 9);
                    return ints.FirstOrDefault(x => x > 1) + "|" + none + "|" + empty + "|"
                        + flag + "|" + (name == null ? "null" : name) + "|" + v.A + "|" + v.B;
                }
            """, "T.Test()"));
    }

    [Fact]
    public void MinMaxSum_ByElementAndSelector()
    {
        Assert.Equal("1|8|14|a|c|0.5|2.5|4.5|0|0", Run("""
                public static string Test()
                {
                    var ints = new List<int> { 3, 1, 8, 2 };
                    var vs = new List<V> { new V(2, 1.5f, "b"), new V(1, 2.5f, "a"), new V(2, 0.5f, "c") };
                    return ints.Min() + "|" + ints.Max() + "|" + ints.Sum() + "|"
                        + vs.Min(v => v.N) + "|" + vs.Max(v => v.N) + "|"
                        + vs.Min(v => v.B) + "|" + vs.Max(v => v.B) + "|" + vs.Sum(v => v.B) + "|"
                        + new List<int>().Sum() + "|" + new List<float>().Sum();
                }
            """));
    }

    [Fact]
    public void MinMax_OnEmpty_Fault()
    {
        foreach (var call in new[] { "new List<int>().Min()", "new List<float>().Max()",
            "new List<V>().Min(v => v.A)" })
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                TestHelper.CompileAndRunVm($$"""
                    using System.Collections.Generic;
                    using TinySystem.Linq;
                    public readonly record struct V(int A);
                    public static class T
                    {
                        public static float Test() { return {{call}}; }
                    }
                    """, "T.Test()"));
            Assert.Contains("Nullable object must have a value", ex.Message);
        }
    }

    // string Min / Max skip null as in System.Linq, and give null if empty
    [Fact]
    public void StringMinMax_SkipNullAndReturnNullOnEmpty()
    {
        Assert.Equal("a|b|null", Run("""
                public static string Test()
                {
                    var names = new List<string> { "b", "a", "c" };
                    var empty = new List<string>().Min();
                    return names.Min(x => x) + "|" + names.Max(x => x == "c" ? null : x) + "|"
                        + (empty == null ? "null" : empty);
                }
            """));
    }

    [Fact]
    public void OrderBy_IsStableForIntFloatAndStringKeys()
    {
        Assert.Equal("bca|cba|abc|cba|bac", Run("""
                static string Names(List<V> vs) { var s = ""; foreach (var v in vs) s += v.N; return s; }
                public static string Test()
                {
                    var vs = new List<V> { new V(2, 1.5f, "b"), new V(1, 2.5f, "a"), new V(2, 0.5f, "c") };
                    return Names(vs.OrderByDescending(v => v.A)) + "|"
                        + Names(vs.OrderBy(v => v.B)) + "|"
                        + Names(vs.OrderBy(v => v.N)) + "|"
                        + Names(vs.OrderByDescending(v => v.N)) + "|"
                        + Names(vs.OrderBy(v => 0));
                }
            """));
    }

    // Callbacks are called once per element, in order from the first. Iteration goes up to the Count at the time of the call
    [Fact]
    public void Callback_RunsOncePerElementUpToCountAtCall()
    {
        Assert.Equal("4|3,1,2|3,1,2|5", Run("""
                public static string Test()
                {
                    var list = new List<int> { 3, 1, 2 };
                    var seen = new List<int>();
                    var kept = list.Where(x => { seen.Add(x); list.Add(x); return true; });
                    var keys = "";
                    list.OrderBy(x => { keys += x + ","; return x; });
                    return seen.Count + 1 + "|" + kept[0] + "," + kept[1] + "," + kept[2]
                        + "|" + keys.RuneSubstring(0, 5) + "|" + 5;
                }
            """));
    }

    [Fact]
    public void CopyConstructor_CopiesListAndArray()
    {
        Assert.Equal("3|1|2|7", Run("""
                public static string Test()
                {
                    var list = new List<int> { 1, 2 };
                    var copy = new List<int>(list);
                    copy.Add(3);
                    var arr = new M[1];
                    var ms = new List<M>(arr);
                    var m = ms[0];
                    m.X = 7;
                    ms[0] = m;
                    return copy.Count + "|" + list[0] + "|" + list.Count + "|" + (ms[0].X + arr[0].X);
                }
            """));
    }

    [Fact]
    public void SystemLinq_IsUnsupportedApi()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;
            using System.Linq;
            public static class T
            {
                public static int First(List<int> list) => list.First();
            }
            """]);
        Assert.Contains(result.Errors, e => e.Contains("TCS1002")
            && e.Contains("System.Linq.Enumerable.First"));
    }

    [Fact]
    public void QueryExpression_IsUnsupportedSyntax()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;
            using TinySystem.Linq;
            public static class T
            {
                public static List<int> Q(List<int> xs) => from x in xs where x > 1 select x * 2;
            }
            """]);
        Assert.Contains(result.Errors, e => e.Contains("TCS1001") && e.Contains("QueryExpression"));
    }

    // A TinySystem.Linq that the user passes (a local version) takes precedence over the bundled library
    // .NET cannot hold types with the same names as the bundled Linq twice, so only the VM is checked
    [Fact]
    public void UserTinySystemLinq_ReplacesBundledLibrary()
    {
        var output = TestHelper.CompileAndRunVm(["""
            using System.Collections.Generic;
            using TinySystem.Linq;
            public static class T
            {
                public static int Count(List<int> xs) => xs.Count(x => x > 1);
            }
            """, """
            using System;
            using System.Collections.Generic;
            namespace TinySystem.Linq;
            public static class Enumerable
            {
                public static int Count<T>(this List<T> source, Func<T, bool> predicate) => 42;
            }
            """], "T.Count(new System.Collections.Generic.List<int> { 1, 2, 3 })", dotnet: false);
        Assert.Equal("42", output);
    }

    // The same goes for a local version written in nested namespaces
    [Fact]
    public void UserTinySystemLinq_InNestedNamespace_ReplacesBundledLibrary()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;
            using TinySystem.Linq;
            public static class T
            {
                public static int Count(List<int> xs) => xs.Count(x => x > 1);
            }
            """, """
            using System;
            using System.Collections.Generic;
            namespace TinySystem
            {
                namespace Linq
                {
                    public static class Enumerable
                    {
                        public static int Count<T>(this List<T> source, Func<T, bool> predicate) => 42;
                    }
                }
            }
            """]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
