using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TinyCs.Tests;

public class InterfaceTests
{
    // An interface that inherits itself, directly, through other interfaces, or through the type it is nested in, is CS0529 (C#).
    // A generic interface is the same interface whatever its type arguments are, so I<T> : I<I<T>> is a cycle too.
    // Roslyn reports it on every interface whose base closes the cycle, and an interface that only inherits from the cycle (E) is not reported
    [Theory]
    [InlineData("public interface I : I { }")]
    [InlineData("public interface I : J { }\npublic interface J : I { }")]
    [InlineData("public interface I<T> : I<T> { }")]
    [InlineData("public interface I<T> : J<T> { }\npublic interface J<T> : I<T> { }")]
    [InlineData("public interface I<T> : I<I<T>> { }\npublic class B : I<int> { }")]
    [InlineData("public interface I : I { }\npublic class B : I { }\npublic static class P { public static bool F() { I b = new B(); return b != null; } }")]
    [InlineData("public interface A : B { }\npublic interface B : C { }\npublic interface C : A, D { }\npublic interface D { }\npublic interface E : A { }")]
    [InlineData("public interface I : J, I { }\npublic interface J { }")]
    [InlineData("public interface I : I.J { public interface J { } }")]
    [InlineData("public class C { public interface I : I { } }")]
    [InlineData("namespace N { public interface I : M.J { } }\nnamespace M { public interface J : N.I { } }")]
    // The base that closes the cycle is dropped, so a class implements only what remains (no CS0535 for J.G)
    [InlineData("public interface I : J { int F(); }\npublic interface J : I { int G(); }\npublic class B : I { public int F() => 1; }")]
    public void InheritanceCycle_IsCS0529OnTheSameDeclarationsAsRoslyn(string source)
    {
        var expected = RoslynErrorLines(source);
        Assert.Contains(expected, e => e.EndsWith(" CS0529"));
        Assert.Equal(expected, TcsErrorLines(source));
    }

    [Theory]
    [InlineData("public interface Outer { public interface Inner : Outer { } }")]
    [InlineData("public interface IA { }\npublic interface IB : IA { }\npublic interface IC : IA { }\npublic interface ID : IB, IC { }\npublic class Impl : ID { }")]
    [InlineData("public interface IG<T> { }\npublic interface IH<T> : IG<IG<T>> { }\npublic class Impl : IH<int> { }")]
    [InlineData("public interface IG<T> { }\npublic interface IS : IG<IS> { }")]
    [InlineData("public class C : C.I { public interface I { } }")]
    public void AcyclicInheritance_IsAcceptedLikeRoslyn(string source)
    {
        Assert.Empty(RoslynErrorLines(source));
        Assert.Empty(TcsErrorLines(source));
    }

    [Fact]
    public void InheritanceCycle_NamesTheBaseAndTheInterface()
    {
        var result = Checker.Check(["""
            public interface I : J { }
            public interface J : I { }
            public interface K<T> : K<K<T>> { }
            public interface L : I { }
            """]);

        Assert.Equal([
            "(1,1): error CS0529: Inherited interface 'J' causes a cycle in the interface hierarchy of 'I'",
            "(2,1): error CS0529: Inherited interface 'I' causes a cycle in the interface hierarchy of 'J'",
            "(3,1): error CS0529: Inherited interface 'K<K<T>>' causes a cycle in the interface hierarchy of 'K<T>'",
        ], result.Errors);
    }

    // The build of the IL that the backends read stops at CS0529, before monomorphization expands I<I<...<int>...>> without end
    [Fact]
    public void InheritanceCycle_StopsTheBuildOfTheIl()
    {
        var job = Tcs.TcsCompile.Il(Tcs.Outputs.C);
        job.Inputs.Source("", "public interface I<T> : I<I<T>> { } public class B : I<int> { } public static class P { public static bool F() => new B() != null; }");
        var result = job.Run();

        Assert.Equal("error", result.Kind);
        Assert.Equal(["(1,1): error CS0529: Inherited interface 'I<I<T>>' causes a cycle in the interface hierarchy of 'I<T>'"],
            result.Blocking.Select(d => d.ToString()));
    }

    // "line id" of each error, in line order
    internal static List<string> RoslynErrorLines(string source)
    {
        var compilation = CSharpCompilation.Create("t", [CSharpSyntaxTree.ParseText(source)], TcsLibrary.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return [.. compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line + 1) + " " + d.Id)
            .Order()];
    }

    internal static List<string> TcsErrorLines(string source) =>
        [.. Checker.Check([source]).Errors
            .Select(e => e[1..e.IndexOf(',')] + " " + e.Split(' ')[2].TrimEnd(':'))
            .Order()];

    // The methods of one name that two interfaces an interface inherits have are one group: a call chooses among all of them
    [Fact]
    public void MethodsOfOneName_InTwoInheritedInterfaces_AreOneGroup()
    {
        var result = TestHelper.CompileAndRunVm("""
            public interface IInteger { int Add(int i); }
            public interface IFloat { int Add(float f); }
            public interface INumber : IInteger, IFloat { }
            public class N : INumber
            {
                public int Add(int i) => 1;
                public int Add(float f) => 2;
            }
            public class T
            {
                public static string Test()
                {
                    INumber n = new N();
                    return n.Add(1) + ":" + n.Add(1.5f);
                }
            }
            """,
            "T.Test()");
        Assert.Equal("1:2", result);
    }

    [Fact]
    public void Interface_ClassImplementation()
    {
        var result = TestHelper.CompileAndRunVm("""
            public interface IGreeter
            {
                string Greet(string name);
            }
            public class Hello : IGreeter
            {
                public string Greet(string name)
                {
                    return "Hello, " + name;
                }
            }
            public class T
            {
                public static string Test()
                {
                    var h = new Hello();
                    return h.Greet("world");
                }
            }
            """,
            "T.Test()");
        Assert.Equal("Hello, world", result);
    }

    [Fact]
    public void Interface_MultipleInterfaces()
    {
        var result = TestHelper.CompileAndRunVm("""
            public interface IMovable
            {
                int Speed { get; }
            }
            public interface IDamageable
            {
                int Health { get; }
            }
            public class Player : IMovable, IDamageable
            {
                public int Speed { get; } = 10;
                public int Health { get; } = 100;
            }
            public class T
            {
                public static int Test()
                {
                    var p = new Player();
                    return p.Speed + p.Health;
                }
            }
            """,
            "T.Test()");
        Assert.Equal("110", result);
    }
}
