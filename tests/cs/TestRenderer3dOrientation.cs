// The images Renderer3d holds internally (ldr, hdr, etc. under the key) have their first row at the top edge of the screen, like other textures.
// Checks via readback that a cube placed near the top of the screen also appears near the top in ldr (at the px returned by Camera3d.Project).
using Lub;
using Lubx;

class TestRenderer3dOrientation : IGame
{
    const int W = 64;
    const int H = 64;
    int frame = 0;
    Renderer3d ren = new Renderer3d { Key = "r3d_orient" };
    Mesh3d cube = new Mesh3d { Key = "r3d_orient_cube" };

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = W,
            Height = H,
        });
        ren.Background = new Color(0, 0, 0);
        ren.Ssao.Enabled = false;
        ren.Bloom.Enabled = false;
        ren.Aa.Enabled = false;
        ren.Dither = false;
    }

    // Brightness (r + g + b) at (x, y) of ldr
    static int Lum(Bytes b, int stride, int x, int y)
    {
        var at = y * stride + x * 4;
        return b.At(at) + b.At(at + 1) + b.At(at + 2);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
            cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        // Place the cube near the top of the view (world +Y)
        var at = new Vec3(0, 1.2f, 0);
        ren.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = new Vec3(0, 0, 0) });
        ren.Draw(cube, Mat4.Translate(at));
        ren.End();
        // The texture that Renderer3d has drawn into. If it had none of this key, size and format, this one would be empty
        var ldr = Assets.RenderTarget("r3d_orient/ldr", W, H, GfxPixelFormat.Rgba8);
        if (frame == 3) Gfx.RequestRead("r3d_orient_rb", ldr, 1);
        if (Gfx.TakeRead("r3d_orient_rb") is { } read)
        {
            var p = Camera3d.Project(ren.ViewProj ?? throw new Exception("no view proj"), at, read.Width, read.Height);
            Check.That(p != null, "the cube is behind the camera");
            if (p is not { } pNow) return;
            int x = (int)pNow.X;
            int y = (int)pNow.Y;
            Check.That(y < read.Height / 2, $"the cube is projected to row {y}, want the upper half");
            int lit = Lum(read.Pixels, read.Stride, x, y);
            int mirrored = Lum(read.Pixels, read.Stride, x, read.Height - 1 - y);
            Check.That(lit > 30 && mirrored < 10,
                $"ldr row {y} (where the cube is on screen) has {lit} and row {read.Height - 1 - y} has {mirrored}, want the cube at row {y}");
            Check.Pass();
            return;
        }
        Check.That(frame < 20, "the readback did not arrive");
    }
}
