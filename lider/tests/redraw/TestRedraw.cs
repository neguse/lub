// When typing changes only one line, the window's board redraws only the band of the changed line, and the pixels match a full redraw.
// The same editor view is drawn on a board that redrew only the band and on a board drawn fully from scratch, and the textures of the layers are read back and compared.
// Even after waiting without typing for longer than the number of frames after which lub discards unused resources (default 120), a scroll still redraws only a part.
// Scrolling shifts the texture and redraws only the lines that came into view, and the pixels match a board drawn fully from scratch.
// Nothing is left of the last line of the file when it goes, also while it is out of sight, nor at the old place of a line without text when the view scrolls sideways.
// A notice and an error are drawn as soon as they come and are gone as soon as they go, and the one does not hide the other.
// The text gets lower for them, and nothing of a line that is out of sight then shows behind them, nor its value.
// The value stands two characters behind the text as the editor draws it, also when a tab is in that.
// Nothing of a line shows on a question that covers it: neither the text, nor that it has changed, nor the red of an error, nor its value, nor the cursor.
// The board of a closed window (drawn during the closing animation) keeps its texture even if only Declare is called without redrawing.
using Lub;
using Lubx;
using LiderCore;
using LiderEditor;

// What the test draws with, and the boards that all show the same file
class Drawing
{
    public required MonoText Text;
    public required Document Doc;
    // Draws until the glyph atlas has every character
    public required PanelView Warm;
    // Redraws only the lines that changed
    public required PanelView Part;
    // Is drawn once and then only declared, as the board of a window that closes
    public required PanelView Closing;
    // A texture that is dropped and declared again is another one
    public TextureRef? ClosingFace = null;
    // The board of this round that is drawn from scratch
    public PanelView? Whole = null;
}

class TestRedraw : IGame
{
    // More frames than lub keeps what is not declared
    const int LongTime = 150;

