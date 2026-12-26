using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>`lub --backend &lt;backend&gt;[:&lt;device&gt;]` names the graphics backend and the device it draws with.
/// The chosen device is the one that draws (the adapter lub logs), and a device that is missing or does not fit the backend stops lub at startup with exit code 1, before a backend starts.
/// --backend wins over the Backend of App.Config, which wins over the default. The environment says nothing of it, nor of any other option.</summary>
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
        yield return new Test("backend.unknown", Labels, run => Refused(run, ["nosuch"], "unknown backend"));
        yield return new Test("backend.args.vm", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            await BadArgs(run, run.Site.Lub, [Prepare.AllTcsb(run.Site)], isOneGame: false);
        });
        yield return new Test("backend.app-args.vm", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            await AppArgs(run, run.Site.Lub, [Prepare.AllTcsb(run.Site), "--entry", "TestArgs"]);
        });
        yield return new Test("backend.entry.vm", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            await Entries(run, run.Site.Lub, [Prepare.AllTcsb(run.Site)]);
        });
        // .NET execution shares the C runtime with the tcs VM player, so it is run on one OS
        if (site.Linux)
        {
            yield return new Test("backend.entry.dotnet", Labels, async run => await Entries(run, await Prepare.CsTestsOnDotnet(run), []));
            yield return new Test("backend.entry.c", Labels, async run => await Entries(run, await Prepare.CsTestsInC(run), [])) { Timeout = TimeSpan.FromHours(1) };
            yield return new Test("backend.app-args.dotnet", Labels, async run =>
            {
                await AppArgs(run, await Prepare.CsTestsOnDotnet(run), ["--entry", "TestArgs"]);
            });
            yield return new Test("backend.args.dotnet", Labels, async run =>
            {
                await BadArgs(run, await Prepare.CsTestsOnDotnet(run), [], isOneGame: true);
            });
            yield return new Test("backend.args.c", Labels, async run => await BadArgs(run, await Prepare.CsTestsInC(run), [], isOneGame: true)) { Timeout = TimeSpan.FromHours(1) };
        }
        // lub looks for the entry among the arguments as the player reads them, so the value of --backend before a sample name is not taken for the entry.
        // The sample is copied, because lub writes what it compiles into .lub/ next to the .csproj
        yield return new Test("backend.sample-name", Labels, async run =>
        {
            await Prepare.Lub(run);
            var sample = Path.Combine(run.Temp, "samples", "00_hello");
            Directory.CreateDirectory(sample);
            foreach (var file in Directory.GetFiles(site.Path_("samples", "00_hello"))) File.Copy(file, Path.Combine(sample, Path.GetFileName(file)));
            var env = new Dictionary<string, string?>();
            var png = Path.Combine(run.Temp, "capture.png");
            var output = await run.Exec(site.Lub, ["--backend", site.Backend, "00_hello", "--headless", "--capture", png, "--capture-frame", "3"], env, run.Temp,
                TimeSpan.FromMinutes(10));
            DrewWith(run, output, site.Backend, png);
        });
        // A game shipped as an export snapshot with the player next to it starts with no entry: the player runs the .tcsb next to itself, and --backend still chooses the pair
        yield return new Test("backend.exported", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            var snapshot = Path.Combine(run.Temp, "snapshot");
            var noDisplay = new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null };
            await run.Must(site.Lub, ["export", site.Os, Prepare.AllTcsb(site), "--entry", "TestIndexedDraw", "-o", snapshot], noDisplay);
            var png = Path.Combine(run.Temp, "capture.png");
            var player = await CopyPlayer(run, snapshot);
            var output = await run.Exec(player, ["--backend", site.Backend, "--headless", "--capture", png, "--capture-frame", "3", "--fixed-dt", CsRuntime.FixedDt],
                noDisplay, run.Temp, TimeSpan.FromMinutes(10));
            DrewWith(run, output, site.Backend, png);
            // A script whose variable is unset passes `--backend $B --headless` as `--backend --headless`
            var bad = await run.Exec(player, ["--backend", "--headless"], noDisplay, run.Temp, TimeSpan.FromMinutes(10));
            run.Check(bad.ExitCode == 1 && bad.Text.Contains("lub: --backend needs <backend>[:<device>]", StringComparison.Ordinal),
                $"--backend --headless: expected exit code 1 and `lub: --backend needs <backend>[:<device>]`, got {bad.ExitCode}");
        });
        // The .tcsb of an export has the name of the class that --entry gave, so that the player beside it runs that one, and no other that is called so
        yield return new Test("backend.exported-entry", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            foreach (var (entry, game) in new[] { ("South.TestNamed", "South.TestNamed"), ("TestNamedAlone", "South.TestNamedAlone") })
            {
                var snapshot = Path.Combine(run.Temp, entry);
                await run.Must(site.Lub, ["export", site.Os, Prepare.AllTcsb(site), "--entry", entry, "-o", snapshot]);
                foreach (var file in new[] { entry + ".tcsb", entry + ".csproj" })
                    run.Check(File.Exists(Path.Combine(snapshot, file)) == file.EndsWith(".tcsb", StringComparison.Ordinal), $"--entry {entry}: {file}");
                await Runs(run, await CopyPlayer(run, snapshot), [], game);
            }
            var both = Path.Combine(run.Temp, "both");
            var output = await run.Exec(site.Lub, ["export", site.Os, Prepare.AllTcsb(site), "--entry", "TestNamed", "-o", both]);
            run.Check(output.ExitCode == 1 && output.Text.Contains("there are several classes TestNamed : IGame", StringComparison.Ordinal), "--entry TestNamed: exported one of the two");
        });
        // lub export draws nothing (its one frame runs without a device), so a --backend it would not use, and what only a backend does, is an error and not ignored
        yield return new Test("backend.export", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            var noDisplay = new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null };
            string[] export = ["export", site.Os, Prepare.AllTcsb(site), "--entry", "TestIndexedDraw"];
            const string DrawsNothing = "lub: export draws nothing and runs one frame, so it takes no --control, --backend, --gpu-validation or --vulkan-render-pass";
            var snapshot = Path.Combine(run.Temp, "snapshot");
            foreach (var (bad, error) in new[]
            {
                (new[] { "-o", snapshot, "--backend", site.Backend }, DrawsNothing),
                (["-o", snapshot, "--gpu-validation"], DrawsNothing),
                (["-o", snapshot, "--vulkan-render-pass"], DrawsNothing),
                (new[] { "--backend", "-o", snapshot }, "lub: --backend needs <backend>[:<device>]"),
                ([], "usage: lub export <web|linux|windows|macos|ios|android> <entry> -o <dir>"),
            })
            {
                var output = await run.Exec(site.Lub, [.. export, .. bad], noDisplay, timeout: TimeSpan.FromMinutes(10));
                var shown = string.Join(" ", bad);
                run.Check(output.ExitCode == 1, $"{shown}: exited with {output.ExitCode}, not 1");
                run.Check(output.Text.Contains(error, StringComparison.Ordinal), $"{shown}: expected `{error}`");
                run.Check(!Directory.Exists(snapshot), $"{shown}: wrote {snapshot}");
            }
        });
        // An XR headset and a browser page are where these draw, so with --headless they stop at startup
        yield return new Test("backend.headless-refused", Labels, async run =>
        {
            await Prepare.Lub(run);
            await Prepare.CsTests(run);
            foreach (var value in new[] { "openxr", "webgpu" })
            {
                var output = await run.Headless(run.Site.Lub, [Prepare.AllTcsb(run.Site), "--entry", "TestIndexedDraw"], value);
                run.Check(output.ExitCode == 1, $"--backend {value} --headless: lub exited with {output.ExitCode}, not 1");
                run.Check(output.Text.Contains($"backend '{value}' cannot draw without a window", StringComparison.Ordinal),
                    $"--backend {value} --headless: expected an error that says it cannot draw without a window");
            }
        });
        // TestBackendConfig names openxr in App.Config, which cannot draw with --headless: whether lub stops shows which choice won
        yield return new Test("backend.config-overridden", Labels, async run =>
        {
            var output = await CsRuntime.OnVm(run, "TestBackendConfig", site.Backend, []);
            run.Check(output.Text.Contains("config: backend 'openxr' is overridden by --backend", StringComparison.Ordinal),
                "expected the line that says --backend overrides the backend of App.Config");
            run.Check(output.Text.Contains("backend selected: " + Site.BackendOf(site.Backend), StringComparison.Ordinal), $"expected {Site.BackendOf(site.Backend)} to draw");
        });
        yield return new Test("backend.config-chosen", Labels, async run =>
        {
            var output = await Options.Hosts(site).First().WithoutBackend(run, "TestBackendConfig");
            run.Check(output.ExitCode == 1, $"lub exited with {output.ExitCode}, not 1");
            run.Check(output.Text.Contains("backend 'openxr' cannot draw without a window", StringComparison.Ordinal), "expected the openxr of App.Config to be chosen");
        });
        foreach (var host in Options.Hosts(site))
        {
            // What an option says is said by nothing else: a variable that the process inherits changes nothing. Were it read, each would leave its sign in the output, write the file, or stop lub
            yield return new Test("backend.env-ignored." + host.Name, Labels, async run =>
            {
                var file = Path.Combine(run.Temp, "code");
                var env = new Dictionary<string, string?>
                {
                    ["LUB_BACKEND"] = "nosuch",
                    ["LUB_PROFILE"] = "1",
                    ["LUB_PROFILE_START_FRAME"] = "1",
                    ["LUB_PROFILE_FRAME"] = "2",
                    ["LUB_PROFILE_EVERY"] = "1",
                    ["LUB_PROFILE_LABEL"] = "env",
                    ["LUB_GPU_STATS"] = "1",
                    ["LUB_GPU_STATS_EVERY"] = "1",
                    ["LUB_DIGEST_TRACE"] = "1",
                    ["LUB_VK_DEBUG"] = "1",
                    ["LUB_D3D12_DEBUG"] = "1",
                    ["LUB_VK_RENDER_PASS"] = "1",
                    ["LUB_EXIT_FILE"] = file,
                    ["LUB_NATIVE_LIB"] = Path.Combine(run.Temp, "nosuch"),
                };
                var drawn = await host.Play(run, "TestBindingsDigest", ["--digest", "--", "mode=new"], site.Pair("vulkan"), env);
                run.Check(drawn.Ok, $"exited with {drawn.ExitCode}");
                foreach (var sign in new[] { "nosuch", "LUB_PROFILE", "LUB_GPU_STATS", "trace ", "validation layer", "debug layer", "render pass" })
                    run.Check(!drawn.Text.Contains(sign, StringComparison.Ordinal), $"`{sign}` is in the output: a variable was read");
                run.Check(!File.Exists(file), "LUB_EXIT_FILE was read");
                var chosen = await host.WithoutBackend(run, "TestBackendConfig", env);
                run.Check(chosen.Text.Contains("backend 'openxr' cannot draw without a window", StringComparison.Ordinal), "expected the openxr of App.Config to be chosen");
            })
            { Timeout = TimeSpan.FromHours(1) };
            if (site.Pair("vulkan") is { } vulkan)
            {
                yield return new Test("backend.vulkan-render-pass." + host.Name, Labels, async run =>
                {
                    foreach (var (option, way) in new[] { (Array.Empty<string>(), "dynamic rendering"), (["--vulkan-render-pass"], "render pass") })
                    {
                        var output = await host.Play(run, "TestBindingsDigest", [.. option, "--", "mode=new"], vulkan);
                        run.Check(output.Ok && Regex.IsMatch(output.Text, $@"vk: adapter: .*\(Vulkan [0-9.]+, {way}\b"), $"exited with {output.ExitCode}, and did not draw with {way}");
                    }
                })
                { Timeout = TimeSpan.FromHours(1) };
                // The loader looks for layers only where VK_LAYER_PATH says, so an empty directory hides those of the machine
                yield return new Test("backend.gpu-validation-missing." + host.Name, Labels, async run =>
                {
                    var empty = Directory.CreateDirectory(Path.Combine(run.Temp, "empty")).FullName;
                    var output = await host.Play(run, "TestBindingsDigest", ["--gpu-validation", "--", "mode=new"], vulkan, new Dictionary<string, string?> { ["VK_LAYER_PATH"] = empty });
                    run.Check(output.ExitCode == 1 && output.Text.Contains("lub: --gpu-validation needs the validation layer of Vulkan (VK_LAYER_KHRONOS_validation), which is not installed", StringComparison.Ordinal),
                        $"exited with {output.ExitCode}, and not for the layer that is not there");
                    // SDL has checks of its own, so it goes on without the layer
                    if (site.Pair("sdlgpu") is not { } sdlgpu) return;
                    output = await host.Play(run, "TestBindingsDigest", ["--gpu-validation", "--", "mode=new"], sdlgpu, new Dictionary<string, string?> { ["VK_LAYER_PATH"] = empty });
                    run.Check(output.Ok && output.Text.Contains("Validation layers not found, continuing without validation", StringComparison.Ordinal), $"exited with {output.ExitCode}; expected SDL to go on without the layer");
                })
                { Timeout = TimeSpan.FromHours(1) };
            }
            // The layer of Vulkan is a package of its own, and the test is declared only where it is. That of D3D12 comes with the build of lub.
            // A layer makes drawing slower, so a run that does not ask for it goes without, though the machine has it. Which layers go in, the loader of Vulkan says itself (VK_LOADER_DEBUG)
            const string Loaded = "Insert instance layer \"VK_LAYER_KHRONOS_validation\"";
            foreach (var (backend, lines) in new[]
            {
                ("vulkan", new[] { Loaded, "vk: validation layer enabled" }), ("sdlgpu", [Loaded, "Validation layers enabled"]), ("d3d12", ["d3d12: debug layer messages: on"]),
            })
            {
                if (site.Pair(backend) is not { } validated || (backend != "d3d12" && !site.ValidationLayer)) continue;
                yield return new Test($"backend.gpu-validation.{backend}.{host.Name}", Labels, async run =>
                {
                    foreach (var (option, asked) in new[] { (Array.Empty<string>(), false), (["--gpu-validation"], true) })
                    {
                        var output = await host.Play(run, "TestBindingsDigest", [.. option, "--", "mode=new"], validated, new Dictionary<string, string?> { ["VK_LOADER_DEBUG"] = "layer" });
                        run.Check(output.Ok, $"exited with {output.ExitCode}");
                        foreach (var line in lines)
                            run.Check(output.Text.Contains(line, StringComparison.Ordinal) == asked, $"the line `{line}` is {(asked ? "not there with" : "there without")} --gpu-validation");
                    }
                })
                { Timeout = TimeSpan.FromHours(1) };
            }
        }
    }

    private static async Task Draws(Run run, string pair, string adapter)
    {
        var png = Path.Combine(run.Temp, "capture.png");
        var output = await CsRuntime.OnVm(run, "TestIndexedDraw", pair, ["--capture", png, "--capture-frame", "3", "--fixed-dt", CsRuntime.FixedDt]);
        run.Check(output.Text.Contains(adapter, StringComparison.Ordinal), $"expected `{adapter}` in the output");
        run.Check(File.Exists(png), "no capture was written");
    }

    /// <summary>The run exited with 0, drew with the backend of the pair, and wrote the capture.</summary>
    private static void DrewWith(Run run, Output output, string pair, string png)
    {
        run.Check(output.Ok, $"exited with {output.ExitCode}");
        run.Check(output.Text.Contains("backend selected: " + Site.BackendOf(pair), StringComparison.Ordinal), $"expected {Site.BackendOf(pair)} to draw");
        run.Check(File.Exists(png), "no capture was written");
    }

    /// <summary>Copies lub into dir with the libraries it loads from next to itself (on Windows), as a player shipped with an export snapshot, and returns the copy.</summary>
    private static async Task<string> CopyPlayer(Run run, string dir)
    {
        var site = run.Site;
        var player = Path.Combine(dir, Path.GetFileName(site.Lub));
        await run.CopyProgram(site.Lub, player);
        if (site.Windows)
        {
            foreach (var dll in Directory.GetFiles(site.Build, "*.dll")) File.Copy(dll, Path.Combine(dir, Path.GetFileName(dll)));
            Directory.CreateDirectory(Path.Combine(dir, "D3D12"));
            foreach (var dll in Directory.GetFiles(Path.Combine(site.Build, "D3D12"), "*.dll")) File.Copy(dll, Path.Combine(dir, "D3D12", Path.GetFileName(dll)));
        }
        return player;
    }

    /// <summary>Every host (the tcs VM player, .NET execution, a tcs C game) stops at startup, with exit code 1 and the same line that says why, for an option without its value, a number that the option does not take,
    /// an option it does not know, two that do not go together, one that the backend cannot do, and a --backend given twice, rather than choosing one of the two.
    /// A value that starts with '-' is missing too: a script whose variable is unset leaves the next option where the value goes (`--backend $B --headless`).
    /// program is what the host needs before the options to find the tests of tests/cs. A host that is one game takes no option that names or makes another program.</summary>
    private static async Task BadArgs(Run run, string exe, string[] program, bool isOneGame)
    {
        const string Needs = "lub: --backend needs <backend>[:<device>]";
        // Without the wrong option this is a game that ends by itself
        string[] args = [.. program, "--entry", "TestBitMask", "--headless"];
        var cases = new List<(string[] Args, string Error)>
        {
            ([.. args, "--backend"], Needs),
            ([.. args, "--backend", ""], Needs),
            ([.. args, "--backend", "-o"], Needs),
            ([.. args, "--backend", "nosuch", "--backend", run.Site.Backend], "lub: --backend is given twice"),
            ([.. args, "--window"], "lub: --window and --headless are opposites; give one"),
            ([.. args, "--control", "--capture", "x.png"], "lub: under --control the command run captures, not --capture"),
            ([.. args, "--control", "--digest-trace"], "lub: --digest-trace writes to stdout, where --control answers"),
            ([.. args, "--virtual", "--digest-trace"], "lub: --digest-trace writes to stdout, where --control answers"),
            ([.. args, "--nosuch"], "lub: unknown argument --nosuch"),
        };
        // What only some backends can do. The game may choose the backend in Init, so lub knows it only after that
        foreach (var other in (string[])["metal", "webgpu"])
            cases.Add(([.. args, "--backend", other, "--gpu-validation"], $"lub: --gpu-validation needs the backend vulkan, openxr, d3d12 or sdlgpu, not {other}"));
        foreach (var other in (string[])["sdlgpu", "metal", "webgpu", "d3d12"])
            cases.Add(([.. args, "--backend", other, "--vulkan-render-pass"], $"lub: --vulkan-render-pass needs the backend vulkan or openxr, not {other}"));
        // Before args, where lub looks for the entry after the option
        foreach (var (option, what) in new[]
        {
            ("--entry", "CLASS"), ("--backend", "<backend>[:<device>]"), ("--fixed-dt", "S"), ("--capture", "PNG"), ("--capture-frame", "N"), ("--mount", "PREFIX=DIR"), ("--state-dir", "DIR"),
            ("--extension", "LIB"), ("--profile", "N"), ("--gpu-stats", "N"), ("--exit-file", "FILE"),
        })
            cases.Add(([option, "--digest", .. args], $"lub: {option} needs {what}"));
        foreach (var bad in (string[])["0", "0.3", "0.1s", "x"]) cases.Add(([.. args, "--fixed-dt", bad], $"lub: --fixed-dt needs 0 < S <= 0.25, not {bad}"));
        foreach (var option in (string[])["--capture-frame", "--profile", "--gpu-stats"])
            foreach (var bad in (string[])["0", "3x", "x"]) cases.Add(([.. args, option, bad], $"lub: {option} needs N > 0, not {bad}"));
        if (isOneGame)
            foreach (var other in (string[][])[["Other.csproj"], ["--extension", "x.so"], ["-o", "x"]]) cases.Add(([.. args, .. other], "lub: this is one game: it takes neither a project nor -o and --extension"));
        foreach (var (bad, error) in cases)
        {
            var output = await run.Exec(exe, bad, cwd: run.Temp, timeout: TimeSpan.FromMinutes(10));
            var shown = string.Join(" ", bad.Select(a => a.Length == 0 ? "''" : a));
            run.Check(output.ExitCode == 1, $"{shown}: exited with {output.ExitCode}, not 1");
            // On macOS the time and the process are in front of what lub logs
            run.Check(output.Text.Split('\n').Any(line => line.TrimEnd('\r').EndsWith(error, StringComparison.Ordinal)), $"{shown}: expected the line `{error}`");
        }
    }

    /// <summary>What follows "--" reaches the game as App.Args as it is, an empty one and one that looks like an option of lub included, and lub does not read it
    /// (the --headless and --backend of Headless go before the "--"). args start TestArgs of tests/cs.</summary>
    private static async Task AppArgs(Run run, string exe, string[] args)
    {
        var output = await run.Headless(exe, [.. args, "--", "one", "two words", "", "--window"]);
        run.Check(output.Ok, $"exited with {output.ExitCode}");
        run.Check(output.Stdout.Contains("args: [one] [two words] [] [--window]\n", StringComparison.Ordinal), "the game did not get its arguments as given");
        var none = await run.Headless(exe, args);
        run.Check(none.Ok && none.Stdout.Contains("args:\n", StringComparison.Ordinal), "a game run without \"--\" got arguments");
    }

    /// <summary>--entry names the class with its namespace, or without where only one is called so (tests/cs/NamedNorth.cs, NamedSouth.cs). A class that has no namespace comes first.</summary>
    private static async Task Entries(Run run, string exe, string[] args)
    {
        foreach (var (entry, game) in new[]
        {
            ("North.TestNamed", "North.TestNamed"), ("South.TestNamed", "South.TestNamed"), ("TestNamedAlone", "South.TestNamedAlone"),
            ("South.TestArgs", "South.TestArgs"), ("TestArgs", null),
        })
            await Runs(run, exe, [.. args, "--entry", entry], game);
        foreach (var (entry, error, isAny) in new[]
        {
            ("TestNamed", "there are several classes TestNamed : IGame, and --entry says which one to run: ", false),
            ("West.TestNamed", "there is no class West.TestNamed : IGame. The games of the program: ", true),
            ("Named", "there is no class Named : IGame. The games of the program: ", true),
            ("testnamedalone", "there is no class testnamedalone : IGame. The games of the program: ", true),
        })
        {
            var output = await run.Headless(exe, [.. args, "--entry", entry]);
            var line = output.Text.Split('\n').FirstOrDefault(line => line.Contains(error, StringComparison.Ordinal)) ?? "";
            run.Check(output.ExitCode == 1 && line != "", $"--entry {entry}: expected exit code 1 and `{error}`, got {output.ExitCode}");
            var named = line[(line.IndexOf(error, StringComparison.Ordinal) + error.Length)..].Split(", ");
            run.Check(named.Contains("North.TestNamed") && named.Contains("South.TestNamed") && named.Contains("TestArgs") == isAny, $"--entry {entry}: the error names {named.Length} classes");
        }
    }

    /// <summary>The class of NamedNorth.cs or NamedSouth.cs says that it is the one, or with null none of them does.</summary>
    private static async Task Runs(Run run, string exe, string[] args, string? game)
    {
        var output = await run.Headless(exe, args);
        var named = output.Stdout.Split('\n').Where(line => line.StartsWith("named: ", StringComparison.Ordinal)).ToList();
        run.Check(output.Ok && named.SequenceEqual(game == null ? [] : ["named: " + game]), $"{string.Join(" ", args)}: exited with {output.ExitCode}, and {string.Join(", ", named)} runs, not {game}");
    }

    /// <summary>lub refuses each value at startup: it exits with 1 and an error that names the device, and starts no backend.</summary>
    private static async Task Refused(Run run, string[] values, string reason, IDictionary<string, string?>? env = null)
    {
        await Prepare.Lub(run);
        await Prepare.CsTests(run);
        foreach (var value in values)
        {
            var output = await run.Headless(run.Site.Lub, [Prepare.AllTcsb(run.Site), "--entry", "TestIndexedDraw"], value, env);
            var device = value[(value.IndexOf(':') + 1)..];
            run.Check(output.ExitCode == 1, $"--backend {value}: lub exited with {output.ExitCode}, not 1");
            run.Check(output.Text.Contains($"'{device}'", StringComparison.Ordinal) && output.Text.Contains(reason, StringComparison.Ordinal),
                $"--backend {value}: expected an error that names '{device}' and says `{reason}`");
            run.Check(!output.Text.Contains("backend selected", StringComparison.Ordinal), $"--backend {value}: a backend started");
        }
    }
}
