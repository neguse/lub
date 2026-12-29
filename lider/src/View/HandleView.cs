// The handles of an open value: where they are on the display, and their picture.
// They are drawn in px of the display and not in the space, so that thin lines stay sharp and nothing of them leaves the display.
// A length is in px of the text of the code windows, which is Zoom px of the display.
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

// What can be pressed: the scale of a number, the square and the bands of a color, what the value was before, and the board around them, which only covers the code behind it
enum SpotKind { Scale, Square, Hue, Alpha, Before, Board }

// Nth is the dial that it belongs to
record struct Spot(SpotKind Kind, int Nth, PixelRect At);

// How a scale is seen. It follows its dial by itself, but a pull moves it at once
class SeenScale
{
    // The value under its middle, and the digit of its finest lines (a part of one while it changes)
    public required double Middle;
    public required float Digits;
}

class HandleView
{
    // Px of the hand for a step, which is how far the finest lines of a scale are apart
    const float StepPx = 4;
    public const float BoardW = 300;
    const float RowH = 56;
    const float ScaleH = 24;
    // To the edge of the display
    const float Margin = 8;

    public float Zoom = 1;
    public List<Spot> Spots = [];
    List<SeenScale> scales = [];
    ColorView colors = new ColorView { };
    // The size of the display
    float w = 1;
    float h = 1;
    // The whole board (null while its line is not seen)
    PixelRect? board = null;

    SpriteBatch batch = new SpriteBatch { Key = "lider_handles", LogicalW = 1, LogicalH = 1 };
    Canvas on = new Canvas(Mat4.Identity, ScreenShape.Plane, 1);

    // ---- Where things are

    // A place in the text of a code window (px in it) on the display
    public static Vec2 PxOf(Stage stage, Window window, float x, float y)
    {
        var at = stage.CodePlace(window);
        return stage.Eye.PxOn(at.Screen, stage.Eye.ShapeOf(at.Screen).At(at.Angle + (x / window.PxW - 0.5f) * at.W / Space.R, at.Y + (0.5f - y / window.PxH) * at.H, Space.R));
    }

    // The way of the hand for one step
    public float PxPerStep() => Math.Max(1, Math.Round(StepPx * Zoom)) / Zoom;

    // Outside of the pass to the display, before the picture of the frame: everything goes along with the text when it is rolled or its window moves.
    // window is the one of which something is drawn, and value what is open in it
    public void Place(Stage stage, Window window, OpenValue? value, Spot? held, float dt)
    {
        Zoom = Math.Max(0.5f, (PxOf(stage, window, 0, 100).Y - PxOf(stage, window, 0, 0).Y) / 100);
        w = stage.Eye.DisplayW / Zoom;
        h = stage.Eye.DisplayH / Zoom;
        Spots = [];
        board = null;
        if (value is not { } open)
        {
            scales = [];
            return;
        }
        while (scales.Count < open.Dials.Count)
            scales.Add(new SeenScale { Middle = open.Dials[scales.Count].Value, Digits = open.Dials[scales.Count].Digits });
        for (var i = 0; i < open.Dials.Count; i++)
        {
            // Of what a scale is away from its dial, 0.3 are gone after a sixtieth of a second
            var part = 1 - Math.Pow(0.7f, dt * 60);
            scales[i].Middle += (open.Dials[i].Value - scales[i].Middle) * (IsHeld(held, i) ? 1 : part);
            scales[i].Digits += (open.Dials[i].Digits - scales[i].Digits) * part;
        }
        if (BoardAt(stage, open) is not { } at)
            return;
        board = at;
        if (open.Picked is { } shades)
            ColorView.Place(Spots, at, shades);
        for (var i = 0; i < open.Dials.Count; i++)
        {
            var top = at.Y + i * RowH;
            if (open.Dials[i].Text != open.Dials[i].First)
                Spots.Add(new Spot(SpotKind.Before, i, RectOf(at.X + BoardW - 70, top - 1, 62, 26)));
            Spots.Add(new Spot(SpotKind.Scale, i, RectOf(at.X, top + 22, BoardW, RowH - 22)));
        }
        Spots.Add(new Spot(SpotKind.Board, 0, at));
    }

    static bool IsHeld(Spot? held, int nth) => held is { } spot && spot.Kind == SpotKind.Scale && spot.Nth == nth;

    public static PixelRect RectOf(float x, float y, float w, float h) => new PixelRect { X = x, Y = y, W = w, H = h };

