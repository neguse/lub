// Throwaway. Collects what the GPU says about every pass, and prints the middle and the range.
using Lub;

static class Probe
{
    static readonly List<float> gpu = [];
    static int frame = 0;
    public static void Tick()
    {
        frame++;
        if (frame == 1) Sys.ProfileLines(App.Self, true);
        foreach (var pass in Sys.TakeGpuPasses(App.Self)) if (frame > 200 && pass.Seconds is { } s) gpu.Add(s * 1000);
        if (frame != 1200) return;
        var sorted = gpu.OrderBy(x => x);
        Console.WriteLine($"gpu ms: median {sorted[sorted.Count / 2]} p10 {sorted[sorted.Count / 10]} p90 {sorted[sorted.Count * 9 / 10]} of {sorted.Count}");
    }
}
