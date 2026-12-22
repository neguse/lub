// The saved version of the game lider opens and runs (App.Use). The edited version is DraftGame.
// The game runs in an app of its own and draws to a texture the same size as the window showing the game picture (GameView).
// lider copies that texture into the window (ScreenView) and draws its own things on top.
// Pause, step back and step forward use the state and input recorded per frame (Lubx.AppTimeline).
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

static class GameApp
{
    // The game (its .csproj, or a .tcsb). If empty, nothing is opened
    public static string Project = "";
    // The opened game (null until the first Step)
    public static AppRef? Ref = null;
    // Texture the game draws to (same size as the window showing the game)
    public static TextureRef? Target = null;
    // The mapping from input positions to game pixels
    public static InputMap Map = new InputMap { };
    static AppTimeline? timeline = null;
    // Events for the next Step
    static List<InputEvent> events = [];
    // Number of applied reloads, number of starts, and the errors of the last build (values seen last time; changes are reported in Changed)
    static int seenReloads = 0;
    static int seenRestarts = 0;
    static List<BuildError> seenErrors = [];
    // Whether the last Step advanced (false if nothing runs yet or Frame failed)
    public static bool Stepped = false;
    // Number of frames the game advanced (frames spent paused are not counted)
    public static int Frames = 0;
    // Whether it is placed in Space.
    // If it is, the game sees the viewer: during XR the eyes as they are, otherwise lider's camera (SpaceVp), passed as an eye whose render target is the picture (target).
    // If it is not, XR looks inactive to the game, and the game draws to the picture with its own camera
    public static bool InSpace = false;
    // view-projection of the camera with which lider views Space (same format as XrView.ViewProjection; Lider sets it every frame)
    public static Mat4? SpaceVp = null;

    // Sets the number of frames to record (0 disables recording)
    public static void Keep(int frames)
    {
        Forget();
        timeline = frames > 0 ? new AppTimeline { Capacity = frames } : null;
    }

    // Discards the recorded frames and resumes if paused (call after loading state from outside; if it stays paused, the state is reverted to the paused frame's state)
    public static void Forget()
    {
        if (timeline is { } t)
            t.Clear();
    }

    // Rewrites the state of the paused frame (AppTimeline.Edit). null if done, else why not
    public static string? Edit(Func<string?> change) =>
        timeline is { } t && Ref is { } app ? t.Edit(app, change) : "止めた frame の状態を読み書きできません";

    // Number of recorded frames
    public static int Count() => timeline is { } t ? t.Count : 0;
    // Paused position (how many frames back; -1 if not paused)
    public static int Position() => timeline is { } t ? t.Position : -1;

    // Pauses at the frame back frames ago (does nothing if there is no record)
    public static void Pause(int back)
    {
        if (timeline is { } t)
            t.Pause(back);
    }

    // Resumes from the paused frame
    public static void Resume()
    {
        if (timeline is { } t)
            t.Resume();
    }

    // Starts the game over (from Init, with the next Step)
    public static void Restart()
    {
        if (Ref is { } app)
            App.Restart(app);
    }

    // Passes an event to the game with the next Step. The position is the in-picture position passed earlier with Map.Point, converted to texture pixels (Map)
    public static void Send(InputEvent e)
    {
        events.Add(Map.Event(e));
    }

    // Opens the game (call before Step)
    public static void Open(string project)
    {
        Project = project;
    }

    // Directory of the game (work if there is no game)
    public static string Dir() => Project == "" ? "work" : Paths.Dirname(Project) ?? ".";

    // Writes the viewer shown to the game into input
    public static void ShowViewer(StepInput input, bool inSpace, TextureRef target)
    {
        if (!inSpace)
        {
            input.Xr = false;
            return;
        }
        if (Xr.Active() || SpaceVp is not { } vp)
            return;
        // Two eyes are required, so the right eye gets a small throwaway render target
        var spare = Gfx.UseTextureEmpty("lider_game_spare_eye", 8, 8, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        input.Eyes = [new StepEye(target, vp), new StepEye(spare, vp)];
    }

    // Advances the game 1 frame.
    // w and h are the picture size in pixels. The mouse position is passed beforehand with Map.Point.
    // keyboard and mouse say whether each is shown to the game
    public static void Step(float dt, bool keyboard, bool mouse, int w, int h)
    {
        Stepped = false;
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        Map.Set(w, h);
        var target = Gfx.UseTextureEmpty("lider_game", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Target = target;
        var sent = events;
        events = [];
        if (Project == "")
            return;
        var app = App.Use("lider_game_app", Project, Options.Entry);
        Ref = app;
        var input = new StepInput { MouseAt = Map.At(), Keyboard = keyboard, Mouse = mouse, Events = sent };
        ShowViewer(input, InSpace, target);
        var paused = Position() >= 0;
        Stepped = timeline is { } t ? t.Step(app, target, dt, input) : App.Step(app, target, dt, input);
        if (Stepped && !paused)
            Frames++;
    }

    // Call after Step
    public static Change Changed()
    {
        var change = new Change { };
        if (Ref is not { } app)
            return change;
        var status = App.Status(app);
        if (status.Reloads != seenReloads)
            change.Reloaded = true;
        if (status.Restarts != seenRestarts)
        {
            change.Reloaded = true;
            change.Restarted = true;
            // The frames from before the start are another run
            Forget();
        }
        if (!Same(status.BuildErrors, seenErrors))
            change.Errors = status.BuildErrors;
        seenReloads = status.Reloads;
        seenRestarts = status.Restarts;
        seenErrors = status.BuildErrors;
        return change;
    }

    static bool Same(List<BuildError> a, List<BuildError> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i] != b[i])
                return false;
        return true;
    }

    // Reads values of the saved version (values of the version lider watches are read with Watched)
    public static List<InspectNode> Inspect(string path, int offset, int count) => Ref is { } app ? Sys.Inspect(app, path, offset, count) : [];
}

// What happened to the game since the previous call
class Change
{
    // The saved version is running: a reload was applied, or the game started over
    public bool Reloaded = false;
    // Started over
    public bool Restarted = false;
    // The errors of the last build when they are others than before (null if they are not; empty when it passed)
    public List<BuildError>? Errors = null;
}
