// Check of Renderer3d.Viewport: the internal image (ldr) has the size of the region, and the camera aspect ratio is the ratio of the region.
// Checks via ldr readback that a cube placed inside the region appears at the px given by Camera3d.Project with the width and height of the region.
// Where it appears on the screen is checked by TestRenderer3dViewportDraw (golden).
// A region of 1 x 1 px, with every effect on, is drawn too.
using Lub;
using Lubx;

class TestRenderer3dViewport : IGame
{
    const int VW = 40;
    const int VH = 24;
    int frame = 0;
    Renderer3d ren = new Renderer3d { Key = "r3d_viewport" };
    Renderer3d smallest = new Renderer3d { Key = "r3d_smallest", Viewport = new Rect(0, 0, 1, 1) };
    Mesh3d cube = new Mesh3d { Key = "r3d_viewport_cube" };

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 64,
            Height = 64,
        });
        ren.Background = new Color(0, 0, 0);
        ren.Ssao.Enabled = false;
        ren.Bloom.Enabled = false;
        ren.Aa.Enabled = false;
        ren.Dither = false;
        ren.Viewport = new Rect(16, 8, VW, VH);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
            cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        // Toward the top right of the region (if the aspect ratio is not the ratio of the region, the position shifts)
        var at = new Vec3(2.0f, 0.8f, 0);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        ren.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = new Vec3(0, 0, 0) });
        ren.Draw(cube, Mat4.Translate(at));
        ren.End();
        smallest.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = new Vec3(0, 0, 0) });
        smallest.Draw(cube, Mat4.Identity);
        smallest.End();
        var ldrOrNull = Gfx.KeepTexture("r3d_viewport/ldr", 1);
        Check.That(ldrOrNull != null, "r3d_viewport/ldr was not declared");
        if (ldrOrNull is not { } ldr)
            return;
        if (frame == 3) Gfx.RequestRead("r3d_viewport_rb", ldr, 1);
        if (Gfx.TakeRead("r3d_viewport_rb") is { } read)
        {
            Check.That(read.Width == VW && read.Height == VH, $"ldr is {read.Width}x{read.Height}, want the viewport size {VW}x{VH}");
            var vp = ren.ViewProj ?? throw new Exception("no view proj");
            Check.That(Math.Abs(vp.M11 / vp.M00 - (float)VW / VH) < 0.001f,
                $"the camera aspect is {vp.M11 / vp.M00}, want {(float)VW / VH}");
            var p = Camera3d.Project(vp, at, VW, VH);
            Check.That(p != null, "the cube is behind the camera");
            if (p is not { } pNow) return;
            int x = (int)pNow.X;
            int y = (int)pNow.Y;
            Check.That(x > VW / 2 && x < VW && y >= 0 && y < VH / 2, $"the cube is projected to {x},{y}, want the upper right of the viewport");
            var o = y * read.Stride + x * 4;
            int lit = read.Pixels.At(o) + read.Pixels.At(o + 1) + read.Pixels.At(o + 2);
            Check.That(lit > 30, $"ldr at {x},{y} (where the cube is projected) has {lit}, want the cube");
            Check.Pass();
            return;
        }
        Check.That(frame < 20, "the readback did not arrive");
    }
}
