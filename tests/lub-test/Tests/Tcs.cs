namespace LubTest.Tests;

/// <summary>The tests of tcs itself (docs/tcs/design.md, chapter 10). Each is a script, which whoever works on tcs also runs by hand and with arguments.
/// None of them needs a build of lub. Each uses several cores and builds projects that share src/tcs, so nothing runs beside it.</summary>
public static class Tcs
{
    public static IEnumerable<Test> All(Site site)
    {
        yield return One("language", "scripts/tcs-test.sh");
        yield return One("spec", "scripts/tcs-spec.sh");
        yield return One("live", "tests/tcs/live/live.sh");
        // Every fourth edit, of all programs but tcs itself. The others are for whoever works on tcs
        yield return One("each", "tests/tcs/live/live.sh", arguments: ["--each", "--part", "1/4", "/"]);
        // Label tcs-native: what the C compiler of each system makes of the C. On Windows that is cl, in the environment of Visual Studio
        yield return One("self", "tests/tcs/self/self.sh", site.Windows ? new Dictionary<string, string?> { ["CC"] = "tests/tcs/cl.sh" } : null, native: true);
        foreach (var variant in site.Windows ? new[] { "cl", "vm-cl" } : site.Mac ? ["clang", "vm"] : ["gcc", "vm"]) yield return Programs(variant, native: true);
        // Needs emcc (emsdk) in PATH
        yield return Programs("emcc", onRequest: true);
        // The rest compiles the C of tcs with gcc or clang and their sanitizers
        if (!site.Linux) yield break;
        // Always the same programs. Others are for whoever works on tcs
        yield return One("random", "tests/tcs/random/random.sh", arguments: ["--count", "100", "--ways", "vm,gcc-O0", "--in-c", "5"]);
        yield return One("grow", "tests/tcs/grow.sh");
        yield return One("library", "scripts/tcs-lib-test.sh");
        yield return One("runtime", "tests/tcs/c/c.sh");
        yield return One("reload", "tests/tcs/vm/reload.sh");
        yield return One("debug", "tests/tcs/vm/debug.sh");
        yield return One("damage", "tests/tcs/vm/damage.sh");
        foreach (var variant in new[] { "clang", "gcc-check", "clang-check", "vm-check" }) yield return Programs(variant);
    }

    private static Test One(string name, string script, IDictionary<string, string?>? env = null, bool native = false, bool onRequest = false, string[]? arguments = null) =>
        new("tcs." + name, native ? ["tcs", "tcs-native"] : ["tcs"], run => run.Script(script, arguments, env: env, timeout: TimeSpan.FromHours(1)))
        { Alone = true, OnRequest = onRequest, Timeout = TimeSpan.FromHours(1) };

    /// <summary>The programs of tests/tcs/run on .NET and in one more way, which have to say the same.</summary>
    private static Test Programs(string variant, bool native = false, bool onRequest = false) =>
        One("run." + variant, "tests/tcs/run/run.sh", new Dictionary<string, string?> { ["VARIANTS"] = variant }, native, onRequest);
}
