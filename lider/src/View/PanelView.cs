// One file zoomed in for reading and writing. For the body, the list of commands drawn by the editor view (Editor.Draw) is drawn with lider's MonoText.
// Each layer has its own texture (background, back, surface, front), redrawn only when the editor view's appearance or the Document changes.
// The surface has no background fill (the editor background is made transparent); the background is a board behind the back layer (filling the surface would hide the back layer).
// Changed lines are taken off the surface and lifted to the front layer until saved and a reload chunk is applied.
// The back layer shows with marks that there are lines differing from the version the game is running.
// Executed lines are shown under the surface as bands that fade with age and as marks beside the line numbers (redrawn every frame).
// Assigned values are shown to the right of the line's text as "target = value" at the front layer's height (redrawn every frame). They fade with age, flash when a value that had not changed for a while changes, and numbers show their recent values as a row of small dots.
// Field declaration lines show the current value in the same place, and class declaration lines show marks for the many instances.
// Load (LoadProfile) is shown at the same position on every line, separate from the background color (executed lines): normally the name of a resource in trouble at the right edge of the panel; while viewing the profile, the number for the selected resource in place of the line number.
// Line positions come from the editor's scroll and line height (DocView.LineY).
// What covers the text has a layer of its own in front of all others, so that nothing of a line shows on it: the bars, lists and candidates of the editor. Effects draws the cursor and its marks before it.
// The errors and notices of the file stand in bands below the text, which gets lower for them. They are in that layer too.
// A compile error of the saved version also paints its line red on the back layer.
// When redrawing, the previously drawn commands are remembered per line (by position from the line's top edge), and if few lines changed, only those lines' bands are cleared and redrawn.
// When scrolled, the layer textures are shifted by the scroll amount (integer px), and only lines that came into view and lines that changed are redrawn
// (everything is redrawn when things not tied to lines or errors change, or when a character partially straddles a band).
// When a line moves between layers (lifted to the front by typing, sunk to the surface when a reload is applied), and for compile error lines, the line's band is cut out of the layer board and only the band is drawn separately and moved.
// Non-VR (Flat) has no binocular parallax, so layer depth is shown by shifting nearer layers toward the top left, casting the front layer's shadow on the surface, and fading the back layer.
// The scrollbar is not drawn into the texture (it could not be moved when the texture is shifted) but separately on the board. The cursor and typed-character motion are also drawn on the board (Lider slides them).
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

class PanelView
{
    // Density at which text is about 15 px at 1.6 m (close to the Frame's pixel density and to a non-VR display with a 50° field of view).
    // If the texture is finer than the display, thin lines disappear when downscaled, since there are no mipmaps
    public const int BasePxW = 768;
    public const int BasePxH = 614;
    public const float BaseW = 1.1f;
    public const float BaseH = BaseW * BasePxH / BasePxW;
    // Current size of this panel (px). The text density does not change, so widening adds columns and lines
    public int PxW = BasePxW;
    public int PxH = BasePxH;
    public float W() => BaseW * PxW / BasePxW;
    public float H() => BaseW * PxH / BasePxW;
    // Title band attached above the panel (file name and close mark)
    public const int TitlePx = 28;
    public const float TitleH = BaseW * TitlePx / BasePxW;
    // Upper limit of layer texture density (texture width and height become this many times larger)
    const int MaxDensity = 3;

    // In non-XR, the number of pixels that 1 logical px of a panel with the default field of view and size covers on a display of height viewportH, rounded to an integer density.
    // With an integer, pixels stay aligned when shifted for scrolling. It is not raised if only slightly short (texture size grows with the square)
    public static int DensityFor(int viewportH)
    {
        var visible = 2 * Space.R * Math.Tan(Space.FlatFov * 0.5f);
        var d = viewportH * BaseH * Space.FlatScale / visible / BasePxH;
        return Math.Max(1, Math.Min(MaxDensity, (int)Math.Ceiling(d - 0.25f)));
    }

    // Layer spacing (m).
    // Gives about 0.1 degrees of parallax at 1.6 m
    public const float FrontGap = 0.06f;
    public const float BackGap = 0.04f;
    public const float PlateGap = 0.08f;

    // Render target key per layer
    public required string FaceKey;
    public required string FrontKey;
    public required string BackKey;
    public required string TraceKey;
    public required string ValuesKey;
    public required string CoverKey;
    public required string OldKey;
    public required SpriteBatch Batch;
    // For the running-version board
    public required SpriteBatch OldBatch;
    int sizedW = BasePxW;
    int sizedH = BasePxH;
    // Editor.Look of what was drawn last ("" if everything is to be drawn)
    string drawnLook = "";
    int drawnRevision = -1;
    int drawnText = -1;
    int drawnDensity = 0;
    // Layer texture density (matched to the text density in Declare)
    int density = 1;
    // The commands of the editor view that are in the textures of the lines
    List<DrawCommand> drawn = [];
    // Current clip
    float clipX = 0;
    float clipY = 0;
    float clipW = 0;
    float clipH = 0;

    // The file it shows
    public required Document Doc;
    // Number of lines last redrawn (-1 if everything was redrawn)
    public int RedrawnLines = -1;
    // Only line bands are redrawn when the changed lines are at most this many
    const int MaxPartialLines = 6;
    // Previously drawn commands per line (non-text hash and text list), the list of things not tied to lines, and the scroll at that time
    float drawnScroll = 0;
    // Amount to shift the texture first when redrawing bands (px, positive is up)
    int shiftBy = 0;
    // Rects not tied to lines within this width of the right and bottom edges are treated as the scrollbar
    const float ScrollbarColumn = 16;
    // The scrollbar, which is drawn on the board
    List<DrawCommand> scrollbars = [];
    Dictionary<int, int>? drawnHashes = null;
    Dictionary<int, List<string>>? drawnTexts = null;
    Dictionary<int, float>? drawnTops = null;
    int drawnMiscHash = 0;
    List<string> drawnMiscTexts = [];
    // Compile errors of this file, with Workspace.ErrorsVersion (redraw when it changes), and what else there is to tell
    public List<BuildError> Errors = [];
    public int ErrorsVersion = 0;
    public List<string> Notices = [];
    int drawnErrors = -1;
    string drawnNotices = "";
    // The rows that tell them, and where the text ends and their bands begin (px, whole; PxH if there are none)
    List<string> errorRows = [];
    List<string> noticeRows = [];
    int textH = BasePxH;
    // Current values shown on field declaration lines (Lider decides them every frame)
    public List<FieldValue> Fields = [];
    // Line loads (passed by Lider; Enabled is false if not shown)
    public LoadProfile? Costs = null;

    // Whether to show the running-version board (side-by-side form) (Lider decides before Prepare). While shown, executed-line glow and assigned values go on that board
    public bool OldShown = false;
    // Whether to insert unmatched lines of the running version into blank lines in the panel (inline form; Lider decides before Prepare, and DocView.SetGaps makes the blank lines)
    public bool Inline = false;
    bool inlineDrawn = false;
    int drawnGaps = -1;
    // Width of the running-version board (px). Line height and text density are the same as the panel
    public const int OldPxW = 520;
    public const float OldW = BaseW * OldPxW / BasePxW;
    // Gap between the running-version board and the panel (meters)
    public const float OldGap = 0.03f;
    // Width of the band at the board's right edge that connects corresponding lines (px)
    const int LinkPx = 28;
    TextureRef? old = null;

    public static PanelView Make(string key, Document doc)
    {
        return new PanelView
        {
            Doc = doc,
            FaceKey = $"{key}_face",
            FrontKey = $"{key}_front",
            BackKey = $"{key}_back",
            TraceKey = $"{key}_trace",
            ValuesKey = $"{key}_values",
            CoverKey = $"{key}_cover",
            OldKey = $"{key}_old",
            Batch = new SpriteBatch { Key = key, LogicalW = BasePxW, LogicalH = BasePxH },
            OldBatch = new SpriteBatch { Key = $"{key}_old", LogicalW = OldPxW, LogicalH = BasePxH },
        };
    }

