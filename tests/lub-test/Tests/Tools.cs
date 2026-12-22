namespace LubTest.Tests;

/// <summary>Checks of the generated files, and of what a project outside of the repo takes from it.</summary>
public static class Tools
{
    public static IEnumerable<Test> All(Site site)
    {
        // The declarations of the engine (cs-lib/Lub.ref.cs) and the files generated from them agree. If they differ, regenerate with scripts/gen-api.sh
        yield return new Test("tools.gen-api", ["tools"], run => run.Script("scripts/gen-api.sh", ["--check"]));
        // An outside project builds its own player with find_package(lub)
        yield return new Test("tools.cmake-player", ["tools"], async run =>
        {
            await Prepare.Target(run, "all");
            var build = Path.Combine(run.Temp, "player");
            await run.Must("cmake", ["-S", "tests/cmake/player", "-B", build, "-G", "Ninja", "-Dlub_DIR=" + site.Build], timeout: TimeSpan.FromMinutes(20));
            await run.Must("cmake", ["--build", build], timeout: TimeSpan.FromMinutes(30));
        });
    }
}
