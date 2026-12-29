// Per-pass GPU time and draw count while Sys.ProfileLines is counting (Sys.TakeGpuPasses).
// Every frame draws a pass that issues 2 draws to MainTex, and checks that from 6 frames after counting starts, a pass with target main and 2 draws arrives.
// The time is 0 or more on backends that can measure it (vulkan, d3d12, metal where the device samples counters at stage boundaries, webgpu with timestamp-query) and null on backends that cannot, and it prints which one as "gpu pass time: timed" / "untimed" (CI checks timed on d3d12 and web).
// Even on backends that can measure, passes of frames processed before their timestamps arrive come as null (more of them the further the GPU lags), so wait up to WaitFrames until a measured pass arrives.
using Lub;

class TestGpuPassTime : IGame
{
    const string Vs = """
        struct U { float4 rect; };
        ConstantBuffer<U> u;
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.5, 1.0);
        }

        """;
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(0.5, 0.5, 0.5, 1); }\n";

    const int WaitFrames = 60;
    int frame = 0;
    int timed = 0;
    int untimed = 0;
    string got = "";

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
            Sys.ProfileLines(App.Self, true);
        var sh = Gfx.UseShader("gpu_pass_time", Vs, Fs);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(sh, 4, [new Binding("rect", new Vec4(-0.5f, -0.5f, 0.5f, 0.5f))],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
        Gfx.Draw(sh, 4, [new Binding("rect", new Vec4(-0.5f, -0.5f, 0.5f, 0.5f))],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
        Gfx.EndPass();
        if (frame < 7)
            return;
        foreach (var p in Sys.TakeGpuPasses(App.Self))
        {
            got = $"{got}{p.Target} {p.Seconds ?? 0}s {p.Draws} draws, ";
            if (p.Target != "main" || p.Draws != 2)
                continue;
            if (p.Seconds != null)
                timed++;
            else
                untimed++;
        }
        if (timed == 0 && frame < WaitFrames)
            return;
        Sys.ProfileLines(App.Self, false);
        if (timed + untimed == 0)
        {
            Console.WriteLine($"FAIL expected passes into main with 2 draws: {got}");
            App.Quit(1);
            return;
        }
        Console.WriteLine($"gpu pass time: {(timed > 0 ? "timed" : "untimed")} ({got})");
        Check.Pass();
    }
}
