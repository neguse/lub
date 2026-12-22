// Gfx.Pick returns the index of the frontmost draw at the given pixel, and the place that called that draw.
// Draws 4 planes with depth: A (full screen, z 0.5), B (left half, z 0.3), C (right half, z 0.7), D (full screen, z 0.9).
// B appears frontmost on the left half, and A on the right half.
// Issuing the next request without waiting for the result discards the previous request.
using Lub;

class TestPick : IGame
{
    const string Vs = """
        struct U { float4 rect; float4 color; };
        ConstantBuffer<U> u;
        struct VSOut { float4 color : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          VSOut o;
          o.pos = float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), u.color.w, 1.0);
          o.color = float4(u.color.xyz, 1.0);
          return o;
        }

        """;
    const string Fs = """
        struct FSIn { float4 color : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return i.color; }

        """;

    int frame = 0;
    int step = 0;
    int waited = 0;

    static void Quad(ShaderRef sh, float x0, float x1, float z)
    {
        Gfx.Draw(sh, 4,
            [
                new Binding("rect", new Vec4(x0, -1, x1, 1)),
                new Binding("color", new Vec4(0.5f, 0.5f, 0.5f, z)),
            ],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        var sh = Gfx.UseShader("test_pick", Vs, Fs, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Quad(sh, -1, 1, 0.5f);
        Quad(sh, -1, 0, 0.3f);
        Quad(sh, 0, 1, 0.7f);
        Quad(sh, -1, 1, 0.9f);
        Gfx.EndPass();

        var (w, h) = Gfx.Size();
        if (step == 0)
        {
            Gfx.Pick(App.Self, Gfx.MainTex, w / 4, h / 2);
            step = 1;
            return;
        }
        if (step == 1)
        {
            // In the next frame the previous request is replayed, and while it waits for the readback, issue the next request
            step = 15;
            return;
        }
        if (step == 15)
        {
            // A request issued without waiting for the result of the previous request discards the previous request
            Gfx.Pick(App.Self, Gfx.MainTex, w * 3 / 4, h / 2);
            step = 2;
            return;
        }
        if (Gfx.PickResult(App.Self) is not { } hit)
        {
            waited++;
            Check.That(waited < 30, "no pick result in 30 frames");
            return;
        }
        waited = 0;
        if (step == 2)
        {
            Check.That(hit.Draw == 0, $"right half: draw {hit.Draw}, want 0 (A)");
            Gfx.Pick(App.Self, Gfx.MainTex, w / 4, h / 2);
            step = 3;
            return;
        }
        Check.That(hit.Draw == 1, $"left half: draw {hit.Draw}, want 1 (B)");
        var sites = hit.Callers.Select(caller => caller.Site).Join(" ");
        Check.That(sites.Contains("TestPick"), $"site '{sites}' does not name the caller");
        Check.Pass();
    }
}
