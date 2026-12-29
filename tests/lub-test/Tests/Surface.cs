using System.Text.Json.Nodes;

namespace LubTest.Tests;

/// <summary>A phone takes the surface of the window away when the game goes to the background, and turns the pictures when it is held sideways: a game in a window
/// on a Vulkan layer that does the same (tests/c/surface_layer.c). The layer writes down what lub did with the surface, and WRONG for a call that Vulkan does not allow then.
/// The window is one of SDL's offscreen driver, so no display is needed.</summary>
public static class Surface
{
    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        // The window gets the size of the game behind its first swapchain
        string[] start = ["surface", "swapchain", "swapchain", "destroy swapchain"];
        // The window has nothing to draw on for a while, and lub asks for it again
        string[] again = ["destroy swapchain", "destroy surface", "no surface", "no surface", "surface", "swapchain", "pictures"];
        yield return One("lost-acquire", "lose_acquire 3 refuse 2", [.. start, "pictures", "lost", .. again]);
        yield return One("lost-present", "lose_present 3 refuse 2", [.. start, "pictures", "lost", .. again]);
        yield return One("lost-first", "lose_acquire 0", [.. start, "lost", "destroy swapchain", "destroy surface", "surface", "swapchain", "pictures"]);
        // The system turns the pictures itself. That it would like them turned already is no reason to begin anew with each of them
        yield return One("turned", "turned", [.. start, "pictures"]);
    }

    private const int Frames = 10;

    /// <summary>script is what happens (surface_layer.c), and log what lub did until its last frame.</summary>
    private static Test One(string name, string script, string[] log) => new("surface." + name, ["surface", "tools"], async run =>
    {
        var site = run.Site;
        run.Check(site.Lavapipe, "needs Mesa lavapipe (install vulkan-swrast on Arch, mesa-vulkan-drivers on Debian)");
        await Prepare.Lub(run);
        await Prepare.Target(run, "lub_surface_layer");
        const string Layer = "VK_LAYER_LUB_surface";
        File.WriteAllText(Path.Combine(run.Temp, "surface.json"), new JsonObject
        {
            ["file_format_version"] = "1.2.0",
            ["layer"] = new JsonObject
            {
                ["name"] = Layer,
                ["type"] = "GLOBAL",
                ["library_path"] = Path.Combine(site.Build, "liblub_surface_layer.so"),
                ["api_version"] = "1.3.0",
                ["implementation_version"] = "1",
                ["description"] = "takes the surface away",
            },
        }.ToJsonString());
        var written = Path.Combine(run.Temp, "surface.log");
        var picture = Path.Combine(run.Temp, "picture.png");
        var output = await run.Exec(site.Lub,
            [site.Path_("samples", "01_triangle", "Triangle01.csproj"), "--backend", "vulkan:lavapipe", "--fixed-dt", "0.02", "--capture", picture, "--capture-frame", $"{Frames}"],
            new Dictionary<string, string?>
            {
                ["VK_LAYER_PATH"] = run.Temp,
                ["VK_INSTANCE_LAYERS"] = Layer,
                ["LUB_TEST_SURFACE"] = script,
                ["LUB_TEST_SURFACE_LOG"] = written,
                ["SDL_VIDEO_DRIVER"] = "offscreen",
                ["SDL_AUDIO_DRIVER"] = "dummy",
                ["SDL_ASSERT"] = "abort",
            }, timeout: TimeSpan.FromMinutes(3));
        run.Check(output.Ok, "lub exited with " + output.ExitCode);
        run.Check(File.Exists(picture), "the game did not come to its last frame");
        var got = File.ReadAllLines(written);
        // The end of lub is that of any run
        string[] want = [.. log, "destroy swapchain", "destroy surface"];
        run.Check(got.SequenceEqual(want), $"lub did\n{string.Join("\n", got)}\n--- not\n{string.Join("\n", want)}");
    });
}
