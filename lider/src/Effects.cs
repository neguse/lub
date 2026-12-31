// The feedback on what happens: a save, its landing in the game, an error, typing, a jump, a move of the focus. It is light, particles and sound, and never makes input wait.
// What it shows on one code window is in the Reaction of that window. The rest flies in the space of the code screen.
using Lub;
using LiderCore;
using LiderEditor;

class Effects
{
    public Cues Cues = new Cues { };
    // How strong they are: 2 everything, 1 no sound, 0 calmer light too
    public int Juice = 2;

    // By the motion of the window: a window that grows anew from nothing starts without marks
    Dictionary<WindowMotion, Reaction> reactions = [];
    Particles particles = new Particles { };
    List<Ring> rings = [];
    // Typed characters on their way to the surface
    public List<Landing> Landings = [];
    // Flash of the whole display (1 to 0; dark first, then bright)
    public float Flash = 0;
    // Coldness of the space while the game is paused (0 to 1)
    public float Cold = 0;
    // The light that flows to the window that gets the focus (null while there is none)
    Comet? comet = null;

    // When a save landed last. Landings that follow it within RepeatSeconds are shorter
    public float LastLandAt = -100;
    const float RepeatSeconds = 2;
    // How much of the workspace it has reacted to
    int seenFixed = 0;
    int seenJumps = 0;
    Window? seenFocus = null;

    // Radius of what is in front of the front layer of the panels
    const float FrontR = Space.R - PanelView.FrontGap;

    public int ParticleCount()
    {
        var count = particles.Live.Count;
        foreach (var (_, r) in reactions.Pairs())
            count += r.Removed.Live.Count;
        return count;
    }

    public Reaction? ReactionOf(Stage stage, Window window) => stage.MotionOf(window) is { } m ? reactions.GetOrNull(m) : null;

    void Sound(string name, float volume, float pitch = 1)
    {
        if (Juice == 2)
            Cues.Play(name, volume, pitch);
    }

    // ---- What happened since the last frame

    // Called after the windows moved on (Stage.Step)
    public void Step(Stage stage, CodePanels panels, bool paused, float dt)
    {
        var w = stage.Work;
        var celebrate = w.Fixed != seenFixed;
        seenFixed = w.Fixed;
        var now = Sys.Seconds();
        var repeat = now - LastLandAt < RepeatSeconds;
        if (w.Jumps != seenJumps)
        {
            seenJumps = w.Jumps;
            // A window that the jump opened grows, which is mark enough
            if (w.FocusWindow is { } to && ReactionOf(stage, to) is { } arrived)
                arrived.Arrive = Juice > 0 ? 1 : 0;
            Sound(Cues.Move, 0.25f);
        }
        Fade(stage, dt);
        foreach (var window in w.Windows())
        {
            if (stage.MotionOf(window) is not { } m || reactions.GetOrNull(m) is not { } r)
                continue;
            var doc = window.Code().Doc();
            var view = window.Code().View();
            if (r.SeenDoc == null)
                r.SeenFailures = w.Failures;
            if (r.SeenDoc != doc)
            {
                // A window that opens or changes its tab goes by the state of that file as it is now: the change is no save and no landing
                r.SeenDoc = doc;
                r.SeenSaved = doc.Saved;
                r.SeenLanded = doc.Landed;
                r.SeenLights = doc.Lights;
                r.SeenRemoved = view.Doc.Removed;
            }
            if (window == w.FocusWindow)
                FollowCaret(window, r, doc.Lights != r.SeenLights, dt);
            else
                r.CaretShown = false;
            if (doc.Saved != r.SeenSaved)
            {
                r.SeenSaved = doc.Saved;
                r.Wave = 1;
                r.SavedAt = now;
                Sound(Cues.Save, 0.35f);
            }
            if (doc.Landed != r.SeenLanded)
            {
                r.SeenLanded = doc.Landed;
                r.LandSeconds = now - r.SavedAt;
                r.LandLabel = 2.5f;
                Land(m, r, repeat, celebrate);
                celebrate = false;
                LastLandAt = now;
            }
            // When a line finishes sinking into the surface, a wave spreads from there
            var panel = panels.Of(window);
            if (panel.Step(dt) > 0)
            {
                r.Ripple = 1;
                r.RippleAt = panel.SankAt;
            }
            // Characters that disappear from the text leave particles where they were
            if (view.Doc.Removed != r.SeenRemoved)
            {
                r.SeenRemoved = view.Doc.Removed;
                Sound(Cues.Key, 0.1f, 0.68f + Cues.Random() * 0.1f);
                Scatter(m, r, panel, view);
            }
            if (doc.Lights != r.SeenLights)
            {
                r.SeenLights = doc.Lights;
                r.Pulse = 1;
            }
            if (w.Failures != r.SeenFailures)
            {
                // A file with an error glows red, and red particles spill from it
                r.SeenFailures = w.Failures;
                if (w.ErrorsIn(doc.Path()).Count > 0)
                {
                    r.Alarm = 1;
                    r.Shake = Juice > 0 ? 1 : 0;
                    Sound(Cues.Error, 0.7f);
                    particles.Burst(m.Angle.Value, m.Y.Value, FrontR, 16, 0.35f, 0.5f, new Color(1.0f, 0.3f, 0.25f, 1), 0.6f);
                }
            }
        }
        // An error that was fixed in a file without a window is celebrated in the focused one
        if (celebrate && w.FocusWindow is { } focus && stage.MotionOf(focus) is { } here && reactions.GetOrNull(here) is { } reaction)
            Land(here, reaction, false, true);
        FollowFocus(stage);
        Fly(paused, dt);
    }

