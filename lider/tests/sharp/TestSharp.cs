// Raising the text density makes the layer textures of the window's board an integer multiple, keeps the columns and line height in the window unchanged, and draws characters more finely in the same places.
// Even on a board with raised density, redrawing only the band of the typed line and scrolling give the same pixels as a board drawn fully from scratch.
using Lub;
using LiderCore;
using LiderEditor;

class TestSharp : IGame
{
    Lider lider = new Lider { };
    const int Density = 2;
    int frames = 0;
    bool failed = false;
    MonoText? text = null;
    MonoText? coarse = null;
    Document? doc = null;
    PanelView? low = null;
    PanelView? part = null;
    PanelView? full = null;
    TraceLog log = new TraceLog { };
    int lastVersion = -1;
    int step = 0;
    int rounds = 0;
    List<TextureRef> targets = [];
    List<string> queues = [];
    List<int> hashes = [];
    List<int> widths = [];
    List<int> rights = [];
    int pending = 0;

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
        Check(frames < 1200, "the readback did not arrive");
        if (step == 0)
        {
            Check(PanelView.DensityFor(720) == 1, "720p should not raise the density");
            Check(PanelView.DensityFor(1080) == 2, "1080p should double the density");
            Check(PanelView.DensityFor(2160) == 3, "2160p should triple the density");
            Check(PanelView.DensityFor(8640) == 3, "the density should be capped");
            var ttf = "data/UDEVGothic-Regular.ttf";
            var c = MonoText.Make("test_sharp_coarse", ttf, 15);
            coarse = c;
            var t = MonoText.Make("test_sharp_fine", ttf, 15, Density);
            text = t;
            Check(Math.Abs(t.CellW - c.CellW) < 0.001f, $"the cell width changed: {t.CellW} {c.CellW}");
            Check(Math.Abs(t.LineH - c.LineH) < 0.001f, $"the line height changed: {t.LineH} {c.LineH}");
            Document.Boot(c.CellW, c.LineH);
            var d = Document.Open(Options.TestFile) ?? throw new Exception("no open");
            doc = d;
            d.MoveTo(1, Utf8.Bytes(d.Text(1)));
            low = PanelView.Make("test_sharp_low", d.Id);
            part = PanelView.Make("test_sharp_partial", d.Id);
            step = 1;
            return;
        }
        EditorHost.Step();
        var lowNow = low ?? throw new Exception("no low");
        var docNow = doc ?? throw new Exception("no doc");
        _ = lowNow.Prepare(docNow, coarse ?? throw new Exception("no coarse"), log);
        var partNow = part ?? throw new Exception("no part");
        var textNow = text ?? throw new Exception("no text");
        _ = partNow.Prepare(docNow, textNow, log);
        if (full is { } f) _ = f.Prepare(docNow, textNow, log);
        if (step == 1)
        {
            // Draw until the glyph atlas is complete, and redraw on the frame where the atlas arrives
            var stable = textNow.Version == lastVersion;
            lastVersion = textNow.Version;
            if (!stable)
                return;
            var faceTexture = lowNow.FaceTexture ?? throw new Exception("no face texture");
            var ft = partNow.FaceTexture ?? throw new Exception("no face texture");
            Want([faceTexture, ft]);
            step = 2;
            return;
        }
        if (pending > 0)
        {
            Poll();
            return;
        }
        if (step == 2)
        {
            Check(widths[0] == PanelView.BasePxW, $"the coarse texture is {widths[0]} wide");
            Check(widths[1] == PanelView.BasePxW * Density, $"the fine texture is {widths[1]} wide");
            Check(rights[0] > 40, "the coarse panel drew nothing");
            // The character at the right edge appears in the same place (doubled in texture px, off by a few px due to differences in glyph shapes)
            Check(Math.Abs(rights[1] - rights[0] * Density) <= 6, $"text ends at {rights[1]} and {rights[0]}");
            docNow.Type("1");
            EditorHost.Step();
            _ = partNow.Prepare(docNow, textNow, log);
            Check(partNow.RedrawnLines == 1, $"typing one character redrew {partNow.RedrawnLines} lines (-1 is all)");
            var fullNow = PanelView.Make("test_sharp_full", docNow.Id);
            full = fullNow;
            _ = fullNow.Prepare(docNow, textNow, log);
            Compare();
            step = 3;
            return;
        }
        if (step == 3)
        {
            Same("typing");
            var top = EditorHost.FirstLine(docNow.Id);
            EditorHost.Scroll(docNow.Id, -1.3f);
            EditorHost.Step();
            _ = partNow.Prepare(docNow, textNow, log);
            Check(EditorHost.FirstLine(docNow.Id) > top, "scrolling did not move the view");
            Check(partNow.RedrawnLines >= 0, "scrolling redrew everything");
            var fullNow = PanelView.Make("test_sharp_scrolled", docNow.Id);
            full = fullNow;
            _ = fullNow.Prepare(docNow, textNow, log);
            Compare();
            step = 4;
            return;
        }
        Same("scrolling");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Compare()
    {
        var p = part ?? throw new Exception("no part");
        var faceTexture = p.FaceTexture ?? throw new Exception("no face texture");
        var f = full ?? throw new Exception("no full");
        var ft = f.FaceTexture ?? throw new Exception("no face texture");
        var frontTexture = p.FrontTexture ?? throw new Exception("no front texture");
        var frontTextureNow = f.FrontTexture ?? throw new Exception("no front texture");
        var backTexture = p.BackTexture ?? throw new Exception("no back texture");
        var bt = f.BackTexture ?? throw new Exception("no back texture");
        Want([faceTexture, ft, frontTexture, frontTextureNow, backTexture, bt]);
    }

    void Same(string after)
    {
        for (var i = 0; i < hashes.Count; i += 2)
            Check(hashes[i] == hashes[i + 1], $"layer {i / 2} differs after {after}");
    }

    void Want(List<TextureRef> textures)
    {
        rounds++;
        targets = textures;
        queues = [];
        hashes = [];
        widths = [];
        rights = [];
        for (var i = 0; i < targets.Count; i++)
        {
            queues.Add($"test_sharp_rb_{rounds}_{i}");
            hashes.Add(0);
            widths.Add(0);
            rights.Add(0);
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
        var right = 0;
        for (var y = 0; y < read.Height; y++)
            for (var x = 0; x < read.Width; x++)
            {
                var a = read.Pixels.At(y * read.Stride + x * 4 + 3);
                hash = hash * 31 + a;
                if (a > 0 && x > right)
                    right = x;
            }
        hashes[i] = hash == 0 ? 1 : hash;
        widths[i] = read.Width;
        rights[i] = right;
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
