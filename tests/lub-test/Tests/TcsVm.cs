using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>The tests of the tcs VM (docs/tcs/vm-design.md §16): programs run on the VM (tcs vm, then tcsvm) and are compared with the expected stdout,
/// and C hosts that link the VM library check the host API, tracing, inspection, profiling and the mixing of C modules.</summary>
public static class TcsVm
{
    // Inputs that the C backend cannot run (only the expected stdout is checked).
    // OutCalls: tcs c does not handle the discarded out of `int.TryParse(s, out _)` (unbound IL variable: _)
    private static readonly string[] NoC = ["OutCalls"];

    public static IEnumerable<Test> All(Site site)
    {
        var dir = site.Path_("tests", "tcs-vm");
        foreach (var source in Directory.GetFiles(dir, "*.cs").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(source);
            yield return Program(name, [source], name, run => Task.FromResult(File.ReadAllText(Path.Combine(dir, "expected", name + ".txt"))));
        }
        // The VM binds the runtime operations a module calls by their number: it refuses a module whose hash of the table of operations is not its own
        yield return new Test("tcs.vm.runtime-table", ["tcs", "tcs-scripts"], async run =>
        {
            await Prepare.TcsVm(run);
            var module = Path.Combine(run.Temp, "Strings.tcsb");
            await run.MustTcs(["vm", "--entry", "Strings", Path.Combine(dir, "Strings.cs"), "-o", module]);
            var loaded = await run.Exec(Tcsvm(site), [module]);
            run.Check(loaded.Ok, "the module does not run: " + loaded.Text);
            var bytes = File.ReadAllBytes(module);
            // The header is the magic, the version, the hash of the instructions, and then the hash of the table of runtime operations
            bytes[12] ^= 1;
            var other = Path.Combine(run.Temp, "other.tcsb");
            File.WriteAllBytes(other, bytes);
            var refused = await run.Exec(Tcsvm(site), [other]);
            run.Check(!refused.Ok && refused.Text.Contains("runtime operation table mismatch"), "a module of another table of operations is not refused: " + refused.Text);
        });
        // host_test.c registers the surface of stub.cs as host functions and calls the entries of Game.
        // With the Reject.cs module, loading is rejected when the registration does not match the structs of the module
        yield return new Test("tcs.vm.host", ["tcs", "tcs-scripts"], async run =>
        {
            var host = Path.Combine(dir, "host");
            var exe = await HostProgram(run, Path.Combine(host, "host_test.c"), ["-std=c11", "-O1", "-g", "-ffp-contract=off"]);
            var module = Path.Combine(run.Temp, "host.tcsb");
            var reject = Path.Combine(run.Temp, "reject.tcsb");
            await run.MustTcs(["vm", "--ref", Path.Combine(host, "stub.cs"), "--export", "Game.*", Path.Combine(host, "Game.cs"), "-o", module]);
            await run.MustTcs(["vm", "--ref", Path.Combine(host, "stub.cs"), "--export", "Reject.*", Path.Combine(host, "Reject.cs"), "-o", reject]);
            foreach (var mode in new[] { Array.Empty<string>(), ["--gc-stress"] })
            {
                var output = await run.Must(exe, [module, reject, .. mode]);
                run.Check(output.Stdout == File.ReadAllText(Path.Combine(host, "expected.txt")), "stdout differs from host/expected.txt" + (mode.Length > 0 ? " under --gc-stress" : ""));
            }
        });
        // The (line, self) pairs of --trace, without the lines passed only with self being another object of the same type as the remembered one
        yield return Hosted("trace", ["vm", "--ref", "stub.cs", "--export", "Game.*", "--trace", "Game.cs", "Game.cs"], []);
        // More --trace value locations than 16 bits number: the module loads, and every location records its value, the ones past the 65536th too
        yield return new Test("tcs.vm.trace-many", ["tcs", "tcs-scripts"], async run =>
        {
            var exe = await HostProgram(run, Path.Combine(dir, "tracemany", "tracemany_test.c"), ["-std=c11", "-O1", "-g"]);
            // 66 functions of 1000 assignments, one a line: 66000 value locations, each assigned its own number
            var lines = new List<string> { "public static class Game", "{", "    static int x;" };
            var expected = new List<(int Line, int Value)>();
            for (int f = 0; f < 66; f++)
            {
                lines.Add($"    static void F{f}()");
                lines.Add("    {");
                for (int k = 0; k < 1000; k++)
                {
                    lines.Add($"        x = {f * 1000 + k};");
                    expected.Add((lines.Count, f * 1000 + k));
                }
                lines.Add("    }");
            }
            lines.Add("    public static void Main() { " + string.Concat(Enumerable.Range(0, 66).Select(f => $"F{f}(); ")) + "}");
            lines.Add("}");
            var source = Path.Combine(run.Temp, "Game.cs");
            File.WriteAllText(source, string.Join("\n", lines) + "\n");
            var module = Path.Combine(run.Temp, "tracemany.tcsb");
            await run.MustTcs(["vm", "--export", "Game.*", "--trace", source, source, "-o", module]);
            var output = await run.Must(exe, [module]);
            var shown = expected.Take(2).Concat(expected.TakeLast(2)).Select(e => $"{e.Line} x = {e.Value}\n");
            run.Check(output.Stdout == $"values {expected.Count}\n" + string.Concat(shown), "the recorded values differ:\n" + output.Text);
        });
        // Loading refuses a module with an error at every allocation that fails, and releases what it took (allocations fail through the linker's
        // --wrap, which is GNU ld's)
        if (site.Linux)
        {
            yield return new Test("tcs.vm.load-alloc-failure", ["tcs", "tcs-scripts"], async run =>
            {
                var exe = await HostProgram(run, Path.Combine(dir, "loadfail", "loadfail_test.c"),
                    ["-std=c11", "-O1", "-g", "-Wl,--wrap=malloc,--wrap=calloc,--wrap=realloc"]);
                var modules = new List<string>();
                foreach (var name in new[] { "Closures", "Collections", "Objects", "Strings" })
                {
                    // Traced, so that the --trace tables are loaded too
                    var source = Path.Combine(dir, name + ".cs");
                    var module = Path.Combine(run.Temp, name + ".tcsb");
                    await run.MustTcs(["vm", "--entry", name, "--trace", source, source, "-o", module]);
                    modules.Add(module);
                }
                var output = await run.Must(exe, modules.ToArray());
                run.Check(output.Stdout == string.Concat(modules.Select(m => Path.GetFileName(m) + ": refused at every failed allocation, then loaded\n")),
                    "loading did not refuse every failed allocation:\n" + output.Text);
            });
        }
        // Viewing part of a large array: tvm_inspect spends no effort on the elements outside the requested range
        yield return Hosted("inspect", ["vm", "--export", "Game.*", "Game.cs"], []);
        // The cost per line: the time and the allocations of the --trace lines and the GC pauses, as fixed values with the test clock
        yield return Hosted("profile", ["vm", "--ref", "stub.cs", "--export", "Game.*", "--trace", "Game.cs", "Game.cs", "Lib.cs"], ["-pthread"]);
        // Mixed mode (docs/tcs/object-model.md M-4): functions in the C made by tcs c --lib read and write VM objects
        yield return new Test("tcs.vm.mixed", ["tcs", "tcs-scripts"], async run =>
        {
            var mixed = Path.Combine(dir, "mixed");
            var c = Path.Combine(run.Temp, "mixed.c");
            var module = Path.Combine(run.Temp, "mixed.tcsb");
            await run.MustTcs(["c", "--lib", "-o", c, Path.Combine(mixed, "Mixed.cs")]);
            await run.MustTcs(["vm", "--export", "Game.*", Path.Combine(mixed, "Mixed.cs"), "-o", module]);
            var exe = await HostProgram(run, Path.Combine(mixed, "mixed_test.c"), ["-std=gnu11", "-O1", "-g", $"-DMIXED_C=\"{c}\""]);
            var output = await run.Must(exe, [module]);
            run.Check(output.Text == File.ReadAllText(Path.Combine(mixed, "expected.txt")), "the output differs from mixed/expected.txt");
        });
        // Mixing per module (docs/tcs/object-model.md §10): the editor is C from tcs c --lib --vm-host, and the content is reloaded in the VM.
        // The heap is shared: run normally, and with the GC stress of the C runtime (the nursery is filled with poison values and everything is collected every frame)
        yield return new Test("tcs.vm.modules", ["tcs", "tcs-scripts"], async run =>
        {
            var mods = Path.Combine(dir, "modules");
            var v1 = Path.Combine(run.Temp, "Content.cs");
            var v2 = Path.Combine(run.Temp, "Content2.cs");
            File.Copy(Path.Combine(mods, "ContentV1.cs.txt"), v1);
            File.Copy(Path.Combine(mods, "ContentV2.cs.txt"), v2);
            var editor = Path.Combine(run.Temp, "editor.c");
            var content = Path.Combine(run.Temp, "content1.tcsb");
            var batch = Path.Combine(run.Temp, "content2.batch");
            await run.MustTcs(["c", "--lib", "--vm-host", "-o", editor, Path.Combine(mods, "Editor.cs")]);
            await run.MustTcs(["vm", "--ref", Path.Combine(mods, "Editor.cs"), "--export", "Game.*", v1, "-o", content]);
            await run.MustTcs(["vm", "--ref", Path.Combine(mods, "Editor.cs"), "--export", "Game.*", "--reload-from", v1, "--batch", batch, v2, "-o", Path.Combine(run.Temp, "content2.tcsb")]);
            foreach (var stress in new[] { Array.Empty<string>(), ["-DTCS_GC_STRESS"] })
            {
                var exe = await HostProgram(run, Path.Combine(mods, "modules_test.c"), ["-std=gnu11", "-O1", "-g", .. stress, $"-DEDITOR_C=\"{editor}\""]);
                var output = await run.Must(exe, [content, batch]);
                run.Check(output.Text == File.ReadAllText(Path.Combine(mods, "expected.txt")), "the output differs from modules/expected.txt" + (stress.Length > 0 ? " under GC stress" : ""));
            }
        });
        yield return new Test("tcs.vm.fuzz-loader", ["tcs", "tcs-scripts", "fuzz"], FuzzLoader) { Timeout = TimeSpan.FromHours(6) };

        Test Program(string name, string[] sources, string entry, Func<Run, Task<string>> expected) =>
            new("tcs.vm." + name, ["tcs", "tcs-scripts"], async run => await RunProgram(run, name, sources, entry, await expected(run)));

        // A C host in tests/tcs-vm/<name>/<name>_test.c, the module made by the tcs arguments (files are in that directory), and expected.txt
        Test Hosted(string name, string[] tcs, string[] cflags) => new("tcs.vm." + name, ["tcs", "tcs-scripts"], async run =>
        {
            var d = Path.Combine(dir, name);
            var exe = await HostProgram(run, Path.Combine(d, name + "_test.c"), ["-std=c11", "-O1", "-g", "-ffp-contract=off", .. cflags]);
            var module = Path.Combine(run.Temp, name + ".tcsb");
            await run.MustTcs([.. tcs.Select(a => a.EndsWith(".cs", StringComparison.Ordinal) ? Path.Combine(d, a) : a), "-o", module]);
            var output = await run.Must(exe, [module]);
            run.Check(output.Text == File.ReadAllText(Path.Combine(d, "expected.txt")), "the output differs from " + name + "/expected.txt");
        });
    }

