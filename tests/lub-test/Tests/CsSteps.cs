namespace LubTest.Tests;

/// <summary>Tests of tests/cs that take more than one run, or particular launch arguments or environment.</summary>
public static class CsSteps
{
    public static IEnumerable<Test> All(Site site)
    {
        var list = new CsList(site);
        // .NET execution and the C of tcs share the C runtime with the tcs VM player, so they are run on one OS
        string[] runners = site.Linux ? ["vm", "dotnet", "c"] : ["vm"];

        foreach (var runner in runners)
        {
            foreach (var dt in new[] { "0.0125", CsRuntime.FixedDt })
                yield return new Test($"cs.TestFixedDt.{dt}.{runner}", ["cs", "cs-steps"], run => CsRuntime.On(run, runner, "TestFixedDt", ["--fixed-dt", dt]));
        }

        // The backend reuses the binds of the previous draw; each draw must still render with its own state.
        // The frame in which a readback arrives is the same on every backend, and without --readback-fixed-latency it does not wait for the GPU.
        // sdlgpu is covered by the runtime tests, so these run on the backend the OS has besides it
        // (they are left out when the pairs given to the runner have none)
        if ((site.Linux ? site.Pair("vulkan") : site.Backend) is { } direct)
        {
            string directName = Site.BackendOf(direct);
            yield return new Test($"cs.TestDrawStateReuse.{directName}", ["cs", "cs-steps", directName], run => CsRuntime.OnVm(run, "TestDrawStateReuse", direct, list.Args));
            foreach (var entry in new[] { "TestReadbackFixedLatency", "TestReadbackNoWait" })
                yield return new Test($"cs.{entry}.{directName}.nowait", ["cs", "cs-steps", directName], run => CsRuntime.OnVm(run, entry, direct, []));
        }
        // The game sends the same amounts with Gfx.FrameData in every frame. After the first frames a backend has the buffers for them, and makes no more
        foreach (var pair in site.Backends)
        {
            string name = Site.BackendOf(pair);
            yield return new Test($"cs.TestFrameRangeReuse.buffers.{name}", ["cs", "cs-steps", name], async run =>
            {
                var output = await CsRuntime.OnVm(run, "TestFrameRangeReuse", pair, [.. list.Args, "--gpu-stats", "10"]);
                var made = System.Text.RegularExpressions.Regex.Matches(output.Text, @"label=frame frame=(\d+) .*?buffers_created=(\d+)");
                run.Check(made.Count >= 3, $"lub printed {made.Count} lines of GPU statistics for the frames");
                if (made.Count < 3) return;
                var (before, after) = (made[^2].Groups, made[^1].Groups);
                run.Check(before[2].Value == after[2].Value, $"{before[2].Value} buffers were made until frame {before[1].Value}, and {after[2].Value} until frame {after[1].Value}");
            });
        }
        // A fragment shader writes to a storage texture, which sdlgpu cannot do, so this runs on vulkan only
        if (site.Linux && site.Pair("vulkan") is { } vulkan)
        {
            yield return new Test("cs.TestUnboundStorage.vulkan", ["cs", "cs-steps", "vulkan"], run => CsRuntime.OnVm(run, "TestUnboundStorage", vulkan, list.Args));
            // The game holds more buffers and textures than the memory allocations a device promises (4096), and makes half of them new again and again.
            // The backend gives them parts of large allocations, so it asks the driver only a few times in the whole run
            yield return new Test("cs.TestManyResources.memory", ["cs", "cs-steps", "vulkan"], async run =>
            {
                var output = await CsRuntime.OnVm(run, "TestManyResources", vulkan, [.. list.Args, "--gpu-stats", "300"]);
                var created = System.Text.RegularExpressions.Regex.Match(output.Text, @"label=shutdown .*memory_created=(\d+)");
                run.Check(created.Success, "lub printed no GPU statistics at shutdown");
                run.Check(int.Parse(created.Groups[1].Value) is > 0 and < 100, $"the driver was asked for memory {created.Groups[1].Value} times");
            });
            // While lub watches the files of a game, its pipelines are linked from parts. A game that is only played gets each of them whole, and draws the same.
            // There is a part for whatever is different between the draws of the test, also where no picture shows it: 4 inputs (how the corners are joined),
            // the vertex shader with 3 kinds of culling, the fragment shaders with 3 and 1 kinds of depth, and 8 outputs (6 for the formats of the targets and of
            // the depth, 2 more for the other blends).
            yield return new Test("cs.TestDrawStates.parts", ["cs", "cs-steps", "vulkan"], async run =>
            {
                string[] args = [.. list.Args, "--gpu-stats", "300"];
                int Parts(Output output)
                {
                    var created = System.Text.RegularExpressions.Regex.Match(output.Text, @"label=shutdown .*pipeline_parts_created=(\d+)");
                    run.Check(created.Success, "lub printed no count of the parts of pipelines at shutdown");
                    return int.Parse(created.Groups[1].Value);
                }
                int parts = Parts(await CsRuntime.OnVm(run, "TestDrawStates", vulkan, args));
                run.Check(parts == 19, $"the project was played with {parts} parts of pipelines, not 19");
                // A device without dynamic rendering draws with VkRenderPass, and there is no part for that. --vulkan-render-pass draws that way on any device
                run.Check(Parts(await CsRuntime.OnVm(run, "TestDrawStates", vulkan, [.. args, "--vulkan-render-pass"])) == 0, "a VkRenderPass was drawn with parts of pipelines");
                run.Check(Parts(await CsRuntime.OnVm(run, "TestDrawStates", vulkan, [.. args, "--entry", "TestDrawStates"], module: Prepare.AllTcsb(site))) == 0, "the packed game was played with parts of pipelines");
                run.Check(Parts(await CsRuntime.OnC(run, "TestDrawStates", args, pair: vulkan)) == 0, "the game in C was played with parts of pipelines");
                run.Check(Parts(await CsRuntime.OnDotnet(run, "TestDrawStates", args, pair: vulkan)) == 0, "the game on .NET was played with parts of pipelines");
            });
        }

        if (site.Linux)
        {
            foreach (var runner in runners)
            {
                // save/<name>/ goes into save/<name>/ of the state directory. The user's data directory ($XDG_DATA_HOME, where it goes without one) points into the test's own,
                // so a failure cannot write into the user's data
                yield return new Test($"cs.TestSaveDir.{runner}", ["cs", "cs-steps"], async run =>
                {
                    var state = Path.Combine(run.Temp, "state");
                    var data = Path.Combine(run.Temp, "data");
                    Directory.CreateDirectory(data);
                    await CsRuntime.On(run, runner, "TestSaveDir", [.. list.Args, "--state-dir", state], new Dictionary<string, string?> { ["XDG_DATA_HOME"] = data });
                    var saved = Path.Combine(state, "save", "lub-test", "scores.txt");
                    run.Check(File.Exists(saved) && File.ReadAllText(saved).Trim() == "saved", "expected 'saved' in " + saved);
                    run.Check(Directory.GetFileSystemEntries(data).Length == 0, "the run wrote into the user's data directory " + data);
                });
                // The test checks the capture PNG in its last frame, with and without loading it back. It reads the capture through the mount out
                foreach (var word in new[] { "load", "no-load" })
                {
                    yield return new Test($"cs.TestReadbackCapture.{word}.{runner}", ["cs", "cs-steps"], run =>
                        CsRuntime.On(run, runner, "TestReadbackCapture", [.. list.Args, "--capture", Path.Combine(run.Temp, "capture.png"), "--capture-frame", "5",
                            "--fixed-dt", CsRuntime.FixedDt, "--mount", "out=" + run.Temp, "--", "out=out/capture.png", word]));
                }
            }
            // Blend is a value: the per-frame digests (which include the Blend of the draws) are the same however the program runs
            yield return new Test("cs.TestBlendValue.digest", ["cs", "cs-steps"], async run =>
            {
                string[] args = [.. list.Args, "--fixed-dt", CsRuntime.FixedDt, "--digest"];
                var vm = await CsRuntime.On(run, "vm", "TestBlendValue", args);
                foreach (var other in runners.Skip(1)) SameDigests(run, "vm", vm, other, await CsRuntime.On(run, other, "TestBlendValue", args));
            });
            // Bindings made new every frame, reused, and cleared and refilled make the same C API calls, however the program runs
            yield return new Test("cs.TestBindingsDigest", ["cs", "cs-steps"], async run =>
            {
                Output? first = null;
                foreach (var runner in runners)
                {
                    foreach (var mode in new[] { "new", "reuse", "clear" })
                    {
                        var output = await CsRuntime.On(run, runner, "TestBindingsDigest", ["--fixed-dt", CsRuntime.FixedDt, "--digest", "--", "mode=" + mode]);
                        first ??= output;
                        SameDigests(run, "vm new", first, runner + " " + mode, output);
                    }
                }
            });
        }

        // `lub export` uses neither the GPU nor a display: it compiles the shaders of the game for the players of the target, puts them in cache/shader/ of the snapshot, and copies the files.
        // The player started inside the snapshot draws the same picture as the one run from the repository
        if (!site.Mac)
        {
            foreach (var entry in new[] { "TestVertexPull", "TestDepthSample" })
            {
                yield return new Test($"cs.export.{entry}", ["cs", "cs-steps", "export"], async run =>
                {
                    await Prepare.Lub(run);
                    var snapshot = Path.Combine(run.Temp, "snapshot");
                    await run.Must(site.Lub, ["export", site.Os, Prepare.CsProject(site, entry), "-o", snapshot],
                        new Dictionary<string, string?> { ["DISPLAY"] = null, ["WAYLAND_DISPLAY"] = null });
                    string[] capture = ["--capture-frame", "5", "--fixed-dt", CsRuntime.FixedDt];
                    var fromRepo = Path.Combine(run.Temp, "repo.png");
                    var fromSnapshot = Path.Combine(run.Temp, "snapshot.png");
                    await CsRuntime.OnVm(run, entry, site.Backend, ["--capture", fromRepo, .. capture]);
                    await CsRuntime.OnVm(run, entry, site.Backend, ["--capture", fromSnapshot, .. capture], cwd: snapshot, module: entry + ".tcsb");
                    run.Check(File.ReadAllBytes(fromRepo).AsSpan().SequenceEqual(File.ReadAllBytes(fromSnapshot)), "the snapshot draws a different picture");
                    if (site.Windows)
                    {
                        // Windows compiles every shader for two targets: d3d12 (DXIL) and vulkan / sdlgpu (SPIR-V)
                        int shaders = entry == "TestVertexPull" ? 1 : 2;
                        int files = Directory.GetFiles(Path.Combine(snapshot, "cache", "shader")).Length;
                        run.Check(files == shaders * 2, $"expected {shaders * 2} files in cache/shader, got {files}");
                    }
                });
            }
        }
    }

