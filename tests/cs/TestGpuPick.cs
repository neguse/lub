// Gfx.Pick finds the draw at a pixel also when functions draw it.
// The corners of a plane read its sides and its depth as numbers that the CPU sends with the draw. A pick that gave the corners other numbers would
// find another plane, or none.
// Two planes with depth: A (full screen, z 0.5) and B (left half, z 0.3). B is in front on the left half, and only A is on the right half.
using Lub;

class TestGpuPick : IGame
{
    int step = 0;
    int waited = 0;

    // Two triangles from the left side to the right side, over the whole height
    static void Plane(float left, float right, float z)
    {
        Gpu.Draw(6, (i, k) => new Corner<float>(new Vec4(i == 1 || i == 2 || i == 4 ? right : left, i == 2 || i == 4 || i == 5 ? 1 : -1, z, 1), 0),
            passed => new Color(0.5f, 0.5f, 0.5f), new DrawOptions { Cull = GfxCull.None });
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Plane(-1, 1, 0.5f);
        Plane(-1, 0, 0.3f);
        Gfx.EndPass();

        var (w, h) = Gfx.Size();
        if (step == 0)
        {
            Gfx.Pick(App.Self, Gfx.MainTex, w / 4, h / 2);
            step = 1;
            return;
        }
        if (Gfx.PickResult(App.Self) is not { } hit)
        {
            waited++;
            Check.That(waited < 30, "no pick result in 30 frames");
            return;
        }
        waited = 0;
        if (step == 1)
        {
            Check.That(hit.Draw == 1, $"left half: draw {hit.Draw}, want 1 (B)");
            Gfx.Pick(App.Self, Gfx.MainTex, w * 3 / 4, h / 2);
            step = 2;
            return;
        }
        Check.That(hit.Draw == 0, $"right half: draw {hit.Draw}, want 0 (A)");
        Check.Pass();
    }
}
