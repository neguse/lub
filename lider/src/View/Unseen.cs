// Keeps the shaders of what lider draws ready.
// lub makes the shader of a function in the first draw with it, and discards it when no draw came for a while. A key that needs one would wait until it is made.
// So each function draws in every frame, also before the first window is open, into a picture that nobody sees. The one of ScreenView is not here: it draws in every frame that has a game to show.
using Lub;
using Lubx;

namespace LiderCore;

static class Unseen
{
    // Call outside of a pass
    public static void Draw()
    {
        var one = Assets.RenderTarget("lider_unseen", 1, 1, GfxPixelFormat.Rgba8);
        var other = Assets.RenderTarget("lider_unseen_copy", 1, 1, GfxPixelFormat.Rgba8);
        var on = new Canvas(Mat4.Identity, ScreenShape.Plane, 1);
        Gfx.BeginPass(new PassOptions { Target = one });
        PanelView.ClearBands([0], 1, 1);
        Quad3d.Solid(on, Mat4.Identity, Color.White);
        Quad3d.CurvedSolid(on, Color.White, 0, 0, 1, 1, 1);
        Quad3d.Round(on, Color.White, 0, 0, 1, 1, 1, 0, 0);
        Gfx.EndPass();
        PanelView.Copy(one, other, 0, 1);
    }
}
