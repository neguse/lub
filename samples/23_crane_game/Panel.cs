using Lub;
using Lubx;

// The two buttons that move the crane.
enum MoveButton { Right, Back }

// Where the things of the panel are on a screen of that size (px).
// Drawing and clicking both ask here, so a button is always where it is seen.
record struct PanelLayout(int Width, int Height)
{
    public float Scale() => Math.Min(Width / 960f, Height / 720f);

    public Rect Move(MoveButton button)
    {
        var s = Scale();
        var fromMiddle = button == MoveButton.Right ? -248 : 12;
        return new Rect((int)(Width * 0.5f + fromMiddle * s), (int)(Height - 94 * s), (int)(236 * s), (int)(58 * s));
    }

    public Rect View()
    {
        var s = Scale();
        return new Rect((int)(Width - 180 * s), (int)(14 * s), (int)(160 * s), (int)(34 * s));
    }

    public Rect Demo()
    {
        var s = Scale();
        return new Rect((int)(24 * s), (int)(Height - 94 * s), (int)(128 * s), (int)(58 * s));
    }

    public static bool Inside(Rect rect, Vec2 at) =>
        at.X >= rect.X && at.X < rect.X + rect.W && at.Y >= rect.Y && at.Y < rect.Y + rect.H;
}

// What the panel shows. Lit is the button that can be pressed now, and Held whether it is down.
record struct PanelText(MoveButton? Lit, bool Held, bool SideView, bool DemoOn, string Hint, int Prizes, int Plays);

// Draws the bar at the top and the panel with the buttons at the bottom.
class Panel
{
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";

    SpriteBatch batch = new SpriteBatch { Key = "crane_hud", LogicalW = 960, LogicalH = 720 };
    // null until the font is read
    Text? font = null;

    // Goes into a pass of the caller.
    public void Draw(PanelLayout layout, PanelText text)
    {
        if (Io.LoadBytes(FontPath).Data == null) return;
        var letters = font ?? Text.Make("crane_hud_font", FontPath, 24, 512);
        font = letters;
        batch.LogicalW = layout.Width;
        batch.LogicalH = layout.Height;
        batch.Begin();
        DrawPlates(layout, text);
        batch.Flush();
        batch.Begin();
        DrawText(letters, layout, text);
        batch.Flush();
    }

    void Plate(Rect rect, Color color, float down = 0)
    {
        batch.Rect(rect.X, rect.Y + down, rect.W, rect.H, color);
    }

    void DrawPlates(PanelLayout layout, PanelText text)
    {
        var s = layout.Scale();
        batch.Rect(0, 0, layout.Width, 54 * s, Color.Hex(0x14242F, 0.96f));
        batch.Rect(0, layout.Height - 126 * s, layout.Width, 126 * s, Color.Hex(0xF5F1EB));
        batch.Rect(0, layout.Height - 126 * s, layout.Width, 3 * s, Color.Hex(0xD8536C));
        Plate(layout.View(), Color.Hex(0x223544));
        Plate(layout.Demo(), Color.Hex(0xE7E3DD));
        foreach (var button in Enum.GetValues<MoveButton>())
        {
            var lit = button == text.Lit;
            var down = lit && text.Held;
            // The edge below the button, which it covers more of when it is down
            Plate(layout.Move(button), Color.Hex(lit ? 0x9F374D : 0xC3BFBA), 5 * s);
            Plate(layout.Move(button), Color.Hex(down ? 0xAD354F : lit ? 0xD8536C : 0xDDDAD5), down ? 3 * s : 0);
        }
    }

    void DrawText(Text letters, PanelLayout layout, PanelText text)
    {
        var w = layout.Width;
        var h = layout.Height;
        var s = layout.Scale();
        letters.Draw(batch, "CLAW CLUB", 26 * s, 37 * s, Color.Hex(0xF5F1EB), s);
        letters.Draw(batch, text.SideView ? "FRONT VIEW  / TAB" : "SIDE VIEW  / TAB",
            w - 165 * s, 36 * s, Color.Hex(0xE1E9EF), 0.60f * s);
        letters.Draw(batch, text.Hint, w * 0.5f - 248 * s, h - 105 * s, Color.Hex(0x45515A), 0.66f * s);
        letters.Draw(batch, text.DemoOn ? "STOP DEMO" : "WATCH DEMO", 36 * s, h - 59 * s, Color.Hex(0x5B6267), 0.64f * s);
        foreach (var button in Enum.GetValues<MoveButton>())
        {
            var rect = layout.Move(button);
            letters.Draw(batch, button == MoveButton.Right ? "1   MOVE RIGHT" : "2   MOVE BACK",
                rect.X + 22 * s, rect.Y + 37 * s, Color.Hex(button == text.Lit ? 0xFFFFFF : 0x7C8081), 0.83f * s);
        }
        letters.Draw(batch, $"PRIZES  {text.Prizes}", w - 170 * s, h - 68 * s, Color.Hex(0x34464E), 0.78f * s);
        letters.Draw(batch, $"PLAYS   {text.Plays}", w - 170 * s, h - 42 * s, Color.Hex(0x81888B), 0.62f * s);
        letters.Draw(batch, "Hold SPACE for the lit button", w * 0.5f - 128 * s, h - 12 * s, Color.Hex(0x81888B), 0.60f * s);
        letters.Draw(batch, "F2  Settings", 26 * s, h - 12 * s, Color.Hex(0x81888B), 0.55f * s);
    }
}
