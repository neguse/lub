namespace LubTest.Tests;

/// <summary>The developer tools of the lub CLI: `lub check`.</summary>
public static class DevTools
{
    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("tools.lub-check", ["tools"], LubCheck);
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>`lub check &lt;entry&gt;` checks the C# without opening a window or running the game, and answers with the exit code.</summary>
    private static async Task LubCheck(Run run)
    {
        var site = run.Site;
        await Prepare.Lub(run);
        var env = new Dictionary<string, string?>();
        // It must work without a display
        env["DISPLAY"] = null;
        env["WAYLAND_DISPLAY"] = null;
        var work = run.Temp;
        Task<Output> Check(params string[] args) => run.Exec(site.Lub, ["check", .. args], env);

        // Passes because the inputs include the .cs in subdirectories, the cs-lib implementation (Lubx) and the stub (Lub)
        Write(Path.Combine(work, "good", "Good.csproj"), "");
        Write(Path.Combine(work, "good", "Good.cs"), """
            using Lub;
            using Lubx;

            public static class Good
            {
                public static void OnInit()
                {
                    App.Config(new ConfigOpts { Width = Helper.Size, Height = Helper.Size });
                }

                public static void OnFrame(float dt)
                {
                    Color c = Color.Rgb(1.0f, 1.0f, 1.0f);
                }
            }
            """);
        Write(Path.Combine(work, "good", "sub", "Helper.cs"), """
            public static class Helper
            {
                public const int Size = 64;
            }
            """);
        var good = await Check(Path.Combine(work, "good", "Good.csproj"));
        run.Check(good.Ok, "a valid entry was rejected");
        run.Check(!good.Text.Contains("backend selected", StringComparison.Ordinal), "the check started the game");
        run.Check(!Directory.Exists(Path.Combine(work, "good", ".lub")), "the check wrote a build output");

        // Sees the same inputs as lub <csproj>: the .cs of a Lub="Source" reference are inputs too, and *.ref.cs are declaration-only references (--ref)
        Write(Path.Combine(work, "shared", "Shared.csproj"), "");
        Write(Path.Combine(work, "shared", "Shared.cs"), """
            public static class Shared
            {
                public static int Twice(int v) { return v * 2; }
            }
            """);
        Write(Path.Combine(work, "uses", "Uses.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="../shared/Shared.csproj" Lub="Source" />
              </ItemGroup>
            </Project>
            """);
        Write(Path.Combine(work, "uses", "Native.ref.cs"), """
            public static class Native
            {
                public static int Get() { return 0; }
            }
            """);
        Write(Path.Combine(work, "uses", "Uses.cs"), """
            public static class Uses
            {
                public static void OnFrame(float dt)
                {
                    int v = Shared.Twice(Native.Get());
                }
            }
            """);
        var uses = await Check(Path.Combine(work, "uses", "Uses.csproj"));
        run.Check(uses.Ok, "an entry with a Lub=\"Source\" reference and a *.ref.cs was rejected");
        run.Check(!Directory.Exists(Path.Combine(work, "uses", ".lub")), "the check wrote a build output");

        Write(Path.Combine(work, "bad", "Bad.csproj"), "");
        Write(Path.Combine(work, "bad", "Bad.cs"), """
            public static class Bad
            {
                public static void OnFrame(float dt)
                {
                    NoSuchType.Call();
                }
            }
            """);
        var bad = await Check(Path.Combine(work, "bad", "Bad.csproj"));
        run.Check(bad.ExitCode == 1, "a broken entry should exit 1, got " + bad.ExitCode);
        run.Check(bad.Text.Split('\n').Any(l => l.Contains("Bad.cs", StringComparison.Ordinal) && l.Contains("NoSuchType", StringComparison.Ordinal)),
            "the diagnostic does not name the problem");

        var none = await Check();
        run.Check(none.ExitCode == 1, "no entry should exit 1, got " + none.ExitCode);
        run.Check(none.Text.Contains("usage: lub check", StringComparison.Ordinal), "no entry should print the usage");

        var missing = await Check(Path.Combine(work, "missing", "Missing.csproj"));
        run.Check(missing.ExitCode == 1, "a missing entry should exit 1, got " + missing.ExitCode);
    }
}
