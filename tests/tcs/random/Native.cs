using System.Diagnostics;
using System.Text;

namespace RandomTests;

// The programs under the C of the runtime: on the VM, and as C. `out` keeps what is built of it from one run to the next.
sealed class Native(string root, string @out)
{
    sealed record Variant(string Compiler, string Flags);

    const string Checks = "-g -fsanitize=address,undefined -fno-sanitize-recover=all";

    static readonly Dictionary<string, Variant> Variants = new()
    {
        ["vm"] = new("gcc", "-O2"),
        ["vm-check"] = new("gcc", $"-O1 {Checks}"),
        ["gcc-O0"] = new("gcc", "-O0"),
        ["gcc"] = new("gcc", "-O2"),
        ["gcc-O3"] = new("gcc", "-O3"),
        ["clang"] = new("clang", "-O2"),
        // What the optimizers make of the C is seen above, and without them this takes a small part of the time.
        ["gcc-check"] = new("gcc", $"-O0 {Checks}"),
        ["clang-check"] = new("clang", $"-O0 {Checks}"),
    };

    public static IEnumerable<string> Names => Variants.Keys;
    public static bool IsVm(string variant) => variant.StartsWith("vm");

    string Src => $"{root}/src";
    string Folder(string variant) => $"{@out}/{variant}";

    // Compiles what all programs share.
    public void Build(IEnumerable<string> variants)
    {
        string[] runtime = [.. new[] { "", "/fmt", "/math", "/utf8" }.SelectMany(folder => Directory.GetFiles($"{Src}/tcs-runtime{folder}", "*.c"))];
        var newest = new[] { $"{Src}/tcs-runtime", $"{Src}/tcs-vm", $"{root}/tests/tcs/random" }
            .SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)).Where(path => Path.GetExtension(path) is ".c" or ".h" or ".cmake").Max(File.GetLastWriteTimeUtc);
        List<Action> work = [];
        foreach (var variant in variants)
        {
            var folder = Folder(variant);
            Directory.CreateDirectory(folder);
            void Object(string source, string more)
            {
                var into = $"{folder}/{Path.GetFileNameWithoutExtension(source)}.o";
                if (!File.Exists(into) || File.GetLastWriteTimeUtc(into) < newest) work.Add(() => Compile(variant, $"{more} -c -o {into} {source}"));
            }
            foreach (var source in runtime) Object(source, "");
            if (!IsVm(variant))
            {
                Object($"{root}/tests/tcs/random/random.c", "");
                continue;
            }
            Must("cmake", $"-DSYSTEM={Src}/tcs-system -DOUT={folder}/vm_library.c -P {Src}/tcs-vm/library.cmake");
            // Its warnings are looked at where it is built.
            const string OfVm = "-std=gnu17 -fno-strict-aliasing -w";
            foreach (var source in Directory.GetFiles($"{Src}/tcs-vm", "vm_*.c").Append($"{folder}/vm_library.c")) Object(source, $"{OfVm} -I {Src}/tcs-vm");
            Object($"{root}/tests/tcs/random/random.c", $"-DHOST_VM -I {Src}/tcs-vm");
        }
        Parallel.ForEach(work, new ParallelOptions { MaxDegreeOfParallelism = Program.Threads }, one => one());
        foreach (var variant in variants.Where(IsVm)) Compile(variant, $"-o {Folder(variant)}/random {string.Join(" ", Directory.GetFiles(Folder(variant), "*.o"))} -lm");
    }

    // A warning is a mistake too: the C is meant to give none.
    string Always(string variant) => $"-std=gnu17 -Wall -Wextra -Werror -ffp-contract=off -I {Src}/tcs-runtime {Variants[variant].Flags}";

    void Compile(string variant, string arguments) => Must(Variants[variant].Compiler, $"{Always(variant)} {arguments}");

    static void Must(string program, string arguments)
    {
        var (end, _, errors) = Start(program, arguments);
        if (end != 0) throw new InvalidOperationException($"{program} {arguments}\n{errors}");
    }

    static (int End, byte[] Output, string Errors) Start(string program, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var errors = process.StandardError.ReadToEndAsync();
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        return (process.ExitCode, output.ToArray(), errors.Result);
    }

    // What each program of the module prints on the VM. A function that is watched is written without joining its steps.
    public Dictionary<string, string> RunVm(string variant, byte[] module, int frames, int seconds, bool isWatched)
    {
        var path = $"{@out}/{Guid.NewGuid():N}.tcsb";
        File.WriteAllBytes(path, module);
        var printed = Run($"{Folder(variant)}/random", $"{path} {frames} {seconds}{(isWatched ? " watched" : "")}");
        File.Delete(path);
        return printed;
    }

    // What each program prints as C, or the first mistake that the C compiler finds in all of it.
    public (Dictionary<string, string>? Printed, string Refused) RunC(string variant, string text, int frames, int seconds)
    {
        var path = $"{@out}/{Guid.NewGuid():N}";
        File.WriteAllText($"{path}.c", text);
        var objects = string.Join(" ", Directory.GetFiles(Folder(variant), "*.o"));
        try
        {
            var (end, _, errors) = Start(Variants[variant].Compiler, $"{Always(variant)} -std=c17 -o {path} {path}.c {objects} -lm");
            if (end == 0) return (Run(path, $"{frames} {seconds}"), "");
            const string Mark = "error: ";
            return (null, errors.Split('\n').FirstOrDefault(line => line.Contains(Mark)) is { } line ? line[(line.IndexOf(Mark) + Mark.Length)..] : errors);
        }
        finally
        {
            File.Delete(path);
            File.Delete($"{path}.c");
        }
    }

    static Dictionary<string, string> Run(string program, string arguments)
    {
        var (end, output, errors) = Start(program, arguments);
        if (end != 0) throw new InvalidOperationException($"{program} {arguments} ends with {end}\n{errors}");
        Dictionary<string, string> printed = [];
        foreach (var one in Encoding.UTF8.GetString(output).Split('\u0001').Skip(1))
        {
            var line = one.IndexOf('\n');
            printed[one[..line]] = one[(line + 1)..];
        }
        // A sanitizer says what it has found to the errors.
        if (errors != "")
            foreach (var name in printed.Keys.ToArray())
                if (printed[name].Contains("died: ")) printed[name] += string.Join("\n", errors.Split('\n').Where(line => line.Contains("ERROR") || line.Contains("runtime error")).Take(1)) + "\n";
        return printed;
    }
}
