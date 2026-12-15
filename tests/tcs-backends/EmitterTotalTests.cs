using TinyCs.Vm;

namespace TinyCs.Backends.Tests;

// An emitter has no exit for an IL it cannot write: it stops only at a limit of its output or at a bug of the compiler (CFail.Limit, CFail.Internal).
// So every program the compiler accepts is written by both: the programs of tests/tcs/samples, and tcs itself (what src/tcs/sources.sh gives it)
public class EmitterTotalTests
{
    private static string Read(params string[] path) => File.ReadAllText(TestRepo.Path_(path));

    [Fact]
    public void EveryAcceptedProgram_EmitsOnBothBackends()
    {
        var samples = TestRepo.Path_("tests", "tcs", "samples");
        foreach (var file in Directory.GetFiles(samples, "*.cs").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (name == "host_api_stub.cs") continue;
            string[] refs = name == "host_api_game.cs" ? [Read("tests", "tcs", "samples", "host_api_stub.cs")] : [];
            Emits([File.ReadAllText(file)], refs, [], name);
        }
        // tcs itself: its declarations of what the outside gives it as references, then the compiler, the backends, the API and the CLI
        string[] declared = [TestRepo.Path_("src", "tcs", "Api", "TcsFiles.cs"), TestRepo.Path_("src", "tcs", "Cli", "CliProcess.cs")];
        var sources = new List<string>();
        foreach (var dir in new[] { "Compiler", "CBackend", "VmBackend", "Api", "Cli" })
        {
            foreach (var file in Directory.GetFiles(TestRepo.Path_("src", "tcs", dir), "*.cs").Order(StringComparer.Ordinal))
            {
                if (!declared.Contains(file)) sources.Add(File.ReadAllText(file));
            }
        }
        Emits([.. sources], [.. declared.Select(File.ReadAllText)], ["Tcs.Cli.*"], "tcs");
    }

    private static void Emits(string[] sources, string[] refs, string[] exports, string name)
    {
        try
        {
            SelfHostC.Emit(sources, null, lib: true, referenceSources: refs);
        }
        catch (CBackendException ex)
        {
            throw new Xunit.Sdk.XunitException(name + ": C: " + ex.Message);
        }
        try
        {
            Assert.NotEmpty(SelfHostVm.Emit(sources, null, exports, refs));
        }
        catch (VmException ex)
        {
            throw new Xunit.Sdk.XunitException(name + ": tcs vm: " + ex.Message);
        }
    }
}
