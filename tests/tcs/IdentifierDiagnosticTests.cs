namespace TinyCs.Tests;

// Identifiers of user declarations keep their C# spelling. No spelling is reserved: the names the compiler makes (constructors,
// operators, the receiver, temporaries) have their own forms, and the C name of an entity escapes what C does not have (Compiler/Names.cs).
// --ref types are out of scope
[Collection(ConsoleCollection.Name)]
public class IdentifierDiagnosticTests
{
    private const string Source = """
        namespace A.B_C { public class X { } }
        public class My_Type { }
        public enum E_num { A }
        public class P
        {
            public int __hp;
            public int 速度;
            public void @new() { }
            public int ctor { get; set; }
            public int self;
            public static int F(int __a)
            {
                var __b = __a;
                foreach (var __c in new[] { 1 }) { }
                var __tcs_b0 = 1;
                return __b + __tcs_b0;
            }
        }
        public record R(int __v);
        public class Math { }
        public class List { }
        """;

    [Fact]
    public void Transpile_SpellingsOnceReservedAreAccepted()
    {
        var result = Checker.Check([Source]);

        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Check_SpellingsOnceReservedExit0()
    {
        var dir = Directory.CreateTempSubdirectory("tcs_identifiers_");
        try
        {
            var input = Path.Combine(dir.FullName, "input.cs");
            File.WriteAllText(input, Source);
            var (exitCode, _, stderr) =
                ConsoleCapture.Run(() => Tcs.Program.Main(["check", input]));
            Assert.Equal(0, exitCode);
            Assert.DoesNotContain("TCS1001", stderr);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    // A local spelled like a temporary the compiler makes (`__tcs_b0`, `__init`) is the program's own: the compiler's temporaries are named `<b0>`
    [Fact]
    public void LocalsSpelledLikeTemporaries_RunAsWritten()
    {
        const string source = """
            public class Point { public int X; }
            public static class P
            {
                public static int Test()
                {
                    var __init = 5;
                    var __tcs_b0 = 2;
                    var p = new Point { X = __init };
                    int total = 0;
                    foreach (var __tcs_elements in new[] { 1, 2 }) total += __tcs_elements * __tcs_b0;
                    return p.X + total;
                }
            }
            """;
        Assert.Empty(Checker.Check([source]).Errors);
        Assert.Equal("11", TestHelper.CompileAndRunVm(source, "P.Test()"));
    }

    // `_` in member and local names, names starting with a single `_`, `.`-separated namespaces,
    // and `new` / `ctor` locals can be written as is
    [Fact]
    public void UnderscoreMembersAndLocals_AreNotDiagnosed()
    {
        const string source = """
            namespace Game.Core
            {
                public enum Kind { Big_Value, _small }
                public class Player
                {
                    public int max_hp = 9;
                    public int _init = 1;
                    public int Get_Hp(int a_b, int _c)
                    {
                        var @new = a_b + _c;
                        var ctor = @new + max_hp + _init;
                        return ctor + (int)Kind._small;
                    }
                }
            }
            public static class P
            {
                public static int Test() => new Game.Core.Player().Get_Hp(1, 2);
            }
            """;
        var result = Checker.Check([source]);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal("14", TestHelper.CompileAndRunVm(source, "P.Test()"));
    }

    // --ref types are host declarations and are not subject to diagnostics
    [Fact]
    public void RefStubIdentifiers_AreNotDiagnosed()
    {
        var result = Checker.Check(["""
            public static class P
            {
                public static int Test() => Host_Api.__Get() + Host_Api.ctor;
            }
            """], referenceSources: ["""
            namespace Host_Ns { public class Handle_ { } }
            public static class Host_Api
            {
                public static int __Get() => 1;
                public static int ctor;
            }
            """]);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }
}
