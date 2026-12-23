// PassOptions.ClearDepth holds for MainTex and for the XR eyes as for any other target, and Gfx.Pick sees the same picture.
// TestClearDepthChild draws a plane at z 0.1, clears the target with the depth 0.4 and draws two planes: A (full screen, z 0.5) lies behind that depth, B (left half, z 0.3) before it.
using Lub;

class TestClearDepthChild : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var sh = TestAppPickChild.Shader("clear_depth_child");
        if (!Xr.Active())
        {
            Draw(sh, Gfx.MainTex);
            return;
        }
        foreach (var eye in Enum.GetValues<XrEye>())
        {
            if (Xr.View(eye, 0.05f, 100) is { } view) Draw(sh, view.Target);
        }
    }

    static void Draw(ShaderRef sh, TextureRef target)
    {
        Gfx.BeginPass(new PassOptions { Target = target });
        TestAppPickChild.Quad(sh, -1, 1, 0.1f);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = target, ClearDepth = 0.4f });
        TestAppPickChild.Quad(sh, -1, 1, 0.5f);
        TestAppPickChild.Quad(sh, -1, 0, 0.3f);
        Gfx.EndPass();
    }
}

class TestClearDepth : IGame
{
    static readonly List<string> names = ["main", "left", "right"];

    int stage = 0;
    int waited = 0;
    bool asked = false;

    public void Init()
    {
    }

    void Next()
    {
        stage++;
        waited = 0;
        asked = false;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        waited++;
        Check.That(waited < 300, $"stage {stage}: no result");
        var opts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest };
        var targets = names.Select(name => Gfx.UseTextureEmpty(name, 16, 8, GfxPixelFormat.Rgba8, opts));
        var child = App.Use("child", "all.tcsb", "TestClearDepthChild");
        var input = new StepInput { };
        // The eyes are given while they are looked at.
        if (stage == 1 || stage == 2)
            input.Eyes = [new StepEye(targets[1], Mat4.Identity), new StepEye(targets[2], Mat4.Identity)];
        Check.That(App.Step(child, targets[0], dt, input), "Step failed");
        BindingsTestUtil.EmptyMainPass();

        if (stage < names.Count)
        {
            var read = Gfx.TakeRead("clear_depth");
            if (!asked) Gfx.RequestRead("clear_depth", targets[stage], stage);
            asked = true;
            if (read is not { } picture || picture.Id != stage) return;
            var left = picture.Pixels.At(4 * picture.Stride + 4 * 4);
            var right = picture.Pixels.At(4 * picture.Stride + 12 * 4);
            Check.That(Math.Abs(left - 128) <= 2, $"{names[stage]}: what lies before ClearDepth is not drawn (got {left})");
            Check.That(right == 0, $"{names[stage]}: what lies behind ClearDepth is drawn (got {right})");
            Next();
            return;
        }
        if (stage == 3 || stage == 4)
        {
            if (!asked)
            {
                Gfx.Pick(child, Gfx.MainTex, stage == 3 ? 4 : 12, 4);
                asked = true;
                return;
            }
            if (Gfx.PickResult(child) is not { } got) return;
            var want = stage == 3 ? 2 : -1;
            Check.That(got.Draw == want, $"the pick at the {(stage == 3 ? "left" : "right")} gives draw {got.Draw}, want {want}");
            Next();
            return;
        }
        if (stage == 5)
        {
            Next();
            Check.Error("a ClearDepth above 1", "begin_pass: ClearDepth must be from 0 to 1");
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearDepth = 2 });
            return;
        }
        Check.Pass();
    }
}