    // The left edge of the number or of the square, in px of its window
    static float LeftOf(DocView view, ValuePlace place)
    {
        var values = view.Doc.ValuesOf(place.Line);
        return place.IsColor ? view.SquareX(place.Line, values.Colors[place.Nth]) : view.ColX(place.Line, values.Numbers[place.Nth].Start + 1);
    }

    // Below the value, or above it where the display ends. null if the value is rolled out of its window
    PixelRect? BoardAt(Stage stage, OpenValue value)
    {
        var view = value.Doc.View;
        var line = value.Place.Line;
        var x = LeftOf(view, value.Place);
        if (line < view.FirstVisibleLine() || line > view.LastVisibleLine() || x < view.GutterWidth() || x > value.Window.PxW)
            return null;
        var below = PxOf(stage, value.Window, x, view.LineY(line) + view.LineHeight()) / Zoom;
        var tall = value.Picked != null ? ColorView.H : value.Dials.Count * RowH;
        var top = below.Y + 6;
        if (top + tall > h - Margin)
            top -= tall + 40;
        return RectOf(Math.Max(Margin, Math.Min(w - BoardW - Margin, below.X - (value.Picked != null ? 10 : 60))), Math.Max(Margin, top), BoardW, tall);
    }

    // What is at the px of the display (null if there is nothing)
    public Spot? At(Vec2 px) => Spots.FirstOrNull(spot => spot.At.Contains(px.X / Zoom, px.Y / Zoom));

    // ---- The picture

    // Outside of the pass to the display
    public void Prepare(MonoText text, MonoText small)
    {
        batch.Ensure();
        colors.Ensure();
        batch.LogicalW = (int)w;
        batch.LogicalH = (int)h;
        text.Glyphs.Ensure();
        small.Glyphs.Ensure();
    }

    public void Begin()
    {
        on = new Canvas(new Mat4(2 / w, 0, 0, -1, 0, -2 / h, 0, 1, 0, 0, 0, 0.5f, 0, 0, 0, 1), ScreenShape.Plane, 1);
        batch.Begin();
        // Plain boxes lie below the characters
        batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
    }

    public void End()
    {
        batch.Flush();
    }

    // The mouse is on this: a line below a number, and a frame around a square
    public void Mark(Stage stage, Window window, ValuePlace place)
    {
        var view = window.Code().View();
        if (place.IsColor)
        {
            var left = LeftOf(view, place);
            Frame(PxOf(stage, window, left, view.LineY(place.Line)) / Zoom, PxOf(stage, window, left + DocView.SquareCells * view.Metrics.CellW - 2, view.LineY(place.Line) + view.LineHeight()) / Zoom);
            return;
        }
        var number = view.Doc.ValuesOf(place.Line).Numbers[place.Nth];
        var bottom = view.LineY(place.Line) + view.LineHeight();
        var a = PxOf(stage, window, view.ColX(place.Line, number.Start + 1), bottom) / Zoom;
        var b = PxOf(stage, window, view.ColX(place.Line, number.End + 1), bottom) / Zoom;
        Box(a.X - 3, a.Y - 2, b.X - a.X + 6, 2, Theme.Accent);
    }

    void Box(float x, float y, float w, float h, Color color)
    {
        Quad3d.Solid(on, Mat4.Translate(new Vec3(x + w * 0.5f, y + h * 0.5f, 0)) * Mat4.Scale(new Vec3(w, h, 1)), color);
    }

    // Between two corners, a px in from above and below
    void Frame(Vec2 a, Vec2 b)
    {
        var y = a.Y + 1;
        var w = b.X - a.X;
        var h = b.Y - y - 1;
        Box(a.X, y, w, 1.5f, Theme.Ink);
        Box(a.X, y + h - 1.5f, w, 1.5f, Theme.Ink);
        Box(a.X, y, 1.5f, h, Theme.Ink);
        Box(b.X - 1.5f, y, 1.5f, h, Theme.Ink);
    }

    void Plate(PixelRect at)
    {
        var x = at.X + at.W * 0.5f;
        var y = at.Y + at.H * 0.5f;
        Quad3d.Round(on, new Color(0, 0, 0, 0.4f), x, y + 3, 1, at.W + 18, at.H + 18, 14, 10);
        Quad3d.Round(on, Theme.Accent with { A = 0.6f }, x, y, 1, at.W + 2, at.H + 2, 7, 0);
        Quad3d.Round(on, new Color(0.06f, 0.075f, 0.15f, 0.97f), x, y, 1, at.W, at.H, 6, 0);
    }

