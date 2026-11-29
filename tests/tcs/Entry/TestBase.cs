using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TinyCs;

/// <summary>The repo the tests run in.</summary>
public static class TestRepo
{
    /// <summary>The root of the repo: the directory above the test assembly that holds tcs.slnx.</summary>
    public static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        for (string? dir = AppContext.BaseDirectory; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "tcs.slnx"))) return dir;
        }
        throw new InvalidOperationException("the repo root (tcs.slnx) was not found above " + AppContext.BaseDirectory);
    }

    public static string Path_(params string[] parts) => Path.Combine([Root, .. parts]);
}

/// <summary>The tcsvm command (src/tcs-vm/CMakeLists.txt), built once per test process.</summary>
public static class Tcsvm
{
    private static readonly Lazy<string> Built = new(Build);

    public static string Exe => Built.Value;

    private static string Build()
    {
        var dir = Directory.CreateTempSubdirectory("tcsvm-bin-").FullName;
        string[][] steps =
        [
            ["-S", TestRepo.Path_("src", "tcs-vm"), "-B", dir, "-DCMAKE_BUILD_TYPE=Release"],
            ["--build", dir, "--target", "tcsvm", "--parallel"],
        ];
        foreach (var args in steps)
        {
            using var p = Process.Start(new ProcessStartInfo("cmake", args) { RedirectStandardError = true, RedirectStandardOutput = true })!;
            var error = p.StandardError.ReadToEndAsync();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException("tcsvm build failed:\n" + output + error.Result);
        }
        return Path.Combine(dir, OperatingSystem.IsWindows() ? "tcsvm.exe" : "tcsvm");
    }
}

/// <summary>The .NET oracle: compiles C# with Roslyn and runs it in this process on real .NET, to get the stdout that the tcs paths must match.
/// The expected values come from a real C# implementation, not from values written by hand.</summary>
public static class DotnetOracle
{
    public enum Failure { None, Compile, Timeout, Threw }

    /// <summary>Output is what the program wrote to stdout (also when it threw). Errors are the compile errors; Thrown is the exception of the program.</summary>
    public sealed record Result(Failure Failure, string Output, IReadOnlyList<string> Errors, Exception? Thrown)
    {
        public bool Ok => Failure == Failure.None;
    }

    /// <summary>TinySystem.Linq alone, for programs that use the collections of System.</summary>
    public static readonly Lazy<SyntaxTree> Linq = new(() =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(TestRepo.Path_("src", "tcs-system", "Linq.cs")), path: "TinySystem/Linq.cs"));

    /// <summary>What tcs-system.props adds to a .NET project, as source: Math and MathF are TinySystem.Math (the transcendental functions are bit-identical to the C runtime),
    /// Dictionary and HashSet are TinySystem's (insertion order), and TinySystem.Linq.</summary>
    public static readonly Lazy<SyntaxTree[]> Library = new(() =>
    [
        CSharpSyntaxTree.ParseText("global using Math = TinySystem.Math;\nglobal using MathF = TinySystem.Math;\n"),
        CSharpSyntaxTree.ParseText(File.ReadAllText(TestRepo.Path_("src", "tcs-system", "Collections.cs"))),
        Linq.Value,
    ]);

    /// <summary>Compiles the trees and calls into the assembly with `call`, capturing stdout.
    /// The capture goes through ConsoleCapture (the one AsyncLocal routing of the process), so runs in parallel tests do not mix, and the routing flows into the task that runs the program.</summary>
    public static Result Run(IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> references, OutputKind kind, Action<Assembly> call, TimeSpan timeout,
        string name = "TcsDotnetOracle")
    {
        var compilation = CSharpCompilation.Create(name, trees, references, new CSharpCompilationOptions(kind, concurrentBuild: false));
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        if (!emitted.Success)
            return new Result(Failure.Compile, "", [.. emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())], null);
        image.Position = 0;
        var context = new AssemblyLoadContext(name, isCollectible: true);
        try
        {
            var assembly = context.LoadFromStream(image);
            using var writer = new StringWriter { NewLine = "\n" };
            using (Tests.ConsoleCapture.BeginOut(writer))
            {
                var invocation = Task.Run(() => call(assembly));
                try
                {
                    if (!invocation.Wait(timeout)) return new Result(Failure.Timeout, writer.ToString(), [], null);
                }
                catch (AggregateException e)
                {
                    var inner = e.InnerException is TargetInvocationException t ? t.InnerException ?? t : e.InnerException ?? e;
                    return new Result(Failure.Threw, writer.ToString(), [], inner);
                }
            }
            return new Result(Failure.None, writer.ToString(), [], null);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>Calls the entry point of a program (Main, or the top-level statements).</summary>
    public static void CallEntryPoint(Assembly assembly)
    {
        var entry = assembly.EntryPoint ?? throw new InvalidOperationException("no entry point");
        entry.Invoke(null, entry.GetParameters().Length == 0 ? null : [Array.Empty<string>()]);
    }
}
