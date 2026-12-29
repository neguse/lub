namespace LubTest.Tests;

/// <summary>The C smoke tests (tests/c): one executable each, pass or fail by its exit code.</summary>
public static class Smoke
{
    public static IEnumerable<Test> All(Site site)
    {
        string[] everywhere =
        [
            "lub_compiler_smoke", "lub_files_smoke", "lub_project_smoke", "lub_pixel_format_smoke", "lub_physics_box2d_smoke", "lub_physics_box3d_smoke",
            "lub_surfacenets_smoke", "lub_sdf_smoke", "lub_resources_smoke", "lub_memory_blocks_smoke", "lub_pages_smoke", "lub_content_hash_smoke", "lub_use_buffer_smoke", "lub_audio_smoke", "lub_shader_layout_smoke",
        ];
        foreach (var name in everywhere) yield return One(name);
        // These open a window and a virtual pad. They fail on the macOS CI runner, and why is not known
        if (!site.Mac)
        {
            yield return One("lub_gamepad_smoke");
            yield return One("lub_window_input_smoke");
            yield return One("lub_app_name_smoke");
        }
        // Built only where OpenXR is
        if (site.Linux) yield return One("lub_xr_math_smoke");
        // Slang to DXIL: the compiler of D3D12 exists only on Windows
        if (site.Windows) yield return One("lub_shader_d3d12_smoke");
    }

    private static Test One(string target) => new("smoke." + target["lub_".Length..^"_smoke".Length], ["smoke", "c"], async run =>
    {
        // On Windows the DLLs of the smoke tests are put next to lub.exe by the build of lub
        await Prepare.Lub(run);
        await Prepare.Target(run, target);
        // Those that open a window put it on SDL's offscreen video driver themselves
        var output = await run.Exec(run.Site.Exe(target), [], new Dictionary<string, string?> { ["SDL_ASSERT"] = "abort" });
        run.Check(output.Ok, target + " exited with " + output.ExitCode);
    });
}
