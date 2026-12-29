// The handles of an open value: where they are on the display, and their picture.
// They are drawn in px of the display and not in the space, so that thin lines stay sharp and nothing of them leaves the display.
// A length is in px of the text of the code windows, which is Zoom px of the display.
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

// What can be pressed: the scale of a number, the arrows of a vector, the rings of a rotation, the square and the bands of a color, and what the value was before.
// The small picture around arrows and rings only takes the wheel, and the board around all of them only covers the code behind it
enum SpotKind { Scale, Arrow, Ring, Square, Hue, Alpha, Before, Picture, Board }

// Nth is the dial that it belongs to, or the axis of a ring
record struct Spot(SpotKind Kind, int Nth, PixelRect At);

// What is pulled now
class Pull
{
    public required Spot Spot;
    // The number that it changes (null: all numbers of a color or a quaternion), and the hand if that is at a ring
    public required Dial? Dial;
    public required RingHand? Hand;
    // The line and the number of the text when it was taken, and where in the line the text stands that is written anew
    public required LineValues Was;
    public required int Change;
    public required int Start;
    // Whether it ever had another number since then: the game runs the text of the window from there on. And the names to which its line gave one (LineValues.ChangedFrom)
    public bool IsChanged = false;
    public List<string> Changed = [];
    // Whether the window of lider had the focus of the system in the last frame
    public bool HadFocus = false;