    private static string Tcsvm(Site site) => site.Path_("build-tcs-vm", site.Windows ? "tcsvm.exe" : "tcsvm");

    private static string Cc => Environment.GetEnvironmentVariable("CC") ?? "cc";

    /// <summary>A C program that links the tcs VM library.</summary>
    private static async Task<string> HostProgram(Run run, string source, string[] cflags)
    {
        var vm = await Prepare.TcsVm(run);
        var exe = Path.Combine(run.Temp, Path.GetFileNameWithoutExtension(source) + "-" + Directory.GetFiles(run.Temp).Length);
        string[] libs = cflags.Contains("-pthread") ? ["-lm", "-pthread"] : ["-lm"];
        await run.Must(Cc, [.. cflags.Where(f => f != "-pthread"), "-o", exe, source, .. vm, .. libs], timeout: TimeSpan.FromMinutes(20));
        return exe;
    }

    /// <summary>Runs a program on the VM. Its stdout is the expected text.
    /// Under GC stress (a collection at every allocation site) stdout and success are the same: a missing root shows up as a difference.
    /// A program named Fault* must fail, with a trace that names the C# file and line; the others must succeed.
    /// Where C can run the input (tcs c, then the C compiler), its stdout and success are the same as the VM's.</summary>
    private static async Task RunProgram(Run run, string name, string[] sources, string entry, string expected)
    {
        var site = run.Site;
        await Prepare.TcsVm(run);
        var module = Path.Combine(run.Temp, name + ".tcsb");
        await run.MustTcs(["vm", "--entry", entry, .. sources, "-o", module]);
        var vm = await run.Exec(Tcsvm(site), [module]);
        var stress = await run.Exec(Tcsvm(site), ["--gc-stress", module]);
        run.Check(vm.Stdout == stress.Stdout && vm.Ok == stress.Ok, "differs under --gc-stress");
        run.Check(vm.Stdout == expected, "stdout differs from the expected");
        bool fault = name.StartsWith("Fault", StringComparison.Ordinal);
        run.Check(vm.Ok != fault, "the VM exited with " + vm.ExitCode);
        if (!NoC.Contains(name))
        {
            var c = Path.Combine(run.Temp, name + ".c");
            var exe = Path.Combine(run.Temp, name + ".cbin");
            await run.MustTcs(["c", "--entry", entry, .. sources, "-o", c]);
            await run.Must(Cc, ["-O2", "-ffp-contract=off", "-fwrapv", "-fexcess-precision=standard", c, "-o", exe, "-lm"], timeout: TimeSpan.FromMinutes(20));
            var native = await run.Exec(exe, []);
            run.Check(native.Stdout == vm.Stdout && native.Ok == vm.Ok, $"C differs (exit vm={vm.ExitCode} c={native.ExitCode})");
        }
        if (fault) run.Check(Regex.IsMatch(vm.Text, $@"at {Regex.Escape(entry)}\.[A-Za-z<>0-9]*\([^)]*\) \({Regex.Escape(name)}\.cs:[0-9]*\)"), "no fault trace");
    }

