// The UI is as large on a display with fine pixels as on any other: its positions and sizes are in units of the window's coordinates, and it is drawn with all px that the picture has for them.
// Measures a window of the UI in the picture, and asks the UI how large the window of the game is.
// With the word dense, the display has to have more than one px for a unit: the runner knows that it is so (the iOS simulator, and the web on a display that the runner made so).
using Lub;

class TestUiDensity : IGame
{
    const int X = 20;
    const int Y = 30;
    const int Width = 200;
    const int Height = 100;
    // The letters of the title are 13 high, with 3 above and below
    const int TitleHeight = 19;
    // The text in the window begins 8 behind its left edge and the title. A letter is 7 wide
    const string Text = "HHHH";
    const int TextX = X + 8;
    const int TextY = Y + TitleHeight + 8;
    const int TextWidth = 28;
    const int TextHeight = 13;

    // The size of the window in units, and the px for one of them
    Vec2 units = Vec2.Zero;
    float density = 1;
    int frames = 0;

    public void Init()
    {
        var all = Gfx.Size().Width;
        App.Config(new ConfigOptions { MaxPixelDensity = 1 });
        // With one px for a unit, they are as many
        var (w, h) = Gfx.Size();
        units = new Vec2(w, h);
        density = (float)all / w;
        App.Config(new ConfigOptions { });
        Check.That(density > 1 || !Words.Has("dense"), $"the display has {density} px for a unit");
        CheckSize("Init");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        CheckSize("Frame");
        var (w, h) = Gfx.Size();
        var picture = Gfx.UseTextureEmpty("ui", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Ui.SetNextWindow(X, Y, Width, Height);
        if (Ui.BeginWindow("ui"))
            Ui.Text(Text);
        Ui.EndWindow();
        Gfx.BeginPass(new PassOptions { Target = picture, ClearColor = new Color(0, 0, 0, 0) });
        Ui.Render();
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        frames++;
        if (frames == 5) Gfx.RequestRead("ui", picture, frames);
        if (Gfx.TakeRead("ui") is not { } read) return;
        Measure(read);
        Check.Pass();
    }

    void CheckSize(string place)
    {
        var (w, h) = Ui.Size();
        Check.That(Math.Abs(w - units.X) < 1 && Math.Abs(h - units.Y) < 1,
            $"in {place} the UI has {w} x {h} units, and the window {units.X} x {units.Y}");
    }

    void Measure(TextureRead read)
    {
        // The window hides more than half of what is behind it. Its edge, which fades out, hides less, and only the title all of it
        var row = Px(Y + Height / 2);
        var left = 0;
        while (left < read.Width && Alpha(read, left, row) < 128) left++;
        var right = left;
        while (right < read.Width && Alpha(read, right, row) >= 128) right++;
        var column = Px(X + Width / 2);
        var top = 0;
        while (top < read.Height && Alpha(read, column, top) < 128) top++;
        var title = top;
        while (title < read.Height && Alpha(read, column, title) >= 250) title++;
        var bottom = title;
        while (bottom < read.Height && Alpha(read, column, bottom) >= 128) bottom++;
        Check.That(IsAt(left, X) && IsAt(top, Y) && IsAt(right, X + Width) && IsAt(title, Y + TitleHeight) && IsAt(bottom, Y + Height),
            $"with {density} px for a unit, the window is from {left}, {top} to {right}, {bottom}, and its title ends at {title}");

        // Each px of the letters has all of their color or none, as they were not made with fewer px and stretched
        if (density != Math.Floor(density)) return;
        var inked = 0;
        var blurred = 0;
        for (var x = Px(TextX); x < Px(TextX + TextWidth); x++)
        {
            var red = read.Pixels.At(Px(TextY + TextHeight / 2) * read.Stride + x * 4);
            if (red > 215) inked++;
            else if (red > 40) blurred++;
        }
        Check.That(inked > 0 && blurred == 0, $"a row of the text has {inked} px of its color and {blurred} between that and the color behind it");
    }

    int Px(int units) => (int)(units * density);

    // Whether an edge at this px is where it belongs. With a density that is not whole it can only be near it
    bool IsAt(int px, int units) => Math.Abs(px - units * density) < 1;

    static int Alpha(TextureRead read, int x, int y) => read.Pixels.At(y * read.Stride + x * 4 + 3);
}