    // Whether an editor command with this line number (DrawCommand.Line) is drawn on the front layer: those of lines that differ from the version the game is running
    public static bool Front(Document doc, int line)
    {
        return line > 0 && doc.LineChanged(line - 1);
    }

    // Height of the center of the title band
    public float TitleY(float y, float scale)
    {
        return y + (H() + TitleH) * 0.5f * scale;
    }

    // Layer textures (after Prepare)
    public TextureRef? FaceTexture = null;
    public TextureRef? FrontTexture = null;
    public TextureRef? BackTexture = null;
    public TextureRef? ValuesTexture = null;
    // null while nothing covers the text
    public TextureRef? CoverTexture = null;
    bool isCovered = false;
    // The surface that was drawn on last
    TextureRef? drawnOn = null;
    TextureRef? trace = null;
    bool traceDrawn = false;
    bool valuesDrawn = false;
    // Seconds taken to move between layers
    public const float MoveSeconds = 0.3f;
    // Lines moving between layers (line number → seconds since the move began), and whether the destination is the front
    Dictionary<int, float> moving = [];
    Dictionary<int, bool> movingToFront = [];
    // Whether each visible line was in front when last drawn
    Dictionary<int, bool> drawnFront = [];
    // Middle of the band of the line that last finished sinking into the surface (px in the view)
    public float SankAt = 0;
    // Whether drawing for non-VR (Lider decides every frame)
    public bool Flat = false;
    // In non-VR, the angle and height by which what is in front (FrontGap from the surface) is shifted, and the shadow that it casts toward the bottom right on the surface
    const float FlatShift = 0.0025f;
    static readonly Color FlatShadow = new Color(0, 0, 0, 0.45f);
    // Amount by which only the frame and background shake (the body text does not shake; Lider decides before drawing)
    public float FrameAngle = 0;
    public float FrameY = 0;
    // Radius of the surface of the panel being drawn (decided inside Draw)
    float faceR = Space.R;

    // Angle and height offset for placing something at radius r in non-VR (the further it comes forward from the surface, the more toward the top left)
    float ShiftAngle(float r)
    {
        return Flat ? -FlatShift * (faceR - r) / FrontGap : 0;
    }

    float ShiftY(float r)
    {
        return Flat ? FlatShift * (faceR - r) / FrontGap : 0;
    }

    public bool Moving(int line)
    {
        return moving.ContainsKey(line);
    }

    public bool MovingToFront(int line)
    {
        return movingToFront.GetOrNull(line) ?? false;
    }

    // Advances the lines moving between layers by dt and returns the number of lines that finished sinking into the surface (the middle of that band is SankAt)
    public int Step(float dt)
    {
        var sank = 0;
        var sum = 0.0f;
        var lh = Doc.View.LineHeight();
        foreach (var (line, before) in moving.Pairs())
        {
            var age = before + dt;
            if (age < MoveSeconds)
            {
                moving[line] = age;
                continue;
            }
            if (!movingToFront[line])
            {
                sank++;
                sum += Doc.View.LineY(line) + lh * 0.5f;
            }
            moving.Remove(line);
            movingToFront.Remove(line);
        }
        if (sank > 0)
            SankAt = sum / sank;
        return sank;
    }

    // Declares the board textures, and the shader and glyph atlas used for redrawing.
    // lub discards resources whose declaration lapsed, so call this in every frame that draws (even when only drawing without redrawing, as for a panel in its closing animation).
    // The shader and atlas too: if nothing is typed for a while, they would be compiled or uploaded again on the next keystroke
    public void Declare(MonoText text)
    {
        if (sizedW != PxW || sizedH != PxH)
        {
            sizedW = PxW;
            sizedH = PxH;
            drawnLook = "";
            drawnText = -1;
            Batch.LogicalW = PxW;
            Batch.LogicalH = PxH;
            OldBatch.LogicalH = PxH;
        }
        density = text.Density;
        var pw = PxW * density;
        var ph = PxH * density;
        FaceTexture = Assets.RenderTarget(FaceKey, pw, ph, GfxPixelFormat.Rgba8);
        FrontTexture = Assets.RenderTarget(FrontKey, pw, ph, GfxPixelFormat.Rgba8);
        BackTexture = Assets.RenderTarget(BackKey, pw, ph, GfxPixelFormat.Rgba8);
        trace = Assets.RenderTarget(TraceKey, pw, ph, GfxPixelFormat.Rgba8);
        ValuesTexture = Assets.RenderTarget(ValuesKey, pw, ph, GfxPixelFormat.Rgba8);
        DeclareCover();
        old = OldShown ? Assets.RenderTarget(OldKey, OldPxW * density, ph, GfxPixelFormat.Rgba8) : null;
        if (FaceTexture != drawnOn)
        {
            // lub gave empty new textures after the declaration lapsed: redraw everything in the next Prepare
            drawnOn = FaceTexture;
            drawnLook = "";
            drawnText = -1;
        }
        Batch.Ensure();
        OldBatch.Ensure();
        text.Glyphs.Ensure();
        DeclareShaders();
        scratch = Assets.RenderTarget($"lider_panel_scratch_{pw}x{ph}", pw, ph, GfxPixelFormat.Rgba8);
    }

    void DeclareCover()
    {
        CoverTexture = isCovered ? Assets.RenderTarget(CoverKey, PxW * density, PxH * density, GfxPixelFormat.Rgba8) : null;
    }

    // Declares the texture and redraws if the content changed (call outside the pass to the display)
    public bool Prepare(Editor editor, MonoText text, TraceLog log)
    {
        Declare(text);
        if (FaceTexture is not { } face || FrontTexture is not { } front || BackTexture is not { } back)
            return false;
        var look = editor.Look(Doc.View);
        var gapsVersion = Doc.View.GapsVersion;
        var notices = Notices.Join("\n");
        if (look != drawnLook || Doc.Revision != drawnRevision || text.Version != drawnText
            || ErrorsVersion != drawnErrors || notices != drawnNotices || density != drawnDensity || gapsVersion != drawnGaps)
        {
            // When the blank lines change, line heights shift, so bands alone cannot be redrawn
            var part = text.Version == drawnText && ErrorsVersion == drawnErrors && density == drawnDensity && gapsVersion == drawnGaps;
            Render(editor, text, face, front, back, part);
            drawnLook = look;
            drawnRevision = Doc.Revision;
            drawnText = text.Version;
            drawnErrors = ErrorsVersion;
            drawnNotices = notices;
            drawnDensity = density;
            drawnGaps = gapsVersion;
        }
        var active = log.Active(Doc.Path());
        if (trace is { } t && (active || traceDrawn || Inline || inlineDrawn))
        {
            RenderTrace(text, log, t);
            traceDrawn = active;
            inlineDrawn = Inline;
        }
        if (ValuesTexture is { } v && (active || valuesDrawn || Fields.Count > 0))
        {
            RenderValues(text, log, v);
            valuesDrawn = active || Fields.Count > 0;
        }
        if (old is { } running)
            RenderOld(text, log, running);
        return true;
    }