    // Lets the marks on the windows fade, and drops those of windows that are gone
    void Fade(Stage stage, float dt)
    {
        var open = stage.Work.Windows();
        Dictionary<WindowMotion, Reaction> kept = [];
        foreach (var (window, m) in stage.Motions.Pairs())
        {
            var r = reactions.GetOrNull(m) ?? new Reaction { };
            r.Fade(dt);
            if (!open.Contains(window))
                r.CaretShown = false;
            kept[m] = r;
        }
        reactions = kept;
    }

    // A save reached the game: the frame of the window shakes, the display flashes, and rings and fragments fly from the window into the space of the game.
    // Shortened while saving repeatedly. When an error is fixed, it is celebrated more than that
    void Land(WindowMotion m, Reaction r, bool repeat, bool celebrate)
    {
        var blue = new Color(0.4f, 0.95f, 1.0f, 1);
        Sound(celebrate ? Cues.Fixed : Cues.Land, celebrate ? 1 : repeat ? 0.45f : 0.8f);
        if (Juice == 0)
        {
            particles.Burst(m.Angle.Value, m.Y.Value, FrontR, 8, 0.6f, -1.2f, blue, 0.4f);
            return;
        }
        r.Shake = repeat && !celebrate ? 0.35f : 1;
        particles.Burst(m.Angle.Value, m.Y.Value, FrontR, repeat ? 10 : 28, 1.1f, -1.2f, blue, 0.45f, 2.2f);
        var size = PanelView.BaseH * m.Scale.Value;
        if (!repeat || celebrate)
        {
            Flash = 1;
            rings.Add(new Ring { Angle = m.Angle.Value, Y = m.Y.Value, Size = size });
        }
        if (!celebrate)
            return;
        // Confetti: the top reward, when what was shaking red passes
        List<Color> colors = [new Color(1, 0.82f, 0.2f), new Color(0.4f, 1, 0.55f), new Color(0.45f, 0.8f, 1), new Color(1, 0.45f, 0.7f), new Color(1, 1, 1)];
        foreach (var color in colors)
            particles.Burst(m.Angle.Value, m.Y.Value + size * 0.3f, FrontR, 16, 2.4f, -0.8f, color, 1.1f, 3);
        rings.Add(new Ring { Angle = m.Angle.Value, Y = m.Y.Value, Size = size * 0.5f, Color = colors[0] });
    }

    // Slides the caret of the focused window to where the editor last drew it (when the focus arrives, it is there at once).
    // If the text was edited, and it went on in the same line and the line got longer by as much, that part becomes a Landing: characters were typed
    void FollowCaret(Window window, Reaction r, bool isEdited, float dt)
    {
        var view = window.Code().View();
        if (view.Drawn.Carets.FirstOrNull(caret => true) is not { } first)
        {
            r.CaretShown = false;
            return;
        }
        var x = first.X;
        var y = first.Y + view.ScrollY;
        var line = view.Doc.Selected().Line1;
        var col = view.Doc.Selected().Col1;
        var length = view.Doc.Lines[line - 1].ByteCount();
        if (!r.CaretShown)
        {
            r.CaretX.Snap(x);
            r.CaretY.Snap(y);
            r.CaretShown = true;
        }
        else if (isEdited && line == r.TypedLine && col > r.TypedCol && length - r.TypedLength == col - r.TypedCol && x > r.TypedX)
        {
            Landings.Add(new Landing { Window = window, Line = line, X0 = r.TypedX, X1 = x });
            Sound(Cues.Key, 0.12f, 0.92f + Cues.Random() * 0.16f);
        }
        r.CaretX.Step(x, dt);
        r.CaretY.Step(y, dt);
        r.TypedLine = line;
        r.TypedCol = col;
        r.TypedLength = length;
        r.TypedX = x;
    }