    LiderTest lider = new LiderTest { };
    TextureReads reads = new TextureReads { Key = "test_redraw" };
    TraceLog log = new TraceLog { };
    Drawing? made = null;
    int frames = 0;
    int lastVersion = -1;
    int typedAt = 0;
    int comparedAt = 0;
    int scrolledAt = 0;
    // How often the board has got something else to show since then, and the layer that tells notices and errors when it had both
    int told = 0;
    Picture withBoth = new Picture(0, 0, 0, 0);
    // What the eye sees of the question over a line with much on it, and over the same without, and where the errors are told in it (px)
    TextureRef? overChange = null;
    TextureRef? overPlain = null;
    float bandTop = 0;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed || frames < 3)
            return;
        Test.Check(frames < 900, "the readback did not arrive");
        if (made is not { } drawing)
        {
            made = Make();
            return;
        }
        var text = drawing.Text;
        var doc = drawing.Doc;
        var part = drawing.Part;
        if (typedAt == 0)
        {
            Ed.Step();
            Ed.Prepare(drawing.Warm, text, log);
            // One more frame without a new glyph, and the atlas is complete
            if (text.Version == lastVersion)
            {
                Ed.Prepare(part, text, log);
                Ed.Prepare(drawing.Closing, text, log);
                drawing.ClosingFace = drawing.Closing.FaceTexture;
                typedAt = frames + 1;
            }
            lastVersion = text.Version;
            return;
        }
        if (frames == typedAt)
        {
            Ed.Put(doc, "1");
            Ed.Step();
            Ed.Prepare(part, text, log);
            Test.Check(text.Version == lastVersion, "typing drew a new glyph");
            Test.Check(part.RedrawnLines == 1, $"typing one character redrew {part.RedrawnLines} lines (-1 is all)");
            CompareWithWhole(drawing, "test_redraw_full");
            return;
        }
        if (comparedAt > 0)
            drawing.Closing.Declare(text);
        Ed.Prepare(part, text, log);
        if (drawing.Whole is { } whole)
            Ed.Prepare(whole, text, log);
        if (!reads.Done())
            return;
        if (comparedAt == 0)
        {
            reads.CheckLayers("redrawing one line");
            comparedAt = frames;
        }
        else if (scrolledAt == 0 && frames >= comparedAt + LongTime)
        {
            Test.Check(drawing.Closing.FaceTexture == drawing.ClosingFace, "the textures of a panel kept by Declare were dropped");
            var top = Ed.FirstLine(doc.View);
            Ed.Scroll(doc.View, -1.3f);
            Ed.Step();
            Ed.Prepare(part, text, log);
            Test.Check(Ed.FirstLine(doc.View) > top, "scrolling did not move the view");
            Test.Check(part.RedrawnLines >= 0, "scrolling redrew everything");
            CompareWithWhole(drawing, "test_redraw_scrolled");
            scrolledAt = frames;
        }
        else if (scrolledAt > 0)
            TellNext(drawing);
    }

    void TellNext(Drawing drawing)
    {
        var part = drawing.Part;
        switch (told)
        {
            case 0:
                reads.CheckLayers("scrolling");
                part.Fields = [new FieldValue { Line = Ed.LastLine(drawing.Doc.View) - 1, Text = "7", Path = "Target.Low" }];
                break;
            case 1:
                reads.CheckLayers("a value came");
                CheckValue(drawing);
                part.Notices = ["a notice", "a notice too"];
                break;
            case 2:
                reads.CheckLayers("two notices came");
                Test.Check(Ed.LastLine(drawing.Doc.View) < part.Fields[0].Line, $"the text did not get lower for the notices: line {Ed.LastLine(drawing.Doc.View)} is seen");
                part.Errors = [new BuildError("Target.cs", 3, 1, "an error")];
                part.ErrorsVersion++;
                break;
            case 3:
                reads.CheckLayers("an error came");
                withBoth = reads.At(TextureReads.Cover);
                part.Notices = [];
                break;
            case 4:
                reads.CheckLayers("the notices went");
                Test.Check(reads.At(TextureReads.Cover) != withBoth, "the error hides the notices");
                part.Errors = [];
                part.ErrorsVersion++;
                break;
            case 5:
                reads.CheckLayers("the error went");
                CheckValue(drawing);
                TypeTab(drawing);
                break;
            case 6:
                reads.CheckLayers("a tab came");
                part.Fields = [];
                // The last lines have the view for themselves. The first of the empty ones stays as it is from here on
                TypeAtEnd(drawing, "\n\n\n// the last line");
                Ed.ScrollToTop(drawing.Doc.View, Ed.LineCount(drawing.Doc.View) - 3);
                break;
            case 7:
                reads.CheckLayers("the end of the file came");
                Ed.Select(drawing.Doc.View, Ed.LineCount(drawing.Doc.View) - 1, 1, Ed.LineCount(drawing.Doc.View), 100);
                Ed.Put(drawing.Doc, "");
                Ed.Step();
                break;
            case 8:
                reads.CheckLayers("the last line went");
                // The text ends higher than the texture, with the last line at its end
                part.Errors = [new BuildError("Target.cs", 3, 1, "an error"), new BuildError("Target.cs", 4, 1, "an error"), new BuildError("Target.cs", 5, 1, "an error")];
                part.ErrorsVersion++;
                TypeAtEnd(drawing, "\n// the last line");
                Ed.ScrollToTop(drawing.Doc.View, 1);
                Ed.Prepare(part, drawing.Text, log);
                Ed.ScrollToTop(drawing.Doc.View, Ed.LineCount(drawing.Doc.View) - Ed.LastLine(drawing.Doc.View) + 2);
                break;
            case 9:
                reads.CheckLayers("errors came at the end of the file");
                Ed.Scroll(drawing.Doc.View, 1);
                Ed.Prepare(part, drawing.Text, log);
                Test.Check(part.RedrawnLines >= 0 && Ed.LastLine(drawing.Doc.View) < Ed.LineCount(drawing.Doc.View), $"scrolling up redrew {part.RedrawnLines} lines (-1 is all), and line {Ed.LastLine(drawing.Doc.View)} is seen");
                Ed.Select(drawing.Doc.View, Ed.LineCount(drawing.Doc.View) - 1, 1, Ed.LineCount(drawing.Doc.View), 100);
                Ed.Put(drawing.Doc, "");
                Ed.Scroll(drawing.Doc.View, -1);
                break;
            case 10:
                Test.Check(part.RedrawnLines >= 0, "scrolling back down redrew everything");
                reads.CheckLayers("the last line went while it was out of sight");
                part.Errors = [];
                part.ErrorsVersion++;
                TypeAtEnd(drawing, $"\n\n//{Lists.Repeat(" longer than the view", 8).Join("")}");
                Test.Check(Ed.TextX(drawing.Doc.View) < 0, "the view did not scroll sideways");
                break;
            case 11:
                reads.CheckLayers("scrolling sideways");
                Ed.ScrollToTop(drawing.Doc.View, 1);
                drawing.Doc.MoveTo(1, 0);
                Ed.Put(drawing.Doc, "1");
                Ed.Step();
                Ed.AskDelete(drawing.Doc.View);
                told++;
                return;
            case 12:
                AskOverChange(drawing);
                return;
            case 13:
                Test.Check(reads.At(0).InkEnd > 0 && reads.At(0) == reads.At(1), "the line behind the question shows on it");
                reads.Ask([TextureReads.Drawn(overChange), TextureReads.Drawn(overPlain)], new PixelRect { X = 0, Y = bandTop, W = PanelView.BasePxW, H = PanelView.BasePxH });
                told++;
                return;
            default:
                Test.Check(reads.At(0).InkEnd > 0 && reads.At(0) == reads.At(1), "the value of a line that is out of sight shows behind the error");
                Test.Pass();
                return;
        }
        told++;
        Ed.Prepare(part, drawing.Text, log);
        CompareWithWhole(drawing, $"test_redraw_told{told}");
    }

    // Types text at the end of the file
    static void TypeAtEnd(Drawing drawing, string text)
    {
        var view = drawing.Doc.View;
        Ed.Focus(view);
        Ed.SetCursor(view, Ed.LineCount(view), 1000);
        Ed.Put(drawing.Doc, text);
        Ed.Step();
    }

    // Draws the question over a line that has changed and has an error, a value and the cursor, and over the same line with nothing of that, when the glyph atlas has the characters of the question.
    // The first one also has a value where the error is told
    void AskOverChange(Drawing drawing)
    {
        var text = drawing.Text;
        var doc = drawing.Doc;
        var isComplete = text.Version == lastVersion;
        lastVersion = text.Version;
        if (!isComplete)
            return;
        Test.Check(doc.LineChanged(1), "the line behind the question did not change");
        var last = Ed.LastLine(doc.View);
        var over = PanelView.Make("test_redraw_over_changed", doc);
        over.Errors = [new BuildError("Target.cs", 2, 1, "an error")];
        over.Fields = [new FieldValue { Line = 2, Text = "7", Path = "Target.Low" }, new FieldValue { Line = last, Text = "7", Path = "Target.Low" }];
        Ed.Prepare(over, text, log);
        Test.Check(Ed.LineY(doc.View, last) >= doc.View.SizeY && Ed.LineY(doc.View, last) < PanelView.BasePxH - 8, $"line {last} is not behind the error");
        Ed.Type("n");
        Ed.Prepare(drawing.Part, text, log);
        // The line of the cursor stands out only where the keys go
        Test.Check(drawing.Part.RedrawnLines == 1, $"a question that goes redrew {drawing.Part.RedrawnLines} lines (-1 is all)");
        Ed.Ctrl(Key.Z);
        _ = doc.Sync();
        Test.Check(!doc.LineChanged(1), "undo did not take the change back");
        doc.MoveTo(1, 0);
        Ed.Step();
        Ed.ScrollToTop(doc.View, 1);
        Ed.AskDelete(doc.View);
        var plain = PanelView.Make("test_redraw_over_plain", doc);
        // The same is told at the bottom, but of no line
        plain.Errors = [new BuildError("Target.cs", 0, 0, "2: an error")];
        Ed.Prepare(plain, text, log);
        // The question covers everything above line 3
        var eye = new Eye { };
        eye.Stand(PanelView.BasePxW, PanelView.BasePxH);
        var end = eye.PxOf(eye.World, eye.Around().At(0, over.YAt(0, 1, Ed.LineY(doc.View, 3)), Space.R)).Y;
        bandTop = eye.PxOf(eye.World, eye.Around().At(0, over.YAt(0, 1, doc.View.SizeY), Space.R)).Y + 1;
        overChange = Seen(over, eye, "test_redraw_seen_changed", Ed.LineY(doc.View, 2));
        overPlain = Seen(plain, eye, "test_redraw_seen_plain", null);
        reads.Ask([TextureReads.Drawn(overChange), TextureReads.Drawn(overPlain)], new PixelRect { X = 0, Y = 0, W = PanelView.BasePxW, H = (int)end });
        told++;
    }

    // The board as the eye sees it, with the cursor at that height (none if it is null). Outside of XR the layers would be shifted against each other, and what is behind would show at the edges
    static TextureRef Seen(PanelView board, Eye eye, string key, float? cursor)
    {
        _ = Quad3d.Ensure();
        var target = Assets.RenderTarget(key, PanelView.BasePxW, PanelView.BasePxH, GfxPixelFormat.Rgba8);
        var on = new Canvas(eye.World, eye.Around(), 1);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0, 0) });
        board.Draw(0, 0, 1, on, 0, 0, 0);
        if (cursor is { } y)
            Test.Check(board.DrawCaret(on, 0, 0, 1, 0, 200, y) != null, "there is no cursor behind the question");
        board.DrawCover(0, 0, 1, on, 0);
        Gfx.EndPass();
        return target;
    }

    Drawing Make()
    {
        lider.FocusGame();
        var text = MonoText.Make("test_redraw_mono", "data/UDEVGothic-Regular.ttf", 15);
        var doc = Ed.OpenFile(Options.TestFile, text);
        doc.MoveTo(10, doc.Text(10).ByteCount());
        return new Drawing
        {
            Text = text,
            Doc = doc,
            Warm = PanelView.Make("test_redraw_warm", doc),
            Part = PanelView.Make("test_redraw_partial", doc),
            Closing = PanelView.Make("test_redraw_closing", doc),
        };
    }

    // The value beside its line is to be seen and to be pressed
    void CheckValue(Drawing drawing)
    {
        var view = drawing.Doc.View;
        var line = drawing.Part.Fields[0].Line;
        var body = Ed.Line(view, line);
        var x = Ed.TextX(view) + (Cells.Before(body, body.ByteCount()) + 3) * drawing.Text.CellW;
        var y = Ed.LineY(view, line) + Ed.LineHeight(view) / 2;
        Test.Check(y < view.SizeY && reads.At(TextureReads.Values).InkEnd > 0, $"the value of line {line}, at {y} of {view.SizeY} px, is drawn up to column {reads.At(TextureReads.Values).InkEnd}");
        Test.Check(drawing.Part.ValueAt(x, y) != null, $"the value of line {line} is not found at {x},{y}");
    }

    static void TypeTab(Drawing drawing)
    {
        var view = drawing.Doc.View;
        var line = drawing.Part.Fields[0].Line;
        Ed.SetCursor(view, line, 1);
        Ed.Insert(view, "\t");
        Ed.Step();
        var end = Ed.ColX(view, line, Ed.Line(view, line).ByteCount() + 1) + 2 * drawing.Text.CellW;
        var y = Ed.LineY(view, line) + Ed.LineHeight(view) / 2;
        Test.Check(drawing.Part.ValueAt(end - 6, y) == null && drawing.Part.ValueAt(end + 1, y) != null && drawing.Part.ValueAt(end + 3 * drawing.Text.CellW, y) != null,
            $"the value of a line with a tab does not begin at {end}");
    }

    // Draws another board from scratch and asks for the pixels of it and of the one that redraws a part
    void CompareWithWhole(Drawing drawing, string key)
    {
        var whole = PanelView.Make(key, drawing.Doc);
        whole.Notices = drawing.Part.Notices;
        whole.Errors = drawing.Part.Errors;
        whole.ErrorsVersion = drawing.Part.ErrorsVersion;
        whole.Fields = drawing.Part.Fields;
        Ed.Prepare(whole, drawing.Text, log);
        Test.Check(whole.RedrawnLines == -1, "a new panel did not draw everything");
        drawing.Whole = whole;
        reads.AskLayers(drawing.Part, whole);
    }
}