    /// <summary>The robustness of loading (docs/tcs/vm-design.md §16): when a .tcsb is mutated, the loader and the verifier only return an error, or safely run
    /// instruction sequences that passed the checks. The VM built with ASan and UBSan must never crash.
    /// The seeds are the modules of the programs in tests/tcs-vm. An infinite loop is counted as a timeout (the checks do not guarantee termination).
    /// --fuzz-count and --fuzz-seed give the number of mutations (default 300) and the seed.</summary>
    private static async Task FuzzLoader(Run run)
    {
        var site = run.Site;
        var build = site.Path_("build-tcs-vm-asan");
        await site.Need("tcs-vm-asan", async () =>
        {
            await run.Must("cmake", ["-S", site.Path_("src", "tcs-vm"), "-B", build, "-DCMAKE_BUILD_TYPE=Debug",
                "-DCMAKE_C_FLAGS=-O1 -fsanitize=address,undefined -fno-sanitize-recover=all"], timeout: TimeSpan.FromMinutes(10));
            await run.Must("cmake", ["--build", build, "--target", "tcsvm", "--parallel"], timeout: TimeSpan.FromMinutes(20));
        });
        var vm = Path.Combine(build, "tcsvm");
        var seeds = new List<byte[]>();
        foreach (var source in Directory.GetFiles(site.Path_("tests", "tcs-vm"), "*.cs").Order(StringComparer.Ordinal))
        {
            var module = Path.Combine(run.Temp, Path.GetFileNameWithoutExtension(source) + ".tcsb");
            await run.MustTcs(["vm", "--entry", Path.GetFileNameWithoutExtension(source), source, "-o", module]);
            seeds.Add(File.ReadAllBytes(module));
        }
        int count = site.FuzzCount ?? 300;
        var random = new Random(site.FuzzSeed ?? 1);
        var mutated = Path.Combine(run.Temp, "m.tcsb");
        int ok = 0, fault = 0, loadError = 0, timeout = 0;
        var crashes = new List<string>();
        for (int i = 0; i < count; i++)
        {
            var data = (byte[])seeds[random.Next(seeds.Count)].Clone();
            if (random.NextDouble() < 0.1) data = data[..random.Next(data.Length)];
            else
            {
                int[] changes = [1, 1, 2, 4, 16];
                for (int k = changes[random.Next(changes.Length)]; k > 0; k--)
                {
                    int at = random.Next(data.Length);
                    data[at] = random.NextDouble() < 0.5 ? (byte)random.Next(256) : (byte)(data[at] ^ (1 << random.Next(8)));
                }
            }
            File.WriteAllBytes(mutated, data);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(vm, [mutated])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                await process.WaitForExitAsync();
                timeout++;
                continue;
            }
            await stdout;
            var error = await stderr;
            if (process.ExitCode == 0) ok++;
            else if (process.ExitCode == 1 && error.Contains("fault:", StringComparison.Ordinal)) fault++;
            else if (process.ExitCode == 1 && !error.Contains("Sanitizer", StringComparison.Ordinal) && !error.Contains("runtime error", StringComparison.Ordinal)) loadError++;
            else
            {
                var kept = Path.Combine(run.Temp, $"crash_{i}.tcsb");
                File.Copy(mutated, kept);
                crashes.Add($"{kept}: exit {process.ExitCode}: {error[..Math.Min(error.Length, 400)]}");
            }
        }
        run.Log($"mutations {count}: load error {loadError}, fault {fault}, ok {ok}, timeout {timeout}, crashes {crashes.Count}");
        foreach (var crash in crashes.Take(5)) run.Log(crash);
        run.Check(crashes.Count == 0, crashes.Count + " mutated modules crashed the VM");
    }
}