    // Particles from where characters were taken out of the text (none if that is not seen)
    static void Scatter(WindowMotion m, Reaction r, PanelView panel, DocView view)
    {
        var at = view.RemovedAt();
        var lineH = view.LineHeight();
        if (at.Y < 0 || at.Y + lineH > view.SizeY || at.X < 0 || at.X > view.SizeX)
            return;
        r.Removed.Burst(panel.AngleAt(m.Angle.Value, m.Scale.Value, at.X), panel.YAt(m.Y.Value, m.Scale.Value, at.Y + lineH * 0.5f),
            FrontR - 0.01f, 8, 0.25f, -0.3f, new Color(0.95f, 0.75f, 0.35f, 1), 0.35f);
    }

    // When the focus moves from a window to another, light flows between them
    void FollowFocus(Stage stage)
    {
        var focus = stage.Work.FocusWindow;
        if (focus == seenFocus)
            return;
        if (seenFocus is { } before && focus is { } after && stage.MotionOf(before) is { } from && stage.MotionOf(after) is { } to)
            comet = new Comet { From = from.Angle.Value, To = to.Angle.Value, Y = to.Y.Value + PanelView.BaseH * to.Scale.Value * 0.5f };
        seenFocus = focus;
        Sound(Cues.Move, 0.15f, 1.3f);
    }

    // Moves on what flies
    void Fly(bool paused, float dt)
    {
        if (comet is { } light)
        {
            light.At += dt / Comet.Seconds;
            if (light.At >= 1)
                comet = null;
        }
        Cold = Ease.Toward(Cold, paused ? 1 : 0, dt, 0.4f);
        particles.Step(dt);
        Flash = Math.Max(0, Flash - dt / 0.22f);
        for (var i = rings.Count - 1; i >= 0; i--)
        {
            rings[i].Age += dt;
            if (rings[i].Age >= Ring.Seconds)
                rings.RemoveAt(i);
        }
        for (var i = Landings.Count - 1; i >= 0; i--)
        {
            Landings[i].Age += dt;
            if (Landings[i].Age >= Landing.Seconds)
                Landings.RemoveAt(i);
        }
    }

    // ---- What a window shows of it

    // The seconds that a save took to reach the game, for a while after it did (null else)
    public float? LandSeconds(Stage stage, Window window) => ReactionOf(stage, window) is { } r && r.LandLabel > 0 ? r.LandSeconds : null;

    // How far the frame of a window is off its place (angle and height). Another one with each call
    public Vec2 ShakeOf(WindowMotion m)
    {
        var shake = reactions.GetOrNull(m) is { } r ? r.Shake : 0;
        return new Vec2((particles.Next() - 0.5f) * 0.03f * shake * shake, (particles.Next() - 0.5f) * 0.05f * shake * shake);
    }

    // How strongly the lines with errors glow (1 to 0)
    public float AlarmOf(WindowMotion m) => reactions.GetOrNull(m) is { } r ? r.Alarm : 0;

