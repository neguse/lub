// The app argument of Gfx.Pick: picks the frontmost draw at a pixel of the main of an app opened with App.Use.
// TestAppPickChild draws 2 planes: A (full screen, z 0.5), B (left half, z 0.3). B is in front on the left half, A on the right half.
// The opener's draws do not go into the opened app's record.
using Lub;

class TestAppPickChild : IGame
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

    public static void Quad(ShaderRef sh, float x0, float x1, float z)
    {
        Gfx.Draw(sh, 4,
            [
                new Binding("rect", new Vec4(x0, -1, x1, 1)),
                new Binding("color", new Vec4(0.5f, 0.5f, 0.5f, z)),
            ],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
    }

    public static ShaderRef Shader(string key) { return Gfx.UseShader(key, Vs, Fs, 1); }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var sh = Shader("app_pick_child");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Quad(sh, -1, 1, 0.5f);
        Quad(sh, -1, 0, 0.3f);
        Gfx.EndPass();
    }
}

class TestAppPick : IGame
{
    int step = 0;
    int waited = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 16, 8, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var sh = TestAppPickChild.Shader("app_pick_parent");
        var child = App.Use("child", ".lub/all.tcsb", "TestAppPickChild");
        Check.That(App.Step(child, rt, dt, new StepInput { }), "Step failed");
        // The opener also draws 3 planes to its own main (they must not mix into the draw indices of the opened app)
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        TestAppPickChild.Quad(sh, -1, 1, 0.2f);
        TestAppPickChild.Quad(sh, -1, 1, 0.1f);
        TestAppPickChild.Quad(sh, -1, 1, 0.05f);
        Gfx.EndPass();

        if (step == 0)
        {
            // The opened app's main is 16x8. Right half
            Gfx.Pick(child, Gfx.MainTex, 12, 4);
            step = 1;
            return;
        }
        if (Gfx.PickResult(child) is not { } hit)
        {
            waited++;
            Check.That(waited < 30, "no pick result in 30 frames");
            return;
        }
        waited = 0;
        // No request was issued for the opener itself
        Check.That(Gfx.PickResult(App.Self) == null, "the opening app has a pick result");
        if (step == 1)
        {
            Check.That(hit.Draw == 0, $"right half: draw {hit.Draw}, want 0 (A)");
            Gfx.Pick(child, Gfx.MainTex, 4, 4);
            step = 2;
            return;
        }
        if (step == 2)
        {
            Check.That(hit.Draw == 1, $"left half: draw {hit.Draw}, want 1 (B)");
            var sites = hit.Callers.Select(caller => caller.Site).Join(" ");
            Check.That(sites.Contains("TestAppPick.cs:"), $"site '{sites}' does not name the caller");
            // Outside the target
            Gfx.Pick(child, Gfx.MainTex, 100, 4);
            step = 3;
            return;
        }
        Check.That(hit.Draw == -1, $"outside the target: draw {hit.Draw}, want -1");
        Check.Pass();
    }
}
