using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TinyCs;
using TinyCs.Backends;

namespace TinyCs.Backends.Tests;

/// <summary>
/// Differential harness for execution backends. Runs the same TinyC# source through tcs2c→C→gcc, the tcs VM (VmBackend.cs), and real .NET, and compares stdout.
/// With the C stdout as the baseline, it requires the C GC stress run and the VM (normal + GC stress) to produce the same output, and also to
/// match real .NET (same configuration as tcs-system.props). Programs where .NET intentionally gives different results (the System.Random sequence, out-of-range (char) not stopping,
/// byte sequences that do not fit in UTF-16) exclude .NET via AssertBackendParity / AssertBackendFaultParity, and the caller holds the expected stdout.
/// GC runs only at frame boundaries (tcs_lib_gc in the shipped lib form), so GC semantics are verified with AssertParityLib, which runs
/// Setup / Frame×N / Report in lib form. With the C-side
/// GC stress (-DTCS_GC_STRESS=1: an old-generation full GC at every boundary + 256-byte
/// nursery chunks), a missing root / write barrier shows up as a live object being collected / overwritten and the output changing.
/// </summary>
internal static partial class Backends
{
    private static readonly TimeSpan CompileTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);
    public static readonly string ProjectRoot = TestRepo.Root;
    public static readonly string? CCompiler = FindCCompiler();

    public static readonly string[] StrictFlags =
        ["-O2", "-ffp-contract=off", "-fwrapv", "-fexcess-precision=standard",
            // On initialization, checks that the offsets in the type descriptors (docs/tcs/object-model.md) match the offsetof of the generated structs
            "-DTCS_VERIFY_TYPES"];

    private static string? FindCCompiler()
    {
        var configured = Environment.GetEnvironmentVariable("CC");
        foreach (var candidate in new[] { configured, "gcc", "cc", "clang" })
        {
            if (string.IsNullOrEmpty(candidate)) continue;
            try
            {
                var psi = Start(candidate, ["--version"]);
                var result = Run(psi, TimeSpan.FromSeconds(10));
                if (result.ExitCode == 0) return candidate;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
                or InvalidOperationException)
            {
            }
        }
        return null;
    }

    public static string Sample(string relative) =>
        File.ReadAllText(Path.Combine(ProjectRoot, relative));

    /// <summary>Generates C source (emit only, no compile).</summary>
    public static string EmitC(string[] sources, string? entryClass,
        bool lib = false, bool digestF32 = false) =>
        SelfHostC.Emit(sources, entryClass, lib, digestF32);

    /// <summary>tcs2c → C compiler → run (main form: the whole Main is one frame and
    /// GC does not run).</summary>
    public static string RunC(string[] sources, string? entryClass,
        bool stress = false, IEnumerable<string>? extraFlags = null)
    {
        var c = EmitC(sources, entryClass);
        return CompileAndRunC(c, stress, extraFlags);
    }

    public static string CompileAndRunC(string cSource, bool stress = false,
        IEnumerable<string>? extraFlags = null, string? extraCSource = null)
    {
        var compiler = CCompiler
            ?? throw new InvalidOperationException("no C compiler available");
        var dir = Directory.CreateTempSubdirectory("tcs2c-test-");
        try
        {
            var exe = Path.Combine(dir.FullName,
                OperatingSystem.IsWindows() ? "program.exe" : "program");
            var flags = new List<string>(StrictFlags);
            if (stress) flags.Add("-DTCS_GC_STRESS=1");
            if (extraFlags != null) flags.AddRange(extraFlags);
            var units = new List<(string Name, string Text)> { ("program", cSource) };
            if (extraCSource != null) units.Add(("host", extraCSource));
            // Each C file is compiled on its own, in the directory and by its name alone: the compile is then a function of the text and the flags only,
            // and a compiler cache in front of the compiler (ccache as `gcc` on PATH) answers for a text it has already compiled
            foreach (var (name, text) in units)
            {
                File.WriteAllText(Path.Combine(dir.FullName, name + ".c"), text);
                var compile = Run(Start(compiler, [.. flags, "-c", name + ".c", "-o", name + ".o"], dir.FullName), CompileTimeout);
                if (compile.ExitCode != 0)
                    throw new InvalidOperationException(
                        $"C compile failed:\n{compile.Stderr}\n--- C ---\n{Number(text)}");
            }
            var link = Run(Start(compiler, [.. units.Select(u => u.Name + ".o"), "-o", exe, "-lm"], dir.FullName), CompileTimeout);
            if (link.ExitCode != 0)
                throw new InvalidOperationException($"C link failed:\n{link.Stderr}");
            var run = Run(Start(exe, []), RunTimeout);
            if (run.ExitCode != 0)
                throw Exited($"C program exited with {run.ExitCode}:\n{run.Stderr}\n" +
                    $"stdout:\n{run.Stdout}", run.Stdout, FaultKinds.OfC(run.Stderr));
            return run.Stdout.Replace("\r\n", "\n").TrimEnd('\n');
        }
        finally
        {
            try { dir.Delete(recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Calls the --lib C from a host (a separate translation unit):
    /// tcs_lib_init → Setup → (Frame → tcs_lib_gc)×N → Report.</summary>
    public static string RunCLib(string[] sources, string cls, int frames,
        bool stress = false)
    {
        var c = EmitC(sources, null, lib: true);
        var host = $$"""
            void tcs_lib_init(void);
            void tcs_lib_gc(void);
            void tcs_entry_{{cls}}_Setup(void);
            void tcs_entry_{{cls}}_Frame(void);
            void tcs_entry_{{cls}}_Report(void);
            int main(void)
            {
                int i;
                tcs_lib_init();
                tcs_entry_{{cls}}_Setup();
                tcs_lib_gc();
                for (i = 0; i < {{frames}}; i++) {
                    tcs_entry_{{cls}}_Frame();
                    tcs_lib_gc();
                }
                tcs_entry_{{cls}}_Report();
                return 0;
            }
            """;
        return CompileAndRunC(c, stress, extraCSource: host);
    }

    /// <summary>Requires stdout to match across C (normal + GC stress), the VM, and real .NET, and returns that stdout.</summary>
    public static string AssertParity(string[] sources, string entryClass)
    {
        var c = AssertBackendParity(sources, entryClass);
        Assert.Equal(RunDotnet(sources, entryClass), c);
        return c;
    }

    public static string AssertParity(string source, string entryClass) =>
        AssertParity([source], entryClass);

    /// <summary>Requires the stdout of C (normal + GC stress) and the VM to match, and returns the C stdout. .NET is excluded
    /// only for programs where .NET intentionally gives different results (the caller holds the expected stdout).</summary>
    public static string AssertBackendParity(string[] sources, string entryClass)
    {
        var c = RunC(sources, entryClass);
        Assert.Equal(c, RunC(sources, entryClass, stress: true));
        if (VmEnabled) Assert.Equal(c, RunVm(sources, entryClass));
        return c;
    }

    public static string AssertBackendParity(string source, string entryClass) =>
        AssertBackendParity([source], entryClass);

    /// <summary>Requires C (normal + GC stress) and the VM to stop with a fault of the same kind, real .NET to stop with an exception
    /// that this kind stands for (FaultKinds), and the stdout up to that point to match (il-spec §12). Returns that stdout.</summary>
    public static string AssertFaultParity(string source, string entryClass)
    {
        var c = BackendFault(source, entryClass);
        var dotnet = Faulted(() => RunDotnet(source, entryClass));
        Assert.Equal(dotnet.Stdout, c.Stdout);
        var thrown = (Exception)dotnet.Fault!;
        Assert.True(FaultKinds.OfDotnet(thrown).Contains(c.Fault),
            $"C and the VM fault with `{c.Fault}`, which does not stand for the {thrown.GetType().FullName} of .NET (FaultKinds)");
        return c.Stdout;
    }

    /// <summary>For a program only C has (the VM refuses a form it cannot have): requires C (normal + GC stress) to match real .NET, and returns that stdout.</summary>
    public static string AssertCParity(string source, string entryClass)
    {
        var c = RunC([source], entryClass);
        Assert.Equal(c, RunC([source], entryClass, stress: true));
        Assert.Equal(RunDotnet(source, entryClass), c);
        return c;
    }

    /// <summary>For a program only C has: requires C (normal + GC stress) to stop with a fault that stands for the exception real .NET stops with,
    /// and the stdout up to that point to match. Returns that stdout.</summary>
    public static string AssertCFaultParity(string source, string entryClass)
    {
        var c = Faulted(() => RunC([source], entryClass));
        Assert.Equal(c, Faulted(() => RunC([source], entryClass, stress: true)));
        var dotnet = Faulted(() => RunDotnet(source, entryClass));
        Assert.Equal(dotnet.Stdout, c.Stdout);
        var thrown = (Exception)dotnet.Fault!;
        Assert.True(FaultKinds.OfDotnet(thrown).Contains((string)c.Fault!),
            $"C faults with `{c.Fault}`, which does not stand for the {thrown.GetType().FullName} of .NET (FaultKinds)");
        return c.Stdout;
    }

    /// <summary>Requires C (normal + GC stress) and the VM to both stop with a fault of the same kind, and the stdout up to the fault to match.
    /// .NET is excluded only for faults where .NET does not stop (values that tcs defines more narrowly than C#).</summary>
    public static string AssertBackendFaultParity(string source, string entryClass) =>
        BackendFault(source, entryClass).Stdout;

    private static (string Stdout, string Fault) BackendFault(string source, string entryClass)
    {
        var c = Faulted(() => RunC([source], entryClass));
        Assert.Equal(c, Faulted(() => RunC([source], entryClass, stress: true)));
        if (VmEnabled) Assert.Equal(c, Faulted(() => RunVm([source], entryClass)));
        return (c.Stdout, (string)c.Fault!);
    }

    /// <summary>The stdout of running the same source on real .NET (Console.Out is one per process, so runs are sequential).
    /// Compiles with the same configuration as tcs-system.props: Math / MathF are TinySystem.Math (transcendental functions bit-identical to runtime/math),
    /// TinySystem.Linq is source, Dictionary / HashSet are TinySystem's implementations (insertion order). The default string comparison is
    /// ordinal because of the test process's InvariantGlobalization (tests/tcs-backends/tcs-backends-tests.csproj). If frames is passed, calls it in lib form
    /// (Setup → Frame×frames → Report).</summary>
    public static string RunDotnet(string[] sources, string entryClass, int? frames = null)
    {
        var result = DotnetOracle.Run([.. sources.Select(s => CSharpSyntaxTree.ParseText(s)), .. DotnetOracle.Library.Value], DotnetReferences.Value,
            OutputKind.DynamicallyLinkedLibrary,
            assembly =>
            {
                var type = assembly.GetType(entryClass)!;
                if (frames is { } n)
                {
                    type.GetMethod("Setup")!.Invoke(null, null);
                    for (var i = 0; i < n; i++) type.GetMethod("Frame")!.Invoke(null, null);
                    type.GetMethod("Report")!.Invoke(null, null);
                }
                else
                {
                    type.GetMethod("Main")!.Invoke(null, null);
                }
            }, RunTimeout, "TcsDotnetRun");
        switch (result.Failure)
        {
            case DotnetOracle.Failure.Compile: throw new InvalidOperationException("C# compile failed:\n" + string.Join("\n", result.Errors));
            case DotnetOracle.Failure.Timeout: throw new InvalidOperationException($".NET timed out after {RunTimeout}");
            case DotnetOracle.Failure.Threw: throw Exited($".NET threw: {result.Thrown}", result.Output, result.Thrown);
        }
        return result.Output.TrimEnd('\n');
    }

    public static string RunDotnet(string source, string entryClass) => RunDotnet([source], entryClass);

    private static readonly Lazy<MetadataReference[]> DotnetReferences = new(() =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))]);

    /// <summary>The stdout up to the fault, and the fault: the name of its kind for C and the VM, the exception for .NET.</summary>
    private static (string Stdout, object? Fault) Faulted(Func<string> run)
    {
        try
        {
            var stdout = run();
            throw new Xunit.Sdk.XunitException($"expected a fault, but completed:\n{stdout}");
        }
        catch (InvalidOperationException exited)
            when (exited.Data[ExitedStdout] is string stdout)
        {
            return (stdout.Replace("\r\n", "\n").TrimEnd('\n'), exited.Data[ExitedFault]);
        }
    }

    // Exception for a nonzero exit (including faults). Holds the stdout of the program that ran and the fault in Data
    private const string ExitedStdout = "stdout";
    private const string ExitedFault = "fault";

    private static InvalidOperationException Exited(string message, string stdout, object? fault)
    {
        var error = new InvalidOperationException(message);
        error.Data[ExitedStdout] = stdout;
        error.Data[ExitedFault] = fault;
        return error;
    }

    /// <summary>In lib form (with frame-boundary GC), requires stdout to match across C (normal + stress), the VM, and real .NET (which calls
    /// Setup / Frame×N / Report in the same order), and returns that stdout.</summary>
    public static string AssertParityLib(string source, string cls, int frames)
    {
        var c = RunCLib([source], cls, frames);
        Assert.Equal(c, RunCLib([source], cls, frames, stress: true));
        if (VmEnabled) Assert.Equal(c, RunVmLib([source], cls, frames));
        Assert.Equal(RunDotnet([source], cls, frames), c);
        return c;
    }

    private static string Number(string text) => string.Join("\n",
        text.Split('\n').Select((l, i) => $"{i + 1,5}: {l}"));

    private static ProcessStartInfo Start(string file, IEnumerable<string> args, string? directory = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            WorkingDirectory = directory ?? "",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }

    private static (int ExitCode, string Stdout, string Stderr) Run(
        ProcessStartInfo psi, TimeSpan timeout)
    {
        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"cannot start {psi.FileName}");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new TimeoutException($"{psi.FileName} timed out after {timeout}");
        }
        return (process.ExitCode, stdout.GetAwaiter().GetResult(),
            stderr.GetAwaiter().GetResult());
    }
}

/// <summary>A Fact that is skipped in environments without a C compiler.</summary>
public sealed class CFactAttribute : FactAttribute
{
    public CFactAttribute()
    {
        if (Backends.CCompiler is null) Skip = "no C compiler (gcc/cc/clang) on PATH";
    }
}

public sealed class CTheoryAttribute : TheoryAttribute
{
    public CTheoryAttribute()
    {
        if (Backends.CCompiler is null) Skip = "no C compiler (gcc/cc/clang) on PATH";
    }
}
