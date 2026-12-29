// The bar of the recorded frames. It lies over the bottom edge of the game picture while the game is paused, and a mark on it shows the paused frame.
using Lub;
using Lubx;

namespace LiderCore;

class TimelineView
{
    // Height of the bar, width and height of the mark, and gap to the edge of the picture: px on a display that is 720 px high. They grow with it, as all of lider does
    const float BarH = 4;
    const float MarkW = 3;
    const float MarkH = 14;
    const float Margin = 12;

    static float Grown(float px, int displayH) => px * displayH / 720;

    bool shown = false;
    // Where the mark is on the bar, which is 1 wide: 0 is the middle, the right end is the latest frame
    Spring mark = new Spring { Value = 0, Stiffness = 900, Damping = 60 };
    SpriteBatch batch = new SpriteBatch { Key = "lider_label", LogicalW = 1, LogicalH = 1 };

    // Slides the mark to the paused frame
    public void Step(OpenGame game, float dt)
    {
        if (game.Position() >= 0 && game.Kept() > 0)
        {
            var x = 0.5f - (game.Position() + 0.5f) / game.Kept();
            if (!shown)
                mark.Snap(x);
            mark.Step(x, dt);
            shown = true;
        }
        else if (!game.Paused())
            shown = false;
    }

    // Where the bar is with its mark on a display that is displayH px high (null while it is not shown). picture is where the game picture is; of area, if it is set, only the part inside counts
    public PixelRect? Place(OpenGame game, PixelRect? picture, PixelRect? area, int displayH)
    {
        if (!shown || picture is not { } at || game.Kept() == 0)
            return null;
        var x0 = at.X;
        var x1 = at.X + at.W;
        var y1 = at.Y + at.H;
        if (area is { } part)
        {
            x0 = Math.Max(x0, part.X);
            x1 = Math.Min(x1, part.X + part.W);
            y1 = Math.Min(y1, part.Y + part.H);
        }
        var margin = Grown(Margin, displayH);
        var markH = Grown(MarkH, displayH);
        return new PixelRect
        {
            X = x0 + margin,
            Y = y1 - margin - markH,
            W = x1 - x0 - 2 * margin,
            H = markH,
        };
    }

    // Draws the bar at its place on the display of w x h
    public void Draw(PixelRect? place, int w, int h)
    {
        if (place is not { } band || band.W <= 0)
            return;
        batch.LogicalW = w;
        batch.LogicalH = h;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        batch.Begin();
        var barH = Grown(BarH, h);
        var markW = Grown(MarkW, h);
        batch.Rect(band.X, band.Y + (band.H - barH) * 0.5f, band.W, barH, new Color(0.3f, 0.35f, 0.45f, 0.6f));
        batch.Rect(band.X + (0.5f + mark.Value) * band.W - markW * 0.5f, band.Y, markW, band.H, new Color(1.0f, 0.6f, 0.15f, 1));
        batch.Flush();
        Gfx.EndPass();
    }
}
