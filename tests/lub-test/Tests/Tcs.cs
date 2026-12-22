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
        // The rest compiles the C of tcs with gcc or clang and their sanitizers
        if (!site.Linux) yield break;
        yield return One("library", "scripts/tcs-lib-test.sh");
        yield return One("runtime", "tests/tcs/c/c.sh");
        yield return One("self", "tests/tcs/self/self.sh");
        yield return One("reload", "tests/tcs/vm/reload.sh");
        foreach (var variant in new[] { "gcc", "clang", "vm", "gcc-check", "clang-check", "vm-check" }) yield return Programs(variant, onRequest: false);
        // Needs emcc (emsdk) in PATH
        yield return Programs("emcc", onRequest: true);
    }

    private static Test One(string name, string script, IDictionary<string, string?>? env = null, bool onRequest = false) =>
        new("tcs." + name, ["tcs"], run => run.Script(script, env: env, timeout: TimeSpan.FromHours(1)))
        { Alone = true, OnRequest = onRequest, Timeout = TimeSpan.FromHours(1) };

    /// <summary>The programs of tests/tcs/run on .NET and in one more way, which have to say the same.</summary>
    private static Test Programs(string variant, bool onRequest) =>
        One("run." + variant, "tests/tcs/run/run.sh", new Dictionary<string, string?> { ["VARIANTS"] = variant }, onRequest);
}
