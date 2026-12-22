// Visual test of Renderer3d.Viewport.
// After clearing the screen with gray, draws with Renderer3d only in the bottom-right region (48, 32)-(112, 96).
// Expected: outside the region stays gray, and the background color (blue) and a sphere appear inside the region. The sphere is round with the aspect ratio of the region (1:1).
// Pass/fail is decided by the rendering golden (tests/golden/TestRenderer3dViewportDraw_*.png).
using Lub;
using Lubx;

class TestRenderer3dViewportDraw : IGame
{
    Renderer3d ren = new Renderer3d { Key = "r3d_viewport_draw" };
    Mesh3d ball = new Mesh3d { Key = "r3d_viewport_draw_ball" };

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 128,
            Height = 96,
        });
        ren.Background = new Color(0.1f, 0.2f, 0.6f);
        ren.Viewport = new Rect(48, 32, 64, 64);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (App.JustLoaded())
            ball.SetParts([Shapes.Sphere(Vec3.Zero, 1, Color.White, 12, 24)]);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.5f, 0.5f, 0.5f) });
        Gfx.EndPass();
        ren.Begin(new Camera { Eye = new Vec3(0, 0, -3), Target = new Vec3(0, 0, 0) });
        ren.Draw(ball, Mat4.Identity);
        ren.End();
    }
}
