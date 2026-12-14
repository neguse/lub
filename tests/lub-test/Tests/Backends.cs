namespace LubTest.Tests;

/// <summary>LUB_BACKEND names the graphics backend and the device it draws with, `&lt;backend&gt;[:&lt;device&gt;]`.
/// The chosen device is the one that draws (the adapter lub logs), and a device that is missing or does not fit the backend stops lub at startup, before a backend starts.</summary>
public static class Backends
{
    private static readonly string[] Labels = ["cs", "cs-steps", "backend"];

    public static IEnumerable<Test> All(Site site)
    {
        if (site.Linux)
        {
            // What each backend logs of the adapter it draws with
            foreach (var (backend, adapter) in new[] { ("vulkan", "vk: adapter: "), ("sdlgpu", "sdlgpu: adapter: ") })
            {
                yield return new Test($"backend.{backend}.lavapipe", Labels, run => Draws(run, backend + ":lavapipe", adapter + "llvmpipe"));
                // The SwiftShader of Chrome is outside the directories of installed Vulkan ICDs, so it is chosen by the path of its manifest.
                // The test is declared only where Chrome is
                if (site.SwiftShader is { } manifest)
                    yield return new Test($"backend.{backend}.swiftshader", Labels, run => Draws(run, backend + ":" + manifest, adapter + "SwiftShader"));
            }
        }
        if (site.Windows) yield return new Test("backend.d3d12.warp", Labels, run => Draws(run, "d3d12:warp", "d3d12: adapter: Microsoft Basic Render Driver"));
        yield return new Test("backend.device-not-found", Labels, async run =>
        {
            // The Vulkan ICDs that can be named are looked for in the directories the XDG variables name (and /etc), so an empty one hides lavapipe
            var empty = Path.Combine(run.Temp, "empty");
            Directory.CreateDirectory(empty);
            var env = new Dictionary<string, string?> { ["XDG_CONFIG_HOME"] = empty, ["XDG_CONFIG_DIRS"] = empty, ["XDG_DATA_HOME"] = empty, ["XDG_DATA_DIRS"] = empty };
            await Refused(run, ["vulkan:lavapipe", "sdlgpu:" + Path.Combine(run.Temp, "missing_icd.json")], "not found", env);
        });
        yield return new Test("backend.device-misfit", Labels, run => Refused(run, ["metal:warp", "openxr:x", "d3d12:lavapipe", "vulkan:warp"], "does not fit"));
        // An XR headset and a browser page are where these draw, so with --headless they stop at startup
        yield return new Test("backend.headless-refused", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            foreach (var value in new[] { "openxr", "webgpu" })
            {
                var output = await run.Headless(run.Site.Lub, [Prepare.AllTcsb(run.Site), "--entry", "TestIndexedDraw"], value);
                run.Check(!output.Ok, $"LUB_BACKEND={value} --headless: lub exited with 0");
                run.Check(output.Text.Contains($"backend '{value}' cannot draw without a window", StringComparison.Ordinal),
                    $"LUB_BACKEND={value} --headless: expected an error that says it cannot draw without a window");
            }
        });
    }

    private static async Task Draws(Run run, string pair, string adapter)
    {
        var png = Path.Combine(run.Temp, "capture.png");
        var output = await CsRuntime.OnVm(run, "TestIndexedDraw", pair, ["--capture", png, "--capture-frame", "3", "--fixed-dt", CsRuntime.FixedDt]);
        run.Check(output.Text.Contains(adapter, StringComparison.Ordinal), $"expected `{adapter}` in the output");
        run.Check(File.Exists(png), "no capture was written");
    }

    /// <summary>lub refuses each value at startup: it exits with an error that names the device, and starts no backend.</summary>
    private static async Task Refused(Run run, string[] values, string reason, IDictionary<string, string?>? env = null)
    {
        await Prepare.Lub(run);
        await Prepare.CsTests(run);
        foreach (var value in values)
        {
            var output = await run.Headless(run.Site.Lub, [Prepare.AllTcsb(run.Site), "--entry", "TestIndexedDraw"], value, env);
            var device = value[(value.IndexOf(':') + 1)..];
            run.Check(!output.Ok, $"LUB_BACKEND={value}: lub exited with 0");
            run.Check(output.Text.Contains($"'{device}'", StringComparison.Ordinal) && output.Text.Contains(reason, StringComparison.Ordinal),
                $"LUB_BACKEND={value}: expected an error that names '{device}' and says `{reason}`");
            run.Check(!output.Text.Contains("backend selected", StringComparison.Ordinal), $"LUB_BACKEND={value}: a backend started");
        }
    }
}
