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

        // Passes because the sources are those in the subdirectories too, and the libraries are there (Lub and Lubx)
        Write(Path.Combine(work, "good", "Good.csproj"), "");
        Write(Path.Combine(work, "good", "Good.cs"), """
            using Lub;
            using Lubx;

            class Good : IGame
            {
                Mat4 camera = Mat4.Identity;

                public void Init()
                {
                    App.Config(new ConfigOptions { Width = Helper.Size, Height = Helper.Size });
                }

                public void Frame(float dt)
                {
                    camera = Camera3d.Vp(new Camera3dOptions { Eye = Vec3.One, Target = Vec3.Zero });
                }
            }
            """);
        Write(Path.Combine(work, "good", "sub", "Helper.cs"), """
            static class Helper
            {
                public const int Size = 64;
            }
            """);
        var good = await Check(Path.Combine(work, "good", "Good.csproj"));
        run.Check(good.Ok, "a valid entry was rejected");
        run.Check(!good.Text.Contains("backend selected", StringComparison.Ordinal), "the check started the game");
        run.Check(Directory.GetFileSystemEntries(Path.Combine(work, "good")).Length == 3, "the check wrote into the project");

        // Sees the same sources as lub <csproj>: the .cs of a Lub="Source" reference are among them, and a *.ref.cs declares what C does, which the check does not need
        Write(Path.Combine(work, "shared", "Shared.csproj"), "");
        Write(Path.Combine(work, "shared", "Shared.cs"), """
            static class Shared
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
            static partial class Native
            {
                public static partial int Get();
            }
            """);
        Write(Path.Combine(work, "uses", "Uses.cs"), """
            using Lub;

            class Uses : IGame
            {
                int twice = 0;

                public void Init() { }

                public void Frame(float dt)
                {
                    twice = Shared.Twice(Native.Get());
                }
            }
            """);
        var uses = await Check(Path.Combine(work, "uses", "Uses.csproj"));
        run.Check(uses.Ok, "an entry with a Lub=\"Source\" reference and a *.ref.cs was rejected");

        Write(Path.Combine(work, "bad", "Bad.csproj"), "");
        Write(Path.Combine(work, "bad", "Bad.cs"), """
            using Lub;

            class Bad : IGame
            {
                public void Init() { }

                public void Frame(float dt)
                {
                    NoSuchType.Call();
                }
            }
            """);
        var bad = await Check(Path.Combine(work, "bad", "Bad.csproj"));
        run.Check(bad.ExitCode == 1, "a broken entry should exit 1, got " + bad.ExitCode);
        run.Check(bad.Text.Split('\n').Any(l => l.Contains("bad/Bad.cs(9,9): error: ", StringComparison.Ordinal) && l.Contains("NoSuchType", StringComparison.Ordinal)),
            "the error does not say where the problem is and what");

        var none = await Check();
        run.Check(none.ExitCode == 1, "no entry should exit 1, got " + none.ExitCode);
        run.Check(none.Text.Contains("usage: lub check", StringComparison.Ordinal), "no entry should print the usage");

        var missing = await Check(Path.Combine(work, "missing", "Missing.csproj"));
        run.Check(missing.ExitCode == 1, "a missing entry should exit 1, got " + missing.ExitCode);
    }
}