    // Whether it goes on at the edge of the display. The mouse is hidden meanwhile, and stays where it is
    public bool IsEndless() => Spot.Kind == SpotKind.Scale || Spot.Kind == SpotKind.Arrow || Spot.Kind == SpotKind.Ring;
}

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
    // Beside a small picture, or above it if there are no numbers beside it
    const float RowsW = 256;
    const float PartH = 36;
    const float NameH = 22;
    // To the edge of the display
    const float Margin = 8;

    public float Zoom = 1;
    public List<Spot> Spots = [];
    List<SeenScale> scales = [];
    ColorView colors = new ColorView { };
    public PictureView Picture = new PictureView { };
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
    public void Place(Stage stage, Window window, OpenValue? value, Pull? pull, float dt)
    {
        Zoom = Math.Max(0.5f, (PxOf(stage, window, 0, 100).Y - PxOf(stage, window, 0, 0).Y) / 100);
        w = stage.Eye.DisplayW / Zoom;
        h = stage.Eye.DisplayH / Zoom;
        Spots = [];
        board = null;
        if (value is not { } open)
        {
            Clear();
            return;
        }
        while (scales.Count < open.Dials.Count)
            scales.Add(new SeenScale { Middle = open.Dials[scales.Count].Value, Digits = open.Dials[scales.Count].Digits });
        for (var i = 0; i < open.Dials.Count; i++)
        {
            // Of what a scale is away from its dial, 0.3 are gone after a sixtieth of a second
            var part = 1 - Math.Pow(0.7f, dt * 60);
            scales[i].Middle += (open.Dials[i].Value - scales[i].Middle) * (IsPulled(pull, open.Dials[i]) ? 1 : part);
            scales[i].Digits += (open.Dials[i].Digits - scales[i].Digits) * part;
        }
        if (BoardAt(stage, open) is not { } at)
            return;
        board = at;
        if (open.Picked is { } shades)
            ColorView.Place(Spots, at, shades);
        for (var i = 0; i < open.Dials.Count; i++)
        {
            var row = RowOf(at, open, i);
            if (open.Dials[i].Text != open.Dials[i].First)
                Spots.Add(new Spot(SpotKind.Before, i, RectOf(row.Before.X - 2, row.Before.Y - 4, 62, 26)));
            Spots.Add(new Spot(SpotKind.Scale, i, open.HasPicture() ? RectOf(at.X + PictureView.Px + 20, row.Y - 6, 192, PartH) : RectOf(at.X, row.Y - 4, BoardW, RowH - 22)));
        }
        if (open.HasPicture())
        {
            var picture = RectOf(at.X + 8, at.Y + at.H - 8 - PictureView.Px, PictureView.Px, PictureView.Px);
            Picture.Place(picture, open, pull, dt);
            if (open.Turn is { } turn && turn.Text() != turn.First)
                Spots.Add(new Spot(SpotKind.Before, 0, RectOf(at.X + 36, at.Y, at.W - 36, NameH + 6)));
            Spots.Add(new Spot(SpotKind.Picture, 0, picture));
        }
        Spots.Add(new Spot(SpotKind.Board, 0, at));
    }

    // Another value was opened, or none is
    public void Clear()
    {
        Spots = [];
        scales = [];
        Picture.Clear();
    }

    // Where the scale of number nth is: its middle, how far it is seen to each side, and its upper edge. And where stands what the number was before
    static (float X, float Half, float Y, Vec2 Before) RowOf(PixelRect at, OpenValue value, int nth)
    {
        if (!value.HasPicture())
            return (at.X + BoardW * 0.5f, BoardW * 0.5f - 8, at.Y + 26, new Vec2(at.X + BoardW - 68, at.Y + 3));
        var left = at.X + PictureView.Px + 20;
        var top = at.Y + 46 + nth * PartH;
        return (left + 102, 88, top, new Vec2(left + 196, top + 3));
    }

    static Vec2 SizeOf(OpenValue value) => value.Kind switch
    {
        ValueKind.Color => new Vec2(BoardW, ColorView.H),
        ValueKind.Quaternion => new Vec2(PictureView.Px + 16, PictureView.Px + 16 + NameH),
        ValueKind.Vector or ValueKind.Angle => new Vec2(PictureView.Px + 16 + RowsW, PictureView.Px + 16),
        _ => new Vec2(BoardW, RowH),
    };

    static bool IsPulled(Pull? pull, Dial dial) => pull is { } now && now.Dial == dial;

    public static PixelRect RectOf(float x, float y, float w, float h) => new PixelRect { X = x, Y = y, W = w, H = h };

    // Below the value, or above it where the display ends. null if the value is rolled out of its window
    PixelRect? BoardAt(Stage stage, OpenValue value)
    {
        var view = value.Doc.View;
        var line = value.Place.Line;
        var x = view.ColX(line, value.Start + 1) - (value.Place.IsColor ? DocView.SquareCells * view.Metrics.CellW : 0);
        if (line < view.FirstVisibleLine() || line > view.LastVisibleLine() || x < view.GutterWidth() || x > value.Window.PxW)
            return null;
        var below = PxOf(stage, value.Window, x, view.LineY(line) + view.LineHeight()) / Zoom;
        var size = SizeOf(value);
        var top = below.Y + 6;
        if (top + size.Y > h - Margin)
            top -= size.Y + 40;
        return RectOf(Math.Max(Margin, Math.Min(w - size.X - Margin, below.X - (value.Place.IsColor ? 10 : 60))), Math.Max(Margin, top), size.X, size.Y);
    }

    // What is at the px of the display (null if there is nothing)
    public Spot? At(Vec2 px)
    {
        var at = px / Zoom;
        // An arrow may reach out of its picture
        if (board != null && Picture.At(at) is { } nth)
            return new Spot(Picture.Handles[nth].Behind.Count > 0 ? SpotKind.Ring : SpotKind.Arrow, nth, RectOf(at.X, at.Y, 0, 0));
        return Spots.FirstOrNull(spot => spot.At.Contains(at.X, at.Y));
    }

    // ---- The picture

    // Outside of the pass to the display
    public void Prepare(MonoText text, MonoText small)
    {
        batch.Ensure();
        Picture.Ensure(w, h);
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
            var left = view.SquareX(place.Line, view.Doc.ValuesOf(place.Line).Colors[place.Nth]);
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

    // lit is what is pulled, or what the mouse is on
    public void Draw(OpenValue value, Pull? pull, Spot? lit, MonoText text, MonoText small)
    {
        if (board is not { } at)
            return;
        Plate(at);
        if (value.Picked is { } shades)
        {
            text.Draw(batch, value.Name, at.X + 10, at.Y + 6, Theme.Muted, 0, at.X + BoardW - 118);
            colors.Draw(batch, at, shades);
            return;
        }
        int? handle = lit is { } one && (one.Kind == SpotKind.Arrow || one.Kind == SpotKind.Ring) ? one.Nth : null;
        if (value.HasPicture())
            Picture.Draw(on, batch, text, value, pull, handle);
        if (value.Turn is { } turn)
            DrawTurn(at, value, turn, handle, pull != null, text);
        else if (value.HasPicture())
            text.Draw(batch, value.Name, at.X + PictureView.Px + 20, at.Y + 10, Theme.Muted, 0, at.X + at.W - 10);
        else
            text.Draw(batch, value.Name, at.X + 8, at.Y + 3, Theme.Muted, 0, at.X + BoardW - 74);
        for (var i = 0; i < value.Dials.Count; i++)
        {
            var dial = value.Dials[i];
            var row = RowOf(at, value, i);
            if (value.Kind == ValueKind.Vector)
                text.Draw(batch, PictureView.NameOf(i), at.X + PictureView.Px + 20, row.Y + 3, PictureView.InkOf(i));
            // What the number was when it was opened, if it is another now
            if (dial.Text != dial.First)
                text.Draw(batch, $"←{NumberText.Fixed(dial.FirstValue, NumberText.DigitsOf(dial.First))}", row.Before.X, row.Before.Y, Theme.Muted, 0, row.Before.X + 60);
            DrawScale(dial, scales[i], IsPulled(pull, dial), row.X, row.Half, row.Y, text, small);
        }
        if (value.Kind == ValueKind.Angle)
            text.Draw(batch, DegreesOf((float)value.Dials[0].Value, value.Dials[0].Finer), at.X + PictureView.Px + 108, at.Y + 46 + PartH, Theme.Muted);
    }

    // The name of a quaternion, and beside it how far this pull went, or what its numbers were when it was opened
    void DrawTurn(PixelRect at, OpenValue value, Turning turn, int? ring, bool isHeld, MonoText text)
    {
        var isTurned = ring != null && (isHeld || turn.Finer != 0);
        var beside = isTurned ? DegreesOf(isHeld ? turn.Turned : 0, turn.Finer) : turn.Text() != turn.First ? $"←{turn.First}" : "";
        var from = Math.Max(at.X + 40, at.X + at.W - 10 - Cells.Before(beside, beside.ByteCount()) * text.CellW);
        text.Draw(batch, value.Name, at.X + 10, at.Y + 4, Theme.Muted, 0, from - 6);
        text.Draw(batch, beside, from, at.Y + 4, isTurned && ring is { } axis ? PictureView.InkOf(axis) : Theme.Muted, 0, at.X + at.W - 4);
    }

    // With as many digits as the wheel has made it finer
    static string DegreesOf(float radians, int finer)
    {
        var degrees = radians * 180 / Math.PI;
        return finer <= 0 ? $"{degrees:F0}°" : finer == 1 ? $"{degrees:F1}°" : $"{degrees:F2}°";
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
