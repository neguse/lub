using System.IO.Compression;
using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>Checks of the generated files, and of what a project outside of the repo takes from it.</summary>
public static class Tools
{
    public static IEnumerable<Test> All(Site site)
    {
        // The declarations of the engine (cs-lib/Lub.ref.cs) and the files generated from them agree. If they differ, regenerate with scripts/gen-api.sh
        yield return new Test("tools.gen-api", ["tools"], run => run.Script("scripts/gen-api.sh", ["--check"]));
        // A pack that lub carries has the files it is given, under their names from the directory, and nothing else that lies there
        yield return new Test("tools.pack", ["tools"], async run =>
        {
            var texts = new Dictionary<string, string> { ["One.cs"] = "class One;\n", ["sub/Two.cs"] = "" };
            foreach (var (name, text) in texts.Append(new("obj/Stray.cs", "class Stray;\n")))
            {
                var path = Path.Combine(run.Temp, "library", name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }
            await run.Must("cmake", ["-DFILES=library/One.cs;library/sub/Two.cs", "-DFROM=library", "-DNAME=packed", "-DWORK=work", "-DOUT=pack.c",
                "-P", site.Path_("cmake", "Pack.cmake")], cwd: run.Temp);
            var bytes = Regex.Matches(File.ReadAllText(Path.Combine(run.Temp, "pack.c")), "0x([0-9a-f]{2}),").Select(match => Convert.ToByte(match.Groups[1].Value, 16));
            using var pack = new ZipArchive(new MemoryStream([.. bytes]));
            var names = string.Join(" ", pack.Entries.Select(entry => entry.FullName));
            run.Check(names == "One.cs sub/Two.cs", $"the pack has: {names}");
            foreach (var (name, text) in texts)
                run.Check(new StreamReader(pack.GetEntry(name)!.Open()).ReadToEnd() == text, $"{name} has another text in the pack");
        });
        // An outside project builds its own players with find_package(lub), one in C and one in C++, and they play a game whose C and C++ is part of them
        yield return new Test("tools.cmake-player", ["tools"], async run =>
        {
            await Prepare.Target(run, "all");
            var build = Path.Combine(run.Temp, "player");
            await run.Must("cmake", ["-S", "tests/cmake/player", "-B", build, "-G", "Ninja", "-Dlub_DIR=" + site.Build], timeout: TimeSpan.FromMinutes(20));
            await run.Must("cmake", ["--build", build], timeout: TimeSpan.FromMinutes(30));
            foreach (var player in new[] { "export_player", "export_player_cpp" })
                await VmProjects.Play(run, Path.Combine(build, player), site.Path_("tests", "vm", "extension"), "ext.c", "cpp.cpp");
        });
    }
}
