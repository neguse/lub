// Pure function test of the font core API (Font.Metrics / Font.Glyph / Font.GlyphMesh / Font.Kern).
// Both rasterization and triangulation are deterministic on the CPU, so it checks not only properties of the values but also that calls agree with each other.
using Lub;

class TestFont : IGame
{
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";
    // A file that is not a font (input of corrupted data)
    const string BogusPath = "TestFont.csproj";

    int step = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    static int Cp(string s) => s.CodeAt(0);

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.02f, 0.03f, 0.04f) });
        Gfx.EndPass();

        // Bytes is a view valid for the frame, so reload it every frame and check in the frame where everything is available
        var ttfFile = Io.LoadBytes(FontPath);
        var bogusFile = Io.LoadBytes(BogusPath);
        if (step == 0)
        {
            Check.That(ttfFile.Status != IoStatus.Error, $"font file missing: {FontPath} {ttfFile.Error ?? "no error"}");
            Check.That(bogusFile.Status != IoStatus.Error, $"bogus file missing: {BogusPath} {bogusFile.Error ?? "no error"}");
            if (ttfFile.Data is not { } ttf || bogusFile.Data is not { } bogus)
                return;
            step = 1;
            RunChecks(ttf, bogus);
            return;
        }
        Check.Pass();
    }

    static void RunChecks(Bytes ttf, Bytes bogus)
    {
        Check.That(ttf.Count > 0, "font file empty");

        var m = Font.Metrics(ttf) ?? throw new Exception("the font has no metrics");
        Check.That(m.Ascent > 0, $"ascent must be positive: {m.Ascent}");
        Check.That(m.Descent < 0, $"descent must be negative: {m.Descent}");

        // bitmap glyph: "い" 32px
        var giOrNull = Font.Glyph(ttf, Cp("い"), 32);
        Check.That(giOrNull != null, "glyph い missing");
        if (giOrNull is not { } gi)
            return;
        Check.That(gi.Width > 0 && gi.Height > 0, "glyph い empty bitmap");
        Check.That(gi.Coverage.Count == gi.Width * gi.Height, "glyph い bytes size mismatch");
        Check.That(gi.Advance > 0, "glyph い advance");
        var pixels = gi.Coverage;
        // Determinism: the same input gives the same shape
        var gi2OrNull = Font.Glyph(ttf, Cp("い"), 32);
        Check.That(gi2OrNull != null, "glyph い missing on the second call");
        if (gi2OrNull is not { } gi2)
            return;
        Check.That(gi2.Width == gi.Width && gi2.Height == gi.Height && gi2.OffsetX == gi.OffsetX && gi2.OffsetY == gi.OffsetY, "glyph い not deterministic");
        var same = gi2.Coverage.Count == pixels.Count;
        for (int i = 0; same && i < pixels.Count; i++)
            same = gi2.Coverage[i] == pixels[i];
        Check.That(same, "glyph い pixels not deterministic");

        // Space glyph: the advance is returned even without a bitmap
        var spOrNull = Font.Glyph(ttf, 0x20, 32);
        Check.That(spOrNull is { } sp && sp.Coverage.Count == 0 && sp.Advance > 0, "space glyph contract");

        // Outside coverage (Arabic script) is null → fallback is the caller's responsibility
        Check.That(Font.Glyph(ttf, 0x0626, 32) == null, "uncovered codepoint must be nil");

        // mesh glyph: "ほ" (has holes and multiple contours)
        var gmOrNull = Font.GlyphMesh(ttf, Cp("ほ"));
        Check.That(gmOrNull != null, "mesh ほ missing");
        if (gmOrNull is not { } gm)
            return;
        Check.That(gm.Mesh.Positions.Count > 0 && gm.Mesh.Indices.Count > 0, "mesh ほ empty");
        Check.That(gm.Mesh.Indices.Count % 3 == 0, "mesh ほ index count not triangles");
        for (int i = 0; i < gm.Mesh.Indices.Count; i++)
        {
            var idx = gm.Mesh.Indices[i];
            Check.That(idx >= 0 && idx < gm.Mesh.Positions.Count, $"mesh ほ index out of range: {idx}");
        }
        for (int i = 0; i < gm.Mesh.Positions.Count; i++)
        {
            var x = gm.Mesh.Positions[i].X;
            var y = gm.Mesh.Positions[i].Y;
            var z = gm.Mesh.Positions[i].Z;
            Check.That(z == 0, "mesh ほ z must be 0");
            Check.That(x > -1 && x < 2 && y > -1 && y < 2, "mesh ほ position out of em range");
        }
        Check.That(gm.Advance > 0, "mesh ほ advance");

        // Making the tolerance finer does not reduce the vertices
        var fineOrNull = Font.GlyphMesh(ttf, Cp("ほ"), 0.0005f);
        Check.That(fineOrNull is { } fine && fine.Mesh.Positions.Count >= gm.Mesh.Positions.Count, "finer tolerance must not reduce verts");

        // The mesh of a space glyph is empty but it has an advance
        var spmOrNull = Font.GlyphMesh(ttf, 0x20);
        Check.That(spmOrNull is { } spm && spm.Mesh.Positions.Count == 0 && spm.Mesh.Indices.Count == 0 && spm.Advance > 0, "space mesh contract");

        // kern is a number (the M+ kana need not have any significant pairs)
        _ = Font.Kern(ttf, Cp("A"), Cp("V"));

        // Integration: upload the glyph bitmap to an R8 texture and feed the mesh into a vertex buffer (the same shape as the real atlas path)
        var nonzero = 0;
        for (int i = 0; i < pixels.Count; i++)
        {
            if (pixels[i] > 0)
                nonzero++;
        }
        Check.That(nonzero > 0, "glyph い bitmap has no coverage");
        var tex = Gfx.UseTexture("font_glyph_i", gi.Width, gi.Height, GfxPixelFormat.R8, pixels, 1, new TextureOptions { });
        var buf = Gfx.UseBuffer("font_mesh_ho", gm.Mesh.Positions, 1);

        Check.That(Font.Metrics(bogus) == null, "what is no font has no metrics");
        List<byte> empty = [];
        Check.That(Font.Metrics(empty) == null, "an empty file has no metrics");

        var half = ttf.ToList().Take(ttf.Count / 2);
        Check.That(Font.Metrics(half) == null, "the first half of a font has no metrics");

        // A glyph of what is no font is an error (distinguished from the null of a missing glyph)
        Check.Error("bogus font", "font");
        _ = Font.Glyph(bogus, Cp("A"), 16);
    }
}