    // Draws the text and what belongs to it into the pass to the display, within the frame that was Prepared.
    // scale is the panel size factor, z is depth (meters, negative is nearer), glow is the edge glow (0 to 1), shake is the error-line shake (0 to 1)
    public void Draw(float angle, float y, float scale, Canvas on, float z, float glow, float shake)
    {
        if (FaceTexture is not { } face || FrontTexture is not { } front || BackTexture is not { } back)
            return;
        var white = new Color(1, 1, 1);
        var r = Space.R + z;
        // Lift of the grabbed panel (0 to 1)
        var lift = -z / Grab.LiftDistance;
        faceR = r;
        var plate = r + PlateGap;
        var k = plate / Space.R;
        // Put the title and body on a single background.
        // The focus edge is a thin line plus a glow fading outward; while lifted, the background is more opaque
        var plateY = (y + FrameY + TitleH * 0.5f * scale) * k;
        var plateW = W() * scale * k;
        var plateH = (H() + TitleH) * scale * k;
        var clamped = Math.Max(0, Math.Min(1, glow));
        if (glow > 0.01f)
        {
            Quad3d.Round(on, new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.14f * clamped), angle + FrameAngle, plateY, plate + 0.006f, plateW + 0.05f, plateH + 0.05f, Theme.Corner + 0.025f, 0.025f);
            Quad3d.Round(on, new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.75f * clamped), angle + FrameAngle, plateY, plate + 0.002f, plateW + 0.004f, plateH + 0.004f, Theme.Corner + 0.002f, 0);
        }
        Theme.Plate(on, new Color(Theme.Surface.R, Theme.Surface.G, Theme.Surface.B, Math.Min(0.97f, 0.72f + 0.18f * clamped + 0.1f * lift)), angle + FrameAngle, plateY, plate, plateW, plateH);
        var titleY = TitleY(y, scale);
        Quad3d.CurvedSolid(on, Theme.Hairline, angle + FrameAngle, (titleY + FrameY - TitleH * 0.5f * scale) * k, plate, plateW, 0.0015f);
        Layer(on, back, Flat ? new Color(1, 1, 1, 0.5f) : white, angle, y, scale, r + BackGap, null);
        if (trace is { } glowing && (traceDrawn || inlineDrawn))
            Layer(on, glowing, white, angle, y, scale, r, null);
        // Bands of lines moving between layers and of error lines (line number, top and bottom v in the texture, whether in the front layer)
        List<int> strips = [];
        Dictionary<int, bool> errorLines = [];
        foreach (var e in Errors)
            errorLines[e.Line] = true;
        var lh = Doc.View.LineHeight();
        List<float> faceHoles = [];
        List<float> frontHoles = [];
        for (var line = Doc.View.FirstVisibleLine(); line <= Doc.View.LastVisibleLine(); line++)
        {
            var moves = moving.ContainsKey(line);
            if (!moves && !errorLines.ContainsKey(line))
                continue;
            var top = Math.Max(0, Doc.View.LineY(line));
            var bottom = Math.Min(textH, Doc.View.LineY(line) + lh);
            if (bottom <= top)
                continue;
            var up = moves ? movingToFront[line] : Front(Doc, line);
            var holes = up ? frontHoles : faceHoles;
            holes.Add(top / PxH);
            holes.Add(bottom / PxH);
            strips.Add(line);
        }
        Layer(on, face, white, angle, y, scale, r, faceHoles);
        Scrollbars(on, angle, y, scale, r);
        // Lines moving between layers move from the original layer to the destination layer. Error lines are red and sway sideways while shaking
        foreach (var line in strips)
        {
            var top = Math.Max(0, Doc.View.LineY(line)) / PxH;
            var bottom = Math.Min(textH, Doc.View.LineY(line) + lh) / PxH;
            if (moving.GetOrNull(line) is { } age)
            {
                var up = movingToFront[line];
                var t = Math.Min(1, age / MoveSeconds);
                var e = 1 - (1 - t) * (1 - t) * (1 - t);
                var from = up ? r : r - FrontGap;
                var to = up ? r - FrontGap : r;
                Piece(on, up ? front : face, errorLines.ContainsKey(line) ? ErrorTint : white, angle, y, scale, from + (to - from) * e, top, bottom);
            }
            else
            {
                var a = angle + 0.004f * shake * Math.Sin(Sys.Seconds() * 70);
                Piece(on, Front(Doc, line) ? front : face, ErrorTint, a, y, scale, Front(Doc, line) ? r - FrontGap : r, top, bottom);
            }
        }
        if (Flat)
            Layer(on, front, FlatShadow, angle + FlatShift, y - FlatShift, scale, r, frontHoles);
        Layer(on, front, white, angle, y, scale, r - FrontGap, frontHoles);
        if (ValuesTexture is { } v && valuesDrawn)
            Layer(on, v, white, angle, y, scale, r - FrontGap, null);
    }

    // Draws what covers the text, and what is told below it. It comes behind Draw and all that is drawn onto the text
    public void DrawCover(float angle, float y, float scale, Canvas on, float z)
    {
        if (CoverTexture is not { } cover)
            return;
        var r = Space.R + z;
        faceR = r;
        if (Flat)
            Piece(on, cover, FlatShadow, angle + FlatShift, y - FlatShift, scale, r, 0, 1);
        Piece(on, cover, new Color(1, 1, 1), angle, y, scale, r - FrontGap, 0, 1);
    }

    // Text color of compile error lines
    static readonly Color ErrorTint = new Color(1.0f, 0.45f, 0.4f);

    // Cylinder angle for x px in the view
    public float AngleAt(float angle, float scale, float x)
    {
        return angle + (x / PxW - 0.5f) * W() * scale / Space.R;
    }

    // Height on the surface (radius Space.R) for py px in the view
    public float YAt(float y, float scale, float py)
    {
        return y + (0.5f - py / PxH) * H() * scale;
    }

    // Cursor drawn outside the panel texture (x and top are px in the view).
    // Placed on the same layer as the line beneath it (the front if the line is lifted to the front).
    // Returns its ends (what the off-screen recording tool looks at; --caret-log), null if it is outside the panel
    public CaretEnds? DrawCaret(Canvas on, float angle, float y, float scale, float z, float x, float top)
    {
        var lh = Doc.View.LineHeight();
        if (lh <= 0 || top < 0 || top + lh > textH || x < 0 || x > PxW)
            return null;
        // The last line whose top edge is above the middle of the cursor (with blank lines, it cannot be found by dividing by the line height)
        var line = Doc.View.FirstVisibleLine();
        for (var l = line + 1; l <= Doc.View.LastVisibleLine() && Doc.View.LineY(l) <= top + lh * 0.5f; l++)
            line = l;
        var r = Space.R + z - (Front(Doc, line) ? FrontGap : 0);
        var k = r / Space.R;
        var w = Style.CaretWidth;
        Quad3d.CurvedSolid(on, Unpack(Style.Caret), AngleAt(angle, scale, x + w * 0.5f) + ShiftAngle(r), (YAt(y, scale, top + lh * 0.5f) + ShiftY(r)) * k, r,
            w / PxW * W() * scale * k, lh / PxH * H() * scale * k);
        return new CaretEnds(on.Shape.At(AngleAt(angle, scale, x), YAt(y, scale, top), Space.R), on.Shape.At(AngleAt(angle, scale, x), YAt(y, scale, top + lh), Space.R));
    }

    // Typed characters: draw the same part of that line's layer texture lifted in front and larger, settle it into the layer over Landing.Seconds, then remove it
    public void DrawLanding(Canvas on, float angle, float y, float scale, float z, Landing l)
    {
        var front = Front(Doc, l.Line);
        var lh = Doc.View.LineHeight();
        var top = Doc.View.LineY(l.Line);
        if ((front ? FrontTexture : FaceTexture) is not { } tex || top < 0 || top + lh > textH)
            return;
        var t = Math.Min(1, l.Age / Landing.Seconds);
        var e = 1 - (1 - t) * (1 - t) * (1 - t);
        var r = Space.R + z - (front ? FrontGap : 0) - 0.03f * (1 - e);
        var k = r / Space.R;
        var grow = 1 + 0.35f * (1 - e);
        var uv = new Vec4(l.X0 / PxW, top / PxH, l.X1 / PxW, (top + lh) / PxH);
        Quad3d.Part(on, on.Shape.Board(AngleAt(angle, scale, (l.X0 + l.X1) * 0.5f) + ShiftAngle(r), (YAt(y, scale, top + lh * 0.5f) + ShiftY(r)) * k, r,
            (l.X1 - l.X0) / PxW * W() * scale * k * grow, lh / PxH * H() * scale * k * grow), tex, new Color(1, 1, 1, 1 - e), uv);
    }

    // Places the editor's scrollbar rect curved, at the same place as the surface
    void Scrollbars(Canvas on, float angle, float y, float scale, float r)
    {
        var k = r / Space.R;
        var span = W() * scale / Space.R;
        foreach (var bar in scrollbars)
        {
            var a = angle + ((bar.X + bar.W * 0.5f) / PxW - 0.5f) * span;
            var cy = y * k + (0.5f - (bar.Y + bar.H * 0.5f) / PxH) * H() * scale * k;
            Quad3d.CurvedSolid(on, Unpack(bar.Color), a, cy, r, bar.W / PxW * span * r, bar.H / PxH * H() * scale * k);
        }
    }

    // Places a layer of the text at radius r curved along the cylinder, at a size that spans the same angle from the viewer (origin) as the surface.
    // The layer difference becomes only binocular parallax, and with one eye the text overlaps the surface
    // holes are the parts to cut out (pairs of top and bottom v from the texture top, listed from the top)
    void Layer(Canvas on, TextureRef tex, Color tint, float angle, float y, float scale, float r, List<float>? holes)
    {
        var at = 0.0f;
        if (holes is { } cut)
        {
            for (var i = 0; i < cut.Count; i += 2)
            {
                Piece(on, tex, tint, angle, y, scale, r, at, cut[i]);
                at = cut[i + 1];
            }
        }
        Piece(on, tex, tint, angle, y, scale, r, at, textH * 1.0f / PxH);
    }

    // Places the vertical band v0 to v1 of the layer texture at the same place on the board
    void Piece(Canvas on, TextureRef tex, Color tint, float angle, float y, float scale, float r, float v0, float v1)
    {
        if (v1 <= v0)
            return;
        var k = r / Space.R;
        Quad3d.Curved(on, tex, tint, angle + ShiftAngle(r), (YAt(y, scale, (v0 + v1) * 0.5f * PxH) + ShiftY(r)) * k, r, W() * scale * k,
            (v1 - v0) * H() * scale * k, v0, v1);
    }

    void End()
    {
        Batch.Flush();
        Gfx.EndPass();
    }

    void RenderTrace(MonoText text, TraceLog log, TextureRef target)
    {
        Begin(target);
        // SpriteBatch draws in the order atlases are first used, so fill (transparent) before the text
        Batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        var lh = Doc.View.LineHeight();
        var x0 = Doc.View.LineX();
        var last = Doc.View.LastVisibleLine();
        for (var line = Doc.View.FirstVisibleLine(); line <= last; line++)
            Glow(OldShown ? 0 : TraceLog.Glow(AgeAt(Doc, log, line)), Doc.View.LineY(line), x0, lh);
        if (Inline)
            RenderInline(text, log, x0, lh);
        End();
    }

    // Executed-line glow (marks beside the line numbers and faint bands under the text)
    void Glow(float glow, float y, float x0, float lh)
    {
        if (glow <= 0)
            return;
        Batch.Rect(2, y + 2, 6, lh - 4, new Color(1.0f, 0.6f, 0.15f, 0.25f + 0.75f * glow));
        Batch.Rect(x0 - 6, y, PxW - x0 + 6, lh, new Color(1.0f, 0.6f, 0.15f, 0.14f * glow));
    }

    // Inline form: draws the unmatched lines of the running version in the blank lines, with a red background, glow, and assigned values
    void RenderInline(MonoText text, TraceLog log, float x0, float lh)
    {
        var olds = Doc.InlineOld();
        for (var i = 0; i < olds.Count; i++)
        {
            var y = InlineY(i);
            if (y + lh < 0 || y > PxH)
                continue;
            var body = Doc.LiveLines[olds[i]];
            Batch.Rect(x0 - 6, y, PxW - x0 + 6, lh, ChangedTint);
            Glow(TraceLog.Glow(log.Age(Doc.Path(), olds[i] + 1)), y, x0, lh);
            text.Draw(Batch, body, x0, y, InlineInk, 0, PxW);
            _ = DrawValues(Batch, text, log, log.ValuesAt(Doc.Path(), olds[i] + 1), x0 + (Cells.Before(body, body.ByteCount()) + 2) * text.CellW, y, lh, PxW);
        }
    }

    // Text color of inserted running-version lines (fainter than the body, reddish)
    static readonly Color InlineInk = new Color(0.85f, 0.55f, 0.55f);

    // Top edge y (px) of the i-th running-version line inserted in the inline form (in Document.InlineOld order)
    public float InlineY(int i)
    {
        var at = Doc.InlineAt();
        var k = 0;
        for (var j = i - 1; j >= 0 && at[j] == at[i]; j--)
            k++;
        return Doc.View.LineY(at[i]) - (Doc.InlineGaps()[at[i]] - k) * Doc.View.LineHeight();
    }

    // How many frames ago the version the game is running executed line line (from 1) of the panel (-1 for changed lines, added lines, and lines not executed).
    // Executed lines and values arrive with running-version line numbers, so the text line is mapped to the running-version line for lookup
    public static int AgeAt(Document doc, TraceLog log, int line)
    {
        var live = doc.LiveLine(line - 1);
        return live < 0 ? -1 : log.Age(doc.Path(), live + 1);
    }

    // Values assigned by the version the game is running on line line (from 1) of the panel (none for changed and added lines)
    public static List<TracedValue> ValuesAt(Document doc, TraceLog log, int line)
    {
        var live = doc.LiveLine(line - 1);
        return live < 0 ? [] : log.ValuesAt(doc.Path(), live + 1);
    }

    // Number of frames a value glows after it changes.
    // So that values changing every frame do not glow continuously, it glows only when the previous value lasted this long
    const int ChangeGlowFrames = 20;
    // Width of the dot row for numeric values (characters)
    const int SparkCells = 6;

    // Where the text of a line ends, and where what stands to the right of it begins (px)
    float EndX(int line) => Doc.View.ColX(line, Doc.Text(line - 1).ByteCount() + 1);
    float BesideX(int line) => EndX(line) + 2 * Doc.View.Metrics.CellW;

    void RenderValues(MonoText text, TraceLog log, TextureRef target)
    {
        Begin(target);
        // SpriteBatch draws in the order atlases are first used, so fill (transparent) before the text
        Batch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        var lh = Doc.View.LineHeight();
        var x0 = Doc.View.LineX();
        var last = Doc.View.LastVisibleLine();
        tagLines.Clear();
        tagLeft.Clear();
        tagRight.Clear();
        foreach (var f in Fields)
            RenderField(text, f, lh);
        for (var line = Doc.View.FirstVisibleLine(); !OldShown && line <= last; line++)
        {
            var live = Doc.LiveLine(line - 1);
            var y = Doc.View.LineY(line);
            if (live >= 0 && Costs is { } costs && costs.Enabled && costs.At(Doc.Path(), live + 1) is { } cost)
            {
                if (costs.Viewing)
                    DrawColumn(text, costs, cost, line, x0, y, lh);
                else
                    DrawTags(text, cost, line, y, lh);
            }
            var shown = ValuesAt(Doc, log, line);
            if (shown.Count == 0)
                continue;
            _ = DrawValues(Batch, text, log, shown, BesideX(line), y, lh, PxW);
        }
        End();
    }

    // Number of characters of the number shown in place of the line number while viewing the profile ("12.3")
    public const int NumberCells = 4;

    // Width of one normal tag (characters)
    const int TagCells = 3;

    // Lines of the drawn load column or tags, and their left and right edges (px)
    List<int> tagLines = [];
    List<float> tagLeft = [];
    List<float> tagRight = [];

    // If a position in the panel (px) is on the load column or a tag, that line (from 1; -1 if none)
    public int CostLineAt(float x, float y)
    {
        var lh = Doc.View.LineHeight();
        for (var i = 0; i < tagLines.Count; i++)
        {
            var ly = Doc.View.LineY(tagLines[i]);
            if (y >= ly && y < ly + lh && x >= tagLeft[i] && x < tagRight[i])
                return tagLines[i];
        }
        return -1;
    }

    void Hit(int line, float left, float right)
    {
        tagLines.Add(line);
        tagLeft.Add(left);
        tagRight.Add(right);
    }

    // While viewing the profile: in place of the line number (the editor does not draw line numbers), shows the number for the selected resource aligned to the same right edge as line numbers, with a right-aligned bar in the background
    void DrawColumn(MonoText text, LoadProfile p, LineCost c, int line, float x0, float y, float lh)
    {
        var m = p.Metric;
        if (!LoadProfile.Shows(c, m))
            return;
        var right = x0 - Style.PaddingX;
        var w = x0 - 2 * Style.PaddingX;
        var level = LoadProfile.Level(c, m);
        var value = LoadProfile.Value(c, m);
        LoadBar.Fill(Batch, level, value, p.Max(m), right - w, y, w, lh, 0.3f);
        LoadBar.Right(Batch, text, LoadProfile.Number(value, m), right, y, level == LoadProfile.Calm ? Theme.Muted : Theme.Load(level));
        Hit(line, right - w, right);
    }

    // Normally: lists the names of resources in trouble in the order CPU, MEM, GPU, packed and aligned to the right edge of the panel
    void DrawTags(MonoText text, LineCost c, int line, float y, float lh)
    {
        var cw = text.CellW;
        var right = PxW - ScrollbarColumn - 6;
        List<string> names = [];
        for (var m = 0; m < 3; m++)
            if (LoadProfile.Level(c, m) == LoadProfile.Hot)
                names.Add(LoadProfile.MetricNames[m]);
        if (names.Count == 0)
            return;
        var x = right - (names.Count * (TagCells + 1) - 1) * cw;
        var left = x;
        foreach (var name in names)
        {
            Batch.Rect(x - 2, y + 2, TagCells * cw + 4, lh - 4, new Color(0.3f, 0.07f, 0.16f, 0.95f));
            text.Draw(Batch, name, x, y, Theme.Load(LoadProfile.Hot), 0, PxW);
            x += (TagCells + 1) * cw;
        }
        Hit(line, left - 2, right + 2);
    }

    // Lays out "target = value" to the right (x) of the line text (nothing is drawn beyond maxX). Returns the right x after laying out
    float DrawValues(SpriteBatch b, MonoText text, TraceLog log, List<TracedValue> shown, float x, float y, float lh, float maxX)
    {
        foreach (var v in shown)
        {
            if (x >= maxX)
                break;
            var s = $"{v.Label} = {v.Text}";
            var w = Cells.Before(s, s.ByteCount()) * text.CellW;
            var glow = TraceLog.Glow(log.Frame - v.At);
            var changed = v.ChangedAt < 0 || v.Steady < ChangeGlowFrames ? 0 : Math.Max(0, 1 - (float)(log.Frame - v.ChangedAt) / ChangeGlowFrames);
            b.Rect(x - 4, y + 1, Math.Min(w + 8, maxX - x + 4), lh - 2, new Color(0.08f + 0.3f * changed, 0.1f + 0.25f * changed, 0.14f, (0.55f + 0.35f * changed) * glow));
            text.Draw(b, s, x, y, new Color(Theme.Value.R, Theme.Value.G, Theme.Value.B, 0.35f + 0.65f * glow), 0, maxX);
            x += w + text.CellW;
            if (v.Count >= 2 && x + SparkCells * text.CellW <= maxX)
            {
                Spark(b, v, log.Frame, x, y + 3, SparkCells * text.CellW, lh - 6, glow);
                x += (SparkCells + 1) * text.CellW;
            }
            x += text.CellW;
        }
        return x;
    }

    // Panel height (px) at which line 0 (from 0) of the running version is placed.
    // Running-version lines are packed together, and the cursor line or a corresponding line near it is aligned to the same height as in the panel
    public float OldTop()
    {
        var lh = Doc.View.LineHeight();
        var map = Doc.LiveMap();
        var c = Doc.Line();
        for (var k = 0; k < map.Count; k++)
        {
            if (c - k >= 0 && c - k < map.Count && map[c - k] >= 0)
                return Doc.View.LineY(c - k + 1) - map[c - k] * lh;
            if (c + k < map.Count && map[c + k] >= 0)
                return Doc.View.LineY(c + k + 1) - map[c + k] * lh;
        }
        return Doc.View.LineY(1);
    }

    // Running-version board: unmatched lines (changed and deleted lines) are red, executed lines glow, assigned values are shown,
    // and the band at the right edge connects, for each change, the running-version line range with the panel line range
    void RenderOld(MonoText text, TraceLog log, TextureRef target)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0, 0) });
        OldBatch.Begin();
        // SpriteBatch draws in the order atlases are first used, so fill (transparent) before the text
        OldBatch.Rect(0, 0, 1, 1, new Color(0, 0, 0, 0));
        var lh = Doc.View.LineHeight();
        var top = OldTop();
        var map = Doc.LiveMap();
        var lines = Doc.LiveLines;
        var kept = Lists.Repeat(false, lines.Count);
        foreach (var l in map)
            if (l >= 0)
                kept[l] = true;
        var maxX = OldPxW - LinkPx;
        var x0 = text.CellW;
        var first = Math.Max(0, (int)Math.Floor(-top / lh));
        var last = Math.Min(lines.Count - 1, (int)Math.Ceiling((PxH - top) / lh));
        for (var i = first; i <= last; i++)
        {
            var y = top + i * lh;
            if (!kept[i])
                OldBatch.Rect(0, y, maxX, lh, ChangedTint);
            var glow = TraceLog.Glow(log.Age(Doc.Path(), i + 1));
            if (glow > 0)
            {
                OldBatch.Rect(0, y + 2, 4, lh - 4, new Color(1.0f, 0.6f, 0.15f, 0.25f + 0.75f * glow));
                OldBatch.Rect(0, y, maxX, lh, new Color(1.0f, 0.6f, 0.15f, 0.14f * glow));
            }
            var body = lines[i];
            text.Draw(OldBatch, body, x0, y, kept[i] ? Theme.Muted : ErrorTint, 0, maxX);
            _ = DrawValues(OldBatch, text, log, log.ValuesAt(Doc.Path(), i + 1), x0 + (Cells.Before(body, body.ByteCount()) + 2) * text.CellW, y, lh, maxX);
        }
        // Height of the top edge of a panel line (from 0) (extended at the same spacing beyond the text lines)
        var newTop = Doc.View.LineY(1);
        var prevNew = -1;
        var prevOld = -1;
        for (var line = 0; line <= map.Count; line++)
        {
            var o = line < map.Count ? map[line] : lines.Count;
            if (o < 0)
                continue;
            if (line - prevNew > 1 || o - prevOld > 1)
                Link(top + (prevOld + 1) * lh, top + o * lh, newTop + (prevNew + 1) * lh, newTop + line * lh, maxX);
            prevNew = line;
            prevOld = o;
        }
        OldBatch.Flush();
        Gfx.EndPass();
    }

    // Background of changed lines
    static readonly Color ChangedTint = new Color(1.0f, 0.45f, 0.45f, 0.16f);

    // Connects heights old0..old1 at the band's left edge with new0..new1 at its right edge (a missing side becomes a thin line)
    void Link(float old0, float old1, float new0, float new1, float x0)
    {
        if (Math.Max(old1, new1) < 0 || Math.Min(old0, new0) > PxH)
            return;
        var span = OldPxW - x0;
        for (var x = 0; x < span; x += 2)
        {
            var t = (x + 1.0f) / span;
            var y0 = old0 + (new0 - old0) * t;
            var y1 = old1 + (new1 - old1) * t;
            OldBatch.Rect(x0 + x, y0, 2, Math.Max(2, y1 - y0), new Color(1.0f, 0.45f, 0.45f, 0.45f));
        }
    }

    // Draws the running-version board at radius r, with center angle angle and height y, width w and height h (meters at radius Space.R)
    public void DrawOld(Canvas on, float angle, float y, float w, float h, float r)
    {
        if (old is not { } running)
            return;
        var k = r / Space.R;
        Theme.Plate(on, Theme.Surface, angle, y * k, r, w * k, h * k);
        Quad3d.Curved(on, running, new Color(1, 1, 1, 1), angle, y * k, r, w * k, h * k, 0, 1);
    }

    // Width of one character of the text used to draw values (ValueAt uses it to find where it drew)
    float valueCellW = 1;

    // To the right of declaration line text, shows "= value" for a field or instance marks for a class, and remembers where the marks are (to select by pressing)
    void RenderField(MonoText text, FieldValue f, float lh)
    {
        valueCellW = text.CellW;
        var x = BesideX(f.Line);
        var y = Doc.View.LineY(f.Line);
        if (f.Text != "")
        {
            var s = $"= {f.Text}";
            var w = Math.Min(PxW - x, Cells.Before(s, s.ByteCount()) * text.CellW);
            // A changed value gets a strongly glowing background and its text bounces a little
            Batch.Rect(x - 4, y + 1, w + 8, lh - 2, new Color(0.08f + 0.8f * f.Glow, 0.1f + 0.5f * f.Glow, 0.14f, 0.55f + 0.45f * f.Glow));
            text.Draw(Batch, s, x, y - 4 * f.Glow, f.Glow > 0.5f ? new Color(0.1f, 0.06f, 0.02f) : Theme.Value, 0, PxW);
            if (f.History is { } history)
                SparkHistory(history, x + w + text.CellW, y + 3, SparkCells * text.CellW, lh - 6);
        }
        foreach (var m in f.Marks)
        {
            m.X0 = x;
            m.X1 = x + Cells.Before(m.Text, m.Text.ByteCount()) * text.CellW;
            if (m.Selected)
                Batch.Rect(m.X0 - 3, y + 1, m.X1 - m.X0 + 6, lh - 2, Theme.Selected);
            text.Draw(Batch, m.Text, x, y, Theme.Accent, 0, PxW);
            x = m.X1 + text.CellW;
        }
    }

    // Field value at (x, y) px in the panel (the "= value" after the line; null if none)
    public FieldValue? ValueAt(float x, float y)
    {
        var lh = Doc.View.LineHeight();
        foreach (var f in Fields)
        {
            var top = Doc.View.LineY(f.Line);
            if (f.Text == "" || f.Path == "" || y < top || y >= top + lh)
                continue;
            var left = BesideX(f.Line);
            var s = $"= {f.Text}";
            if (x >= left - 4 && x <= left + Cells.Before(s, s.ByteCount()) * valueCellW + 4)
                return f;
        }
        return null;
    }

    // The number of the text, or the square of a color, at (x, y) px in the panel
    public ValuePlace? PlaceAt(float x, float y)
    {
        var view = Doc.View;
        if (x < view.GutterWidth() || view.LineAt(y) is not { } line)
            return null;
        // A press beside the number that puts the cursor at its end is one on the number: many are only a character wide
        var beside = view.Metrics.CellW * 0.45f;
        var numbers = view.Doc.ValuesOf(line).Numbers;
        var colors = view.Doc.ValuesOf(line).Colors;
        for (var i = 0; i < colors.Count; i++)
            if (x >= view.SquareX(line, colors[i]) && x < view.ColX(line, colors[i].Start + 1))
                return new ValuePlace(line, i, true);
        for (var i = 0; i < numbers.Count; i++)
            if (x >= view.ColX(line, numbers[i].Start + 1) - beside && x < view.ColX(line, numbers[i].End + 1) + beside)
                return new ValuePlace(line, i, false);
        return null;
    }

    // Class line mark at (x, y) px in the panel
    public FieldMark? MarkAt(float x, float y)
    {
        var lh = Doc.View.LineHeight();
        foreach (var f in Fields)
        {
            var top = Doc.View.LineY(f.Line);
            if (y < top || y >= top + lh)
                continue;
            foreach (var m in f.Marks)
                if (x >= m.X0 && x <= m.X1)
                    return m;
        }
        return null;
    }

    // Draws the last Fade frames of a numeric value as dots whose heights follow the order of the values, oldest on the left (Fade frames ago), this frame on the right
    void Spark(SpriteBatch b, TracedValue v, int frame, float x, float y, float w, float h, float glow)
    {
        var lo = float.MaxValue;
        var hi = float.MinValue;
        for (var i = 0; i < v.Count; i++)
        {
            lo = Math.Min(lo, v.Samples[i]);
            hi = Math.Max(hi, v.Samples[i]);
        }
        if (hi <= lo)
            return;
        for (var i = 0; i < v.Count; i++)
        {
            var age = frame - v.SampleAt[i];
            if (age >= TraceLog.Fade)
                continue;
            var px = x + w * (1 - (age + 1.0f) / TraceLog.Fade);
            var py = y + h * (1 - (v.Samples[i] - lo) / (hi - lo));
            b.Rect(px, py - 1, 2, 2, new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.8f * glow));
        }
    }

    // Draws a field's recent values as the same dot row as assigned values
    void SparkHistory(List<float> history, float x, float y, float w, float h)
    {
        var lo = float.MaxValue;
        var hi = float.MinValue;
        foreach (var v in history)
            if (v == v)
            {
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
        if (hi <= lo)
            return;
        for (var i = 0; i < history.Count; i++)
        {
            var v = history[i];
            if (v != v)
                continue;
            var age = history.Count - 1 - i;
            var px = x + w * (1 - (age + 1.0f) / TraceLog.Fade);
            var py = y + h * (1 - (v - lo) / (hi - lo));
            Batch.Rect(px, py - 1, 2, 2, new Color(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B, 0.8f));
        }
    }

    void Render(Editor editor, MonoText text, TextureRef face, TextureRef front, TextureRef back, bool part)
    {
        TakeRows(text);
        drawn = [];
        scrollbars.Clear();
        List<DrawCommand> covers = [];
        foreach (var c in editor.Draw(Doc.View, PxW, textH).Commands)
        {
            if (c.Line == DrawList.InFront)
                covers.Add(c);
            else if (c.Line == 0 && c.Kind == DrawKind.Rect && (c.X >= PxW - ScrollbarColumn || c.Y >= textH - ScrollbarColumn))
                scrollbars.Add(c);
            else
                drawn.Add(c);
        }
        var lh = Doc.View.LineHeight();
        // Lines whose layer changed since the last drawing start moving between layers
        Dictionary<int, bool> nowFront = [];
        List<int> visible = [];
        for (var line = Doc.View.FirstVisibleLine(); line <= Doc.View.LastVisibleLine(); line++)
        {
            visible.Add(line);
            var up = Front(Doc, line);
            nowFront[line] = up;
            if (drawnFront.GetOrNull(line) is { } was && was != up)
            {
                moving[line] = 0;
                movingToFront[line] = up;
            }
        }
        drawnFront = nowFront;

        if (Changed(part, visible, lh) is { } changed && Banded(changed, lh))
        {
            RedrawnLines = changed.Count;
            if (shiftBy != 0)
            {
                Shift(face, shiftBy);
                Shift(back, shiftBy);
                Shift(front, shiftBy);
            }
            if (changed.Count > 0)
                RenderLines(text, face, front, back, changed, changed.Select(line => Doc.View.LineY(line)));
        }
        else
        {
            RedrawnLines = -1;
            RenderLines(text, face, front, back, visible, null);
        }
        RenderCover(text, covers);
    }

    // Draws what covers the text, and what is told below it
    void RenderCover(MonoText text, List<DrawCommand> covers)
    {
        isCovered = covers.Count > 0 || textH < PxH;
        DeclareCover();
        if (CoverTexture is not { } cover)
            return;
        Begin(cover);
        DrawBand(text, noticeRows, textH, new Color(0.3f, 0.22f, 0.04f, 0.94f), new Color(1.0f, 0.93f, 0.7f));
        DrawBand(text, errorRows, PxH - BandH(text, errorRows), new Color(0.32f, 0.06f, 0.06f, 0.94f), new Color(1.0f, 0.85f, 0.82f));
        // A batch draws all its rects before its texts
        Batch.Flush();
        Batch.Begin();
        Replay(text, covers, true, null);
        End();
    }

    // Stores the commands as per-line lists, compares them with the previous ones, and returns the lines (line numbers) to redraw.
    // Line commands are compared by position from the line's top edge, so lines with the same content are not redrawn after scrolling (the texture shift amount is shiftBy).
    // For visible lines, even without commands, whether they differ from the version the game is running (layer and marks change) is put into the list.
    // Gutter line numbers (commands not tied to a line) are treated as belonging to the line whose height contains them.
    // null when bands alone cannot be redrawn (not partial, things not tied to lines changed, scroll is not an integer px or is large, lines are gone, too many lines to redraw)
    List<int>? Changed(bool part, List<int> visible, float lh)
    {
        var scroll = Doc.View.ScrollY;
        Dictionary<int, int> hashes = [];
        Dictionary<int, List<string>> texts = [];
        Dictionary<int, float> tops = [];
        foreach (var line in visible)
        {
            hashes[line] = Doc.LineChanged(line - 1) ? 1 : 0;
            texts[line] = [];
            tops[line] = Doc.View.LineY(line);
        }
        // What RenderLines adds to a line stands at the left edge of the text, also where the line has nothing in it
        var miscHash = (int)(Doc.View.LineX() * 64);
        List<string> miscTexts = [];
        foreach (var c in drawn)
        {
            var line = c.Line;
            if (line == 0 && c.Kind != DrawKind.Clip && lh > 0)
            {
                // The last line whose top edge is at most y (there are blank lines, so search instead of dividing by the line height)
                var at = 0;
                foreach (var l in visible)
                {
                    if (tops[l] > c.Y + 0.001f * lh)
                        break;
                    at = l;
                }
                if (tops.GetOrNull(at) is { } t && c.Y >= t - 0.01f && c.Y + c.H <= t + lh + 0.01f)
                    line = at;
            }
            // Clips and size-less rects draw nothing by themselves, so they are not compared (their order changes with scrolling)
            if (line == 0 && (c.Kind == DrawKind.Clip || (c.Kind == DrawKind.Rect && (c.W <= 0 || c.H <= 0))))
                continue;
            var top = line > 0 && tops.GetOrNull(line) is { } lineTop ? lineTop : 0;
            var h = c.Kind switch { DrawKind.Rect => 1, DrawKind.Text => 2, DrawKind.Clip => 3 };
            h = h * 31 + (int)(c.X * 64);
            h = h * 31 + (int)((c.Y - top) * 64);
            h = h * 31 + (int)(c.W * 64);
            h = h * 31 + (int)(c.H * 64);
            h = h * 31 + c.Color;
            if (line > 0 && hashes.GetOrNull(line) is { } had)
            {
                hashes[line] = had * 1000003 + h;
                texts[line].Add(c.Text);
            }
            else
            {
                miscHash = miscHash * 1000003 + h;
                miscTexts.Add(c.Text);
            }
        }
        var hashesBefore = drawnHashes;
        var textsBefore = drawnTexts;
        var topsBefore = drawnTops;
        var same = miscHash == drawnMiscHash && Same(miscTexts, drawnMiscTexts);
        var dy = scroll - drawnScroll;
        drawnHashes = hashes;
        drawnTexts = texts;
        drawnTops = tops;
        drawnMiscHash = miscHash;
        drawnMiscTexts = miscTexts;
        drawnScroll = scroll;
        shiftBy = 0;
        if (!part || hashesBefore is not { } beforeHashes || textsBefore is not { } beforeTexts || topsBefore is not { } beforeTops || !same)
            return null;
        if (dy != Math.Floor(dy) || Math.Abs(dy) >= textH * 0.5f)
            return null;
        // Where the text has got shorter, the lines that were at its end are still in the textures
        foreach (var (line, top) in beforeTops.Pairs())
            if (!tops.ContainsKey(line) && top - dy + lh > 0 && top - dy < textH)
                return null;
        List<int> redraw = [];
        foreach (var (key, value) in hashes.Pairs())
        {
            // Lines that did not exist before, lines whose content changed, and lines over the edge revealed by shifting (previously outside the texture)
            var top = tops[key];
            var edge = dy > 0 ? top + lh > textH - dy : (dy < 0 && top < -dy);
            if (edge || beforeHashes.GetOrNull(key) is not { } was || was != value || !Same(texts[key], beforeTexts[key]))
                redraw.Add(key);
        }
        var allowed = MaxPartialLines + (int)Math.Ceiling(Math.Abs(dy) / Math.Max(1, lh)) + 1;
        if (redraw.Count > allowed)
            return null;
        shiftBy = (int)dy;
        return redraw;
    }

    static bool Same(List<string> a, List<string> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i] != b[i])
                return false;
        return true;
    }

    // Whether every text command over a band fits within one band (text cannot be clipped by a band)
    bool Banded(List<int> changed, float lh)
    {
        foreach (var line in changed)
        {
            var top = Doc.View.LineY(line);
            foreach (var c in drawn)
            {
                if (c.Kind == DrawKind.Text && c.Y + c.H > top && c.Y < top + lh && (c.Y < top - 0.01f || c.Y + c.H > top + lh + 0.01f))
                    return false;
            }
        }
        return true;
    }

    // Draws the lines on their 3 layers: everything anew, or, if the bands of the lines are given (top edges y), only what is over these
    void RenderLines(MonoText text, TextureRef face, TextureRef front, TextureRef back, List<int> lines, List<float>? bands)
    {
        var lh = Doc.View.LineHeight();
        var x0 = Doc.View.LineX();
        var lifted = lines.Where(line => Doc.LineChanged(line - 1));
        Begin(face, bands);
        Replay(text, drawn, false, bands);
        End();

        Begin(back, bands);
        foreach (var line in lifted)
            Batch.Rect(x0 - 6, Doc.View.LineY(line) + 2, 4, lh - 4, new Color(1.0f, 0.45f, 0.45f, 0.8f));
        foreach (var error in Errors)
            if (lines.Contains(error.Line))
                Batch.Rect(x0 - 4, Doc.View.LineY(error.Line), PxW - x0 + 4, lh, new Color(1.0f, 0.2f, 0.15f, 0.22f));
        End();

        Begin(front, bands);
        foreach (var line in lifted)
            Batch.Rect(x0 - 4, Doc.View.LineY(line), EndX(line) - x0 + text.CellW + 8, lh, new Color(0.16f, 0.2f, 0.28f, 0.92f));
        Replay(text, drawn, true, bands);
        End();
    }

    // Shader that copies a texture shifted up by dy px (transparent outside the source).
    // shift is (dy / PxH, fraction of the source height used). It samples pixel centers, so with integer px the pixels stay the same
    const string CopyVs = """
        struct Uniforms { float4 shift; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float limit : TEXCOORD1; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          VSOut o;
          o.pos = float4(c.x * 2.0 - 1.0, 1.0 - c.y * 2.0, 0.0, 1.0);
          o.uv = float2(c.x, c.y + u.shift.x);
          o.limit = u.shift.y;
          return o;
        }

        """;
    const string CopyFs = """
        LUB_TEXTURE2D(src);
        struct FSIn { float2 uv : TEXCOORD0; float limit : TEXCOORD1; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float4 c = LUB_SAMPLE(src, i.uv);
          if (i.uv.y < 0.0 || i.uv.y >= i.limit) return float4(0, 0, 0, 0);
          return c;
        }

        """;
    static ShaderRef? copy = null;
    // Copy target for shifting (one per board, reused)
    TextureRef? scratch = null;

    // Shifts the contents of target up by dy px (copies shifted into scratch, then copies back).
    // What is below the text is old, and out of sight. It does not come up with the rest
    void Shift(TextureRef target, int dy)
    {
        if (copy is not { } shader || scratch is not { } between)
            return;
        Copy(shader, target, between, dy * 1.0f / PxH, textH * 1.0f / PxH);
        Copy(shader, between, target, 0, 1);
    }

    void Copy(ShaderRef shader, TextureRef src, TextureRef dst, float shift, float limit)
    {
        Gfx.BeginPass(new PassOptions { Target = dst, ClearColor = new Color(0, 0, 0, 0) });
        Gfx.Draw(shader, 4, [new Binding("src", src), new Binding("shift", new Vec4(shift, limit, 0, 0))],
            new DrawOptions { Cull = GfxCull.None, Primitive = GfxPrimitive.TriangleStrip, Depth = false });
        Gfx.EndPass();
    }

    // Shader that paints bands transparent (SpriteBatch discards transparent parts, so it cannot be used for clearing).
    // rect is the clip coordinates of the band's top left and bottom right
    const string ClearVs = """
        struct Uniforms { float4 rect; };
        ConstantBuffer<Uniforms> u;
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.0, 1.0);
        }

        """;
    const string ClearFs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(0, 0, 0, 0); }\n";
    static ShaderRef? clear = null;

    // Declares the panel shaders. lider calls it every frame, even in frames without panels, so they are not created in the frame where a file is first opened
    public static void DeclareShaders()
    {
        clear = Gfx.UseShader("lider_panel_clear", ClearVs, ClearFs);
        copy = Gfx.UseShader("lider_panel_copy", CopyVs, CopyFs);
    }

    // Makes target transparent, or, if bands are given, only these (top edge y of each, as high as a line), then starts drawing
    void Begin(TextureRef target, List<float>? bands = null)
    {
        Gfx.BeginPass(new PassOptions { Target = target, Load = bands != null ? GfxLoadAction.Load : GfxLoadAction.Clear, ClearColor = new Color(0, 0, 0, 0) });
        var lh = Doc.View.LineHeight();
        if (clear is { } c && bands is { } within)
            foreach (var y in within)
            {
                Gfx.Draw(c, 4,
                    [
                        new Binding("rect", new Vec4(-1, 1 - y / PxH * 2, 1, 1 - (y + lh) / PxH * 2)),
                    ],
                    new DrawOptions { Cull = GfxCull.None, Primitive = GfxPrimitive.TriangleStrip, Depth = false });
            }
        Batch.Begin();
    }

    // Most rows for errors, and for notices
    const int MaxErrorRows = 3;
    const int MaxNoticeRows = 6;
    // Around the rows of a band (px)
    const int BandPadX = 8;
    const int BandPadY = 4;

    // Decides what is told below the text: each error in a row, in a red band at the bottom, and the notices in a yellow one above it, in as many rows as they need.
    // At least half of the panel is for the text
    void TakeRows(MonoText text)
    {
        var most = Math.Max(1, (int)((PxH * 0.5f - 4 * BandPadY) / text.LineH));
        errorRows = Errors.Select(error => $"{(error.Line > 0 ? $"{error.Line}: " : "")}{error.Text}").Take(Math.Min(most, MaxErrorRows));
        noticeRows = [];
        foreach (var line in Notices)
            noticeRows = [.. noticeRows, .. Cells.Wrap(line, (int)((PxW - 2 * BandPadX) / text.CellW))];
        noticeRows = noticeRows.Take(Math.Min(most - errorRows.Count, MaxNoticeRows));
        textH = PxH - BandH(text, errorRows) - BandH(text, noticeRows);
    }

    // Height of the band for the rows (whole px, as the scroll of the text goes by its height)
    static int BandH(MonoText text, List<string> rows) => rows.Count == 0 ? 0 : (int)Math.Ceiling(rows.Count * text.LineH) + 2 * BandPadY;

    void DrawBand(MonoText text, List<string> rows, float top, Color back, Color ink)
    {
        if (rows.Count == 0)
            return;
        Batch.Rect(0, top, PxW, BandH(text, rows), back);
        for (var i = 0; i < rows.Count; i++)
            text.Draw(Batch, rows[i], BandPadX, top + BandPadY + i * text.LineH, ink, 0, PxW - BandPadX);
    }

    // Draws those of the commands that belong in front of the surface (front), or on it. Clipping follows all commands.
    // If bands are given, draws only things over the bands (top edge y, as high as a line), clipped to the bands
    void Replay(MonoText text, List<DrawCommand> commands, bool front, List<float>? bands)
    {
        var lh = Doc.View.LineHeight();
        clipX = 0;
        clipY = 0;
        clipW = PxW;
        clipH = PxH;
        foreach (var c in commands)
        {
            if (c.Kind == DrawKind.Clip)
            {
                clipX = c.X;
                clipY = c.Y;
                clipW = c.W;
                clipH = c.H;
                continue;
            }
            if ((c.Line == DrawList.InFront || (drawnFront.GetOrNull(c.Line) ?? false)) != front)
                continue;
            if (bands is not { } within)
            {
                Paint(text, c, clipY, clipY + clipH);
                continue;
            }
            foreach (var top in within)
            {
                var y0 = Math.Max(clipY, top);
                var y1 = Math.Min(clipY + clipH, top + lh);
                if (c.Y + c.H > y0 && c.Y < y1)
                    Paint(text, c, y0, y1);
            }
        }
    }

    // Draws a rect or a text, clipped to the current clip in x and to y0..y1 in y
    void Paint(MonoText text, DrawCommand c, float y0, float y1)
    {
        var color = Unpack(c.Color);
        if (c.Kind == DrawKind.Rect)
        {
            var x1 = Math.Max(c.X, clipX);
            var top = Math.Max(c.Y, y0);
            var x2 = Math.Min(c.X + c.W, clipX + clipW);
            var bottom = Math.Min(c.Y + c.H, y1);
            if (x2 > x1 && bottom > top)
                Batch.Rect(x1, top, x2 - x1, bottom - top, color);
        }
        else if (c.Y + c.H > y0 && c.Y < y1)
            text.Draw(Batch, c.Text, c.X, c.Y, color, clipX, clipX + clipW);
    }

    // Color packed as RGBA into 32 bits (R in the top 8 bits)
    static Color Unpack(int c)
    {
        return new Color(((c >> 24) & 255) / 255.0f, ((c >> 16) & 255) / 255.0f, ((c >> 8) & 255) / 255.0f, (c & 255) / 255.0f);
    }
}

// Top and bottom end of a cursor (positions in space)
record struct CaretEnds(Vec3 Top, Vec3 Bottom);