    // Draws the caret and the marks of a window over its text. Returns where the caret is (null if it is not seen)
    public CaretEnds? DrawOn(Stage stage, CodePanels panels, Window window, WindowMotion m, Canvas world)
    {
        if (reactions.GetOrNull(m) is not { } mark)
            return null;
        var on = stage.Eye.CanvasOf(stage.ScreenFor(window), world);
        var panel = panels.Of(window);
        var view = window.Code().View();
        var focused = window == stage.Work.FocusWindow;
        var angle = m.Angle.Value;
        var y = m.Y.Value;
        var scale = m.Scale.Value;
        var z = m.Z.Value;
        foreach (var landing in Landings)
            if (landing.Window == window)
                panel.DrawLanding(on, angle, y, scale, z, landing);
        CaretEnds? caret = null;
        if (mark.CaretShown)
        {
            caret = panel.DrawCaret(on, angle, y, scale, z, mark.CaretX.Value, mark.CaretY.Value - view.ScrollY);
            // Those of a multiple selection, from the second one on, do not slide
            var carets = view.Drawn.Carets;
            for (var i = 1; i < carets.Count; i++)
                _ = panel.DrawCaret(on, angle, y, scale, z, carets[i].X, carets[i].Y);
        }
        var r = Space.R + z - PanelView.FrontGap - 0.005f;
        var size = window.UnscaledSize();
        var width = size.X * scale * r / Space.R;
        var height = size.Y * scale;
        // A save: a bright band flows from top to bottom
        if (mark.Wave > 0)
            Quad3d.CurvedSolid(on, new Color(0.6f, 0.95f, 1.0f, 0.45f * mark.Wave), angle, y + size.Y * scale * (mark.Wave - 0.5f), r, width, 0.025f * scale);
        // A line that sank: a wave up and down from it
        if (mark.Ripple > 0)
        {
            var spread = (1 - mark.Ripple) * window.PxH * 0.6f;
            var face = Space.R + z - 0.003f;
            List<float> bands = [mark.RippleAt - spread, mark.RippleAt + spread];
            foreach (var at in bands)
                if (at >= 0 && at <= view.SizeY)
                    Quad3d.CurvedSolid(on, new Color(0.6f, 0.95f, 1.0f, 0.5f * mark.Ripple), angle,
                        panel.YAt(y, scale, at) * face / Space.R, face, size.X * scale * face / Space.R, 0.012f * scale);
        }
        // An error: a red glow
        if (mark.Alarm > 0)
            Quad3d.CurvedSolid(on, new Color(1.0f, 0.2f, 0.15f, 0.25f * mark.Alarm), angle, y, r, width, height);
        DrawParticles(on, mark.Removed);
        if (!focused)
            return caret;
        // The line of the caret: a bright band between dark lines, visible on any background, after a jump, and a brief light after typing
        var lineY = y + (0.5f - (view.LineY(view.Doc.Selected().Line1) + view.LineHeight() * 0.5f) / window.PxH) * size.Y * scale;
        var lineH = view.LineHeight() / window.PxH * size.Y * scale;
        if (mark.Arrive > 0)
        {
            var dark = new Color(0, 0, 0, 0.7f * mark.Arrive);
            Quad3d.CurvedSolid(on, new Color(0.5f, 0.9f, 1.0f, 0.5f * mark.Arrive), angle, lineY, r, width, lineH);
            Quad3d.CurvedSolid(on, dark, angle, lineY + lineH * 0.55f, r, width, lineH * 0.1f);
            Quad3d.CurvedSolid(on, dark, angle, lineY - lineH * 0.55f, r, width, lineH * 0.1f);
        }
        if (mark.Pulse > 0)
            Quad3d.CurvedSolid(on, new Color(1.0f, 0.85f, 0.4f, 0.18f * mark.Pulse), angle, lineY, r, width, lineH);
        return caret;
    }

    // ---- What is seen in the space. row is the canvas of the code screen, with which it moves

    // Behind everything: while the game is paused, the space is wrapped in a cold color
    public void DrawCold(Canvas world)
    {
        if (Cold > 0.001f)
            Quad3d.CurvedSolid(world, new Color(0.25f, 0.45f, 1.0f, 0.07f * Cold), 0, 0, Space.R + 2, 2 * Math.PI * (Space.R + 2), 6);
    }

    // In front of the windows
    public void DrawFlying(Canvas row)
    {
        if (comet is { } light)
        {
            var t = light.At * light.At * (3 - 2 * light.At);
            Quad3d.Solid(row, row.Shape.Board(light.From + (light.To - light.From) * t, light.Y, FrontR - 0.02f, 0.04f, 0.04f),
                new Color(0.5f, 0.9f, 1.0f, 0.9f * (1 - light.At * 0.5f)));
        }
        DrawParticles(row, particles);
    }

    static void DrawParticles(Canvas on, Particles particles)
    {
        foreach (var p in particles.Live)
        {
            var size = (0.01f + 0.01f * p.Life / p.MaxLife) * p.Size;
            Quad3d.Solid(on, on.Shape.Board(p.Angle, p.Y, p.Radius, size, size),
                new Color(p.Color.R, p.Color.G, p.Color.B, p.Life / p.MaxLife));
        }
    }

    // In front of the inspector too
    public void DrawFront(Stage stage, Canvas row)
    {
        foreach (var ring in rings)
            DrawRing(row, ring);
        // A dark color for an instant, then a bright one, so that the flash is visible on any background
        if (Flash > 0 && row.Shape.Meet(stage.Eye.Pointed(stage.Eye.DisplayW * 0.5f, stage.Eye.DisplayH * 0.5f), Space.R) is { } middle)
            Quad3d.CurvedSolid(row, Flash > 0.8f ? new Color(0, 0, 0, 0.35f) : new Color(1, 1, 1, 0.24f * Flash), middle.Angle, 0, Space.R - 0.35f, 12, 8);
        DrawFocusCue(stage, row);
    }

