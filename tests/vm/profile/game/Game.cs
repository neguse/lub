// Sys.ProfileLines: what the lines of the app that was opened (../child/Child.cs) cost, how long the collector stopped it, what it keeps from one
// frame to the next, and how long the GPU took for its passes. It ends with ProfileLines(false), and the app that asks is not measured.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;
    bool isTimed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        var target = Gfx.UseTextureEmpty("child", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        if (frame == 2) Sys.ProfileLines(child, true);
        if (frame == 20) Sys.ProfileLines(child, false);
        Expect("the step", App.Step(child, target, dt, new StepInput { }), "stopped");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (frame == 1) Expect("the start", Sys.TakeProfile(child).Count == 0 && Sys.TakeKept(child).Count == 0, "counted already");
        if (frame == 10) LookAt(child);
        foreach (var pass in Sys.TakeGpuPasses(child))
        {
            Expect("the pass", pass.Site == "Child.cs:19" && pass.Target == "main" && pass.Draws == 2, $"{pass.Site} {pass.Target} {pass.Draws}");
            isTimed = isTimed || pass.Seconds is { } seconds && seconds >= 0;
        }
        Expect("the passes of this app", Sys.TakeGpuPasses(App.Self).Count == 0, "there are some");
        if (frame != 24) return;
        Expect("the end", Sys.TakeProfile(child).Count == 0 && Sys.TakeKept(child).Count == 0, "counted on");
        // Vulkan can measure a pass
        Expect("the time of the GPU", isTimed, "no pass has one");
        if (failed) return;
        Console.WriteLine("PASS");
        App.Quit();
    }

    void LookAt(AppRef child)
    {
        var lines = Sys.TakeProfile(child);
        var all = lines.Select(line => $"{line}").Join(" ");
        Expect("Child.cs:14 makes a list", lines.Any(line => line.Site == "Child.cs:14" && line.Allocs >= 8 && line.Bytes > 0), all);
        Expect("Child.cs:16 takes time", lines.Any(line => line.Site == "Child.cs:16" && line.Seconds > 0 && line.Allocs == 0), all);
        Expect("Child.cs:17 makes much", lines.Any(line => line.Site == "Child.cs:17" && line.Bytes >= 8 * 400_000), all);
        Expect("this app", lines.All(line => line.Site.StartsWith("Child.cs:")), all);
        var pauses = Sys.TakeGcPauses(child);
        Expect("the pauses", pauses.Count > 0 && pauses.All(pause => pause.Seconds >= 0 && pause.LiveBytes > 0), pauses.Select(pause => $"{pause}").Join(" "));
        var kept = Sys.TakeKept(child);
        var allKept = kept.Select(one => $"{one}").Join(" ");
        // Each of the 9 frames left a list and its items to the next one
        Expect("the few", kept.Any(one => one.Site == "Child.cs:14" && one.Holder == "Child.few" && one.Count == 18), allKept);
        Expect("the many", kept.Any(one => one.Site == "Child.cs:17" && one.Holder == "Child.many" && one.Bytes >= 9 * 400_000), allKept);
    }

    void Expect(string what, bool isSo, string got)
    {
        if (isSo) return;
        failed = true;
        Console.WriteLine($"FAIL {what} in frame {frame}: {got}");
        App.Quit(1);
    }
}