    // The name of each number, what it was, and its scale. Or the color
    public void Draw(OpenValue value, Spot? held, MonoText text, MonoText small)
    {
        if (board is not { } at)
            return;
        Plate(at);
        if (value.Picked is { } shades)
        {
            text.Draw(batch, value.Name, at.X + 10, at.Y + 6, Theme.Muted, 0, at.X + BoardW - 118);
            colors.Draw(batch, at, shades);
        }
        for (var i = 0; i < value.Dials.Count; i++)
        {
            var dial = value.Dials[i];
            var top = at.Y + i * RowH;
            text.Draw(batch, value.Name, at.X + 8, top + 3, Theme.Muted, 0, at.X + BoardW - 74);
            DrawBefore(dial, at.X + BoardW - 68, top + 3, text);
            DrawScale(dial, scales[i], IsHeld(held, i), at.X + BoardW * 0.5f, BoardW * 0.5f - 8, top + 26, text, small);
        }
    }

    // What the number was when it was opened, if it is another now
    void DrawBefore(Dial dial, float x, float y, MonoText text)
    {
        if (dial.Text != dial.First)
            text.Draw(batch, $"←{NumberText.Fixed(dial.FirstValue, NumberText.DigitsOf(dial.First))}", x, y, Theme.Muted, 0, x + 60);
    }

    // To a whole px of the display, or thin lines have different widths
    float Sharp(float at) => Math.Round(at * Zoom) / Zoom;

    // A scale without an end: its numbers go by under the one in the middle, and that is what is pulled. half is how far it is seen to each side
    void DrawScale(Dial dial, SeenScale scale, bool isHeld, float center, float half, float y, MonoText text, MonoText small)
    {
        var number = dial.Shown(dial.Text);
        var numberW = number.ByteCount() * text.CellW;
        var box = Math.Max(52, numberW + 16);
        var thin = Math.Max(1, Math.Round(Zoom)) / Zoom;
        // Px for 1
        double wide = PxPerStep() * Math.Pow(10, scale.Digits);
        var reach = half / wide;
        var finest = (int)Math.Floor(scale.Digits + 0.3f);
        for (var digits = finest; digits >= finest - 2; digits--)
        {
            var unit = NumberText.Unit(digits);
            // 0: the lines are as near to each other as the steps, 1: there are ten steps between two of them
            var rank = Math.Min(1, scale.Digits - digits);
            var tall = 3 + 5 * Math.Max(0, rank);
            var strong = rank < 0 ? 0.16f * (1 + rank * 3) : 0.16f + 0.34f * rank;
            for (var i = Math.Ceiling((scale.Middle - reach) / unit); i * unit < scale.Middle + reach; i++)
            {
                var off = (float)((i * unit - scale.Middle) * wide);
                // The coarser lines come with their own round
                if ((i % 10 == 0 && digits > finest - 2) || Math.Abs(off) < box * 0.5f + 3)
                    continue;
                var fade = Math.Min(1, (half - Math.Abs(off)) / 30);
                var high = Sharp(i % 5 == 0 ? tall + 2 : tall);
                batch.Rect(Sharp(center + off), Sharp(y + ScaleH) - high, thin, high, new Color(1, 1, 1, strong * fade));
                if (rank < 0.75f)
                    continue;
                var name = NumberText.Fixed(i * unit, digits);
                var side = name.ByteCount() * small.CellW * 0.5f;
                if (Math.Abs(off) - side > box * 0.5f + 2)
                    small.Draw(batch, name, center + off - side, y - 1, Theme.Muted with { A = (rank - 0.75f) * 4 * fade });
            }
        }
        // Where it was when it was opened
        var first = (float)((dial.FirstValue - scale.Middle) * wide);
        if (Math.Abs(first) > box * 0.5f + 3 && Math.Abs(first) < half)
            batch.Rect(Sharp(center + first), Sharp(y + ScaleH) - Sharp(12), thin * 2, Sharp(12), Theme.Ink with { A = 0.7f * Math.Min(1, (half - Math.Abs(first)) / 30) });
        if (isHeld)
            Quad3d.Round(on, Theme.Accent with { A = 0.35f }, center, y + ScaleH * 0.5f, 1, box + 8, ScaleH + 8, 9, 0);
        Quad3d.Round(on, Theme.Accent, center, y + ScaleH * 0.5f, 1, box, ScaleH, 6, 0);
        text.Draw(batch, number, center - numberW * 0.5f, y + (ScaleH - text.LineH) * 0.5f, new Color(0.04f, 0.05f, 0.11f));
    }
}
