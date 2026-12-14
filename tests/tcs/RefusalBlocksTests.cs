using System.Text.RegularExpressions;

namespace TinyCs.Tests;

// A refusal names the outputs that cannot have the form it refuses. `tcs check` reports every refusal and `tcs c` stops on all of these,
// while `tcs vm` stops only on the refusals that block the VM: the forms that only the C output cannot have (a user type that implements a
// --ref interface, a type test or a cast to a --ref type, GC.Collect outside the entry, a call of a Main that collects,
// two --ref declarations whose C symbols are one) do not stop it
[Collection(ConsoleCollection.Name)]
public class RefusalBlocksTests
{
    private const string Stub = """
        namespace Eng
        {
            public class Tex { public int W; }
            public interface IHook { void Run(int v); }
            public interface IPlain { int Get(); }
            public static class Host { public static object Any() => null; }
            public static class Draw { public static void C_d() { } }
            public static class Draw_c { public static void D() { } }
        }
        """;

    private const string OnlyCRefuses = """
        using System;
        using Eng;
        public class Hook : IHook { public int Seen; public void Run(int v) { Seen = v; } }
        public static class P
        {
            static void Work() { GC.Collect(); }
            public static void Main()
            {
                object o = Host.Any();
                bool 速度 = o is Tex;
                Tex t = (Tex)o;
                bool plain = o is IPlain;
                Work();
                GC.Collect();
            }
            public static void Again() { Main(); }
        }
        """;

    private static readonly string[] OnlyC =
    [
        "(3,21): error TCS1001: unsupported syntax: RefInterfaceImplementation(Eng.IHook)",
        "(6,26): error TCS1001: unsupported syntax: GcCollectOutsideMain",
        "(10,28): error TCS1001: unsupported syntax: RefTypeTest(Eng.Tex)",
        "(11,17): error TCS1001: unsupported syntax: RefCast(Eng.Tex)",
        "(12,27): error TCS1001: unsupported syntax: RefInterfaceTypeTest(Eng.IPlain)",
        "(16,34): error TCS1001: unsupported syntax: CallToCollectingMain",
        "(8,34): error TCS1001: unsupported syntax: HostCSymbolCollision(tcs_host_eng_draw_c_d, Eng.Draw.C_d)",
    ];

    // The same program with a form that no output has (a long)
    private static readonly string BothRefuse = OnlyCRefuses.Replace("        Work();", "        long n = 1;\n        Work();");

    private static readonly string[] Both =
    [
        "(3,21): error TCS1001: unsupported syntax: RefInterfaceImplementation(Eng.IHook)",
        "(6,26): error TCS1001: unsupported syntax: GcCollectOutsideMain",
        "(10,28): error TCS1001: unsupported syntax: RefTypeTest(Eng.Tex)",
        "(11,17): error TCS1001: unsupported syntax: RefCast(Eng.Tex)",
        "(12,27): error TCS1001: unsupported syntax: RefInterfaceTypeTest(Eng.IPlain)",
        "(13,9): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
        "(17,34): error TCS1001: unsupported syntax: CallToCollectingMain",
        "(8,34): error TCS1001: unsupported syntax: HostCSymbolCollision(tcs_host_eng_draw_c_d, Eng.Draw.C_d)",
    ];

    [Fact]
    public void TcsCheck_ReportsEveryRefusal_AndVmFailsOnlyOnTheOnesThatBlockIt()
    {
        var check = Run("check", OnlyCRefuses);
        Assert.Equal(1, check.ExitCode);
        Assert.Equal(OnlyC, check.Errors);

        var vm = Run("vm", OnlyCRefuses);
        Assert.Equal(0, vm.ExitCode);
        Assert.Empty(vm.Errors);
        Assert.True(vm.Wrote);

        var c = Run("c", OnlyCRefuses);
        Assert.Equal(1, c.ExitCode);
        Assert.Equal(OnlyC, c.Errors);
        Assert.False(c.Wrote);

        Assert.Equal(Both, Run("check", BothRefuse).Errors);
        var vmStopped = Run("vm", BothRefuse);
        Assert.Equal(1, vmStopped.ExitCode);
        Assert.Equal(["(13,9): error TCS1001: unsupported syntax: LongType (numbers are int and float)"], vmStopped.Errors);
        Assert.False(vmStopped.Wrote);
        Assert.Equal(Both, Run("c", BothRefuse).Errors);
    }

    // A refusal that blocks only C does not hide what the VM itself cannot build: `tcs check`, `tcs vm` and `tcs c` report the body that has no IL
    [Fact]
    public void ARefusalOnlyOfC_DoesNotHideWhatTheVmRefuses()
    {
        const string source = """
            public class C { }
            public static class P
            {
                public static void Main()
                {
                    object o = new C();
                    object t = (Eng.Tex)o != null ? o as C : null;
                }
            }
            """;
        string[] all = ["(7,20): error TCS1001: unsupported syntax: RefCast(Eng.Tex)", "(7,41): error TCS1001: unsupported syntax: as C",
            "(8,34): error TCS1001: unsupported syntax: HostCSymbolCollision(tcs_host_eng_draw_c_d, Eng.Draw.C_d)"];
        Assert.Equal(all, Run("check", source).Errors);
        var vm = Run("vm", source);
        Assert.Equal(1, vm.ExitCode);
        Assert.Equal(["(7,41): error TCS1001: unsupported syntax: as C"], vm.Errors);
        Assert.Equal(all, Run("c", source).Errors);
    }

    // The positioned errors a command prints (without the path), its exit code, and whether it wrote its output
    private static (int ExitCode, string[] Errors, bool Wrote) Run(string command, string source)
    {
        var dir = Directory.CreateTempSubdirectory("tcs_refusal_");
        try
        {
            var input = Path.Combine(dir.FullName, "input.cs");
            var stub = Path.Combine(dir.FullName, "stub.cs");
            var output = Path.Combine(dir.FullName, "out");
            File.WriteAllText(input, source);
            File.WriteAllText(stub, Stub);
            string[] args = command == "check" ? [command, input, "--ref", stub] : [command, input, "--ref", stub, "-o", output];
            var (exitCode, _, stderr) = ConsoleCapture.Run(() => Tcs.Program.Main(args));
            var errors = Regex.Matches(stderr, @"\(\d+,\d+\): error .*").Select(m => m.Value.TrimEnd('\r')).ToArray();
            return (exitCode, errors, File.Exists(output));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