    /// <summary>The shader cache on macOS: `lub export macos` fills the cache of a snapshot, and a player without Slang (what an iOS app is) run in the snapshot
    /// renders the same frame as the player with Slang run from the repository, and names the key when a shader is missing.</summary>
    public static IEnumerable<Test> ShaderCache(Site site)
    {
        if (!site.Mac) yield break;
        string[] capture = ["--capture-frame", "30", "--fixed-dt", CsRuntime.FixedDt];
        string playerBuild = site.Path_("build-mac-player");
        string player = Path.Combine(playerBuild, "lub");
        Task Player(Run run) => site.Need("player-without-slang", () => Prepare.BuildLub(run, playerBuild, "-DLUB_NO_SLANG=ON"));
        async Task<string> Export(Run run, string entry)
        {
            await Prepare.Lub(run);
            var snapshot = Path.Combine(run.Temp, "snapshot-" + entry + "-" + Directory.GetDirectories(run.Temp).Length);
            await run.Must(site.Lub, ["export", "macos", Prepare.CsProject(site, entry), "-o", snapshot]);
            return snapshot;
        }
        // One test, so that only one share of the tests builds the second player
        yield return new Test("cs.shader-cache", ["cs", "export"], async run =>
        {
            await Player(run);
            foreach (var entry in new[] { "TestVertexPull", "TestDepthSample" })
            {
                var snapshot = await Export(run, entry);
                var withSlang = Path.Combine(run.Temp, entry + "-slang.png");
                var fromCache = Path.Combine(run.Temp, entry + "-cache.png");
                await CsRuntime.OnVm(run, entry, "metal", ["--capture", withSlang, .. capture]);
                var cached = await run.Headless(player, [entry + ".tcsb", "--capture", fromCache, .. capture], "metal", cwd: snapshot);
                run.Check(cached.Ok, "the player without Slang exited with " + cached.ExitCode);
                run.Check(File.ReadAllBytes(withSlang).AsSpan().SequenceEqual(File.ReadAllBytes(fromCache)), entry + ": the player without Slang draws a different picture");
            }
            var missing = await Export(run, "TestVertexPull");
            Directory.Delete(Path.Combine(missing, "cache"), true);
            var output = await run.Headless(player, ["TestVertexPull.tcsb", "--capture", Path.Combine(run.Temp, "miss.png"), "--capture-frame", "2", "--fixed-dt", CsRuntime.FixedDt],
                "metal", cwd: missing);
            run.Check(output.Text.Contains("this player has no shader compiler", StringComparison.Ordinal), "expected a shader cache miss error");
        })
        { Timeout = TimeSpan.FromHours(1) };
    }

    /// <summary>The `digest ` lines of two runs must be the same, and there must be some.</summary>
    public static void SameDigests(Run run, string nameA, Output a, string nameB, Output b)
    {
        static string[] Digests(Output o) => [.. o.Text.Split('\n').Where(l => l.StartsWith("digest ", StringComparison.Ordinal))];
        var da = Digests(a);
        var db = Digests(b);
        run.Check(da.Length > 0, nameA + " printed no digest");
        run.Check(da.SequenceEqual(db), $"the digests of {nameA} ({da.Length} frames) and {nameB} ({db.Length} frames) differ");
    }
}
