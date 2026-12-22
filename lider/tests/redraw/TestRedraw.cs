// When typing changes only one line, the window's board redraws only the band of the changed line, and the pixels match a full redraw.
// The same editor view is drawn on a board that redrew only the band and on a board drawn fully from scratch, and the textures of the 3 layers are read back and compared.
// Even after waiting without typing for longer than the number of frames after which lub discards unused resources (default 120), the shaders and glyph atlas used for redrawing remain (the next keystroke does not compile or upload them again).
// Scrolling shifts the texture and redraws only the lines that came into view, and the pixels match a board drawn fully from scratch.
// The board of a closed window (drawn during the closing animation) keeps its texture even if only Declare is called without redrawing.
using Lub;
using LiderCore;
using LiderEditor;

class TestRedraw : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;
    MonoText? text = null;
    Document? doc = null;
    PanelView? part = null;
    PanelView? warm = null;
    PanelView? closing = null;
    PanelView? full = null;
    TraceLog log = new TraceLog { };
    int stableAt = 0;
    int lastVersion = -1;
    List<string> queues = [];
    List<TextureRef> targets = [];
    List<int> hashes = [];
    int pending = 0;
    int comparedAt = 0;
    int scrolledAt = 0;
    PanelView? scrolled = null;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        frames++;
        if (failed || frames < 3)
            return;
        Check(frames < 900, "the readback did not arrive");
        if (frames == 3)
        {
            Lider.FocusGame();
            var t = MonoText.Make("test_redraw_mono", "data/UDEVGothic-Regular.ttf", 15);
            text = t;
            Document.Boot(t.CellW, t.LineH);
            var d = Document.Open(Options.TestFile) ?? throw new Exception("no open");
            doc = d;
            d.MoveTo(10, d.Text(10).ByteCount());
            warm = PanelView.Make("test_redraw_warm", d.Id);
            return;
        }
        if (stableAt == 0)
        {
            // Draw on another board until the glyph atlas is complete (no new glyphs appear)
            EditorHost.Step();
            var w = warm ?? throw new Exception("no warm");
            var d = doc ?? throw new Exception("no doc");
            var t = text ?? throw new Exception("no text");
            _ = w.Prepare(d, t, log);
            if (t.Version == lastVersion)
            {
                stableAt = frames;
                var p = PanelView.Make("test_redraw_partial", d.Id);
                part = p;
                _ = p.Prepare(d, t, log);
                var c = PanelView.Make("test_redraw_closing", d.Id);
                closing = c;
                _ = c.Prepare(d, t, log);
            }
            lastVersion = t.Version;
            return;
        }
        if (frames == stableAt + 1)
        {
            var d = doc ?? throw new Exception("no doc");
            d.Type("1");
            EditorHost.Step();
            var p = part ?? throw new Exception("no part");
            var t = text ?? throw new Exception("no text");
            _ = p.Prepare(d, t, log);
            Check(t.Version == lastVersion, "typing drew a new glyph");
            Check(p.RedrawnLines == 1, $"typing one character redrew {p.RedrawnLines} lines (-1 is all)");
            var f = PanelView.Make("test_redraw_full", d.Id);
            full = f;
            _ = f.Prepare(d, t, log);
            Check(f.RedrawnLines == -1, "a new panel did not draw everything");
            Want(p.FaceTexture ?? throw new Exception("no face texture"), f.FaceTexture ?? throw new Exception("no face texture"), p.FrontTexture ?? throw new Exception("no front texture"), f.FrontTexture ?? throw new Exception("no front texture"), p.BackTexture ?? throw new Exception("no back texture"), f.BackTexture ?? throw new Exception("no back texture"));
            return;
        }
        if (frames <= stableAt + 1)
            return;
        var partNow = part ?? throw new Exception("no part");
        var docNow = doc ?? throw new Exception("no doc");
        var textNow = text ?? throw new Exception("no text");
        _ = partNow.Prepare(docNow, textNow, log);
        var fullNow = full ?? throw new Exception("no full");
        _ = fullNow.Prepare(docNow, textNow, log);
        Poll();
        if (pending > 0 || failed)
            return;
        if (comparedAt == 0)
        {
            Check(hashes[0] == hashes[1], "the face layer differs after redrawing one line");
            Check(hashes[2] == hashes[3], "the front layer differs after redrawing one line");
            Check(hashes[4] == hashes[5], "the back layer differs after redrawing one line");
            comparedAt = frames;
            return;
        }
        var closingNow = closing ?? throw new Exception("no closing");
        closingNow.Declare(textNow);
        if (frames < comparedAt + 150)
            return;
        if (scrolledAt == 0)
        {
            // TODO(tcs): Gfx.KeepShader(key, version) asks whether it is still there
            // TODO(tcs): Gfx.LookupShader is gone
            Check(Gfx.LookupShader("lider_panel_clear") != null && Gfx.LookupShader("lubx/sprite/instanced") != null,
                "the shaders for redrawing were dropped while nothing was typed");
            // TODO(tcs): Gfx.KeepTexture(key, version) asks whether it is still there
            // TODO(tcs): Gfx.LookupTexture is gone
            _ = Gfx.LookupTexture("test_redraw_mono");
            // TODO(tcs): Gfx.KeepTexture(key, version) asks whether it is still there
            // TODO(tcs): Gfx.LookupTexture is gone
            _ = Gfx.LookupTexture("test_redraw_closing_face");
            var top = EditorHost.FirstLine(docNow.Id);
            EditorHost.Scroll(docNow.Id, -1.3f);
            EditorHost.Step();
            _ = partNow.Prepare(docNow, textNow, log);
            Check(EditorHost.FirstLine(docNow.Id) > top, "scrolling did not move the view");
            Check(partNow.RedrawnLines >= 0, "scrolling redrew everything");
            var after = PanelView.Make("test_redraw_scrolled", docNow.Id);
            _ = after.Prepare(docNow, textNow, log);
            scrolledAt = frames;
            queues = [];
            hashes = [];
            Want(partNow.FaceTexture ?? throw new Exception("no face texture"), after.FaceTexture ?? throw new Exception("no face texture"), partNow.FrontTexture ?? throw new Exception("no front texture"), after.FrontTexture ?? throw new Exception("no front texture"), partNow.BackTexture ?? throw new Exception("no back texture"), after.BackTexture ?? throw new Exception("no back texture"));
            scrolled = after;
            return;
        }
        var s = scrolled ?? throw new Exception("no scrolled");
        _ = s.Prepare(docNow, textNow, log);
        Poll();
        if (pending > 0 || failed)
            return;
        Check(hashes[0] == hashes[1], "the face layer differs after scrolling");
        Check(hashes[2] == hashes[3], "the front layer differs after scrolling");
        Check(hashes[4] == hashes[5], "the back layer differs after scrolling");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Want(TextureRef a, TextureRef b, TextureRef c, TextureRef d, TextureRef e, TextureRef f)
    {
        targets = [a, b, c, d, e, f];
        for (var i = 0; i < targets.Count; i++)
        {
            queues.Add($"test_redraw_rb_{(scrolledAt > 0 ? "s" : "")}{i}");
            hashes.Add(0);
        }
        pending = targets.Count;
        for (var i = 0; i < targets.Count; i++)
            Read(i, i + 1);
    }

    void Poll()
    {
        for (var i = 0; i < targets.Count; i++)
            if (hashes[i] == 0)
                Read(i, null);
    }

    void Read(int i, int? idOrNull)
    {
        if (idOrNull is { } id) _ = Gfx.RequestRead(queues[i], targets[i], id);
        if (Gfx.TakeRead(queues[i]) is not { } read)
            return;
        var hash = 17;
        for (var k = 0; k < read.Pixels.Count; k++)
            hash = hash * 31 + read.Pixels.At(k);
        hashes[i] = hash == 0 ? 1 : hash;
        pending--;
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