    // 4 bars that get thinner as they spread
    static void DrawRing(Canvas row, Ring ring)
    {
        var t = ring.Age / Ring.Seconds;
        var size = ring.Size * (1 + 0.9f * t);
        var bar = 0.035f * (1 - t) * (1 - t) + 0.002f;
        var r = FrontR - 0.03f;
        var da = size * 0.5f / r;
        Quad3d.CurvedSolid(row, ring.Color, ring.Angle, ring.Y + size * 0.5f, r, size, bar);
        Quad3d.CurvedSolid(row, ring.Color, ring.Angle, ring.Y - size * 0.5f, r, size, bar);
        Quad3d.CurvedSolid(row, ring.Color, ring.Angle - da, ring.Y, r, bar, size);
        Quad3d.CurvedSolid(row, ring.Color, ring.Angle + da, ring.Y, r, bar, size);
    }

    // In XR, half of the angle that counts as in view, and the angle from where one looks to the row of dots
    const float CueFov = 0.5f;
    const float CueOffset = 0.35f;

    // In XR, when the focused window is out of view, a row of dots beside where one looks shrinks toward it
    static void DrawFocusCue(Stage stage, Canvas row)
    {
        if (!stage.Eye.InXr || stage.Work.FocusWindow is not { } window || row.Shape.Meet(stage.Eye.Gaze, Space.R) is not { } at)
            return;
        var side = Space.OffView(at.Angle, stage.AngleOf(window), window.UnscaledSize().X * window.Scale * 0.5f / Space.R, CueFov);
        for (var i = 0; side != 0 && i < 3; i++)
        {
            var size = 0.05f - i * 0.015f;
            Quad3d.Solid(row, row.Shape.Board(at.Angle + side * (CueOffset + i * 0.05f), at.Y, FrontR - 0.02f, size, size),
                new Color(0.5f, 0.9f, 1.0f, 0.9f));
        }
    }
}

// What Effects shows on one code window, and how much of that window it has reacted to. The marks go from 1 to 0
class Reaction
{
    // The frame shakes, and the line that a jump went to is marked
    public float Shake = 0;
    public float Arrive = 0;
    // The band of a save, the light on the typed line, and the red glow of an error
    public float Wave = 0;
    public float Pulse = 0;
    public float Alarm = 0;
    // The wave from a line that sank into the surface, and where it starts (px of the window)
    public float Ripple = 0;
    public float RippleAt = 0;
    // The particles of characters that were taken out of the text
    public Particles Removed = new Particles { };
    // When it was saved, how long that took to reach the game, and for how many seconds the title still tells it
    public float SavedAt = 0;
    public float LandSeconds = 0;
    public float LandLabel = 0;
    // The caret as it is seen (x is px of the window, y is px from the start of the text).
    // It settles in about 0.2 seconds without overshoot, to keep up with typing
    public Spring CaretX = new Spring { Value = 0, Stiffness = 1600, Damping = 80 };
    public Spring CaretY = new Spring { Value = 0, Stiffness = 1600, Damping = 80 };
    public bool CaretShown = false;
    // The cursor in the last frame (line and byte column), the byte length of its line, and the x of the caret
    public int TypedLine = 0;
    public int TypedCol = 0;
    public int TypedLength = 0;
    public float TypedX = 0;
    // The file that the window showed, and what of it was seen. Another tab starts anew
    public Document? SeenDoc = null;
    public int SeenRemoved = 0;
    public int SeenSaved = 0;
    public int SeenFailures = 0;
    public int SeenLanded = 0;
    public int SeenLights = 0;

    public void Fade(float dt)
    {
        Shake = Math.Max(0, Shake - dt / 0.3f);
        Arrive = Math.Max(0, Arrive - dt / 0.4f);
        LandLabel = Math.Max(0, LandLabel - dt);
        Wave = Math.Max(0, Wave - dt / 0.45f);
        Pulse = Math.Max(0, Pulse - dt / 0.25f);
        Alarm = Math.Max(0, Alarm - dt / 0.8f);
        Ripple = Math.Max(0, Ripple - dt / 0.6f);
        Removed.Step(dt);
    }
}

// Light on its way from the angle From to the angle To, at the height Y
class Comet
{
    public const float Seconds = 0.3f;
    public required float From;
    public required float To;
    public required float Y;
    // From 0 to 1
    public float At = 0;
}
