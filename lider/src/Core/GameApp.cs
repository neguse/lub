// The saved version of the game lider opens and runs (lub's App.Use). The edited version is DraftGame.
// The game runs in a VM separate from lider and draws to a texture the same size as the window showing the game picture (GameView).
// lider copies that texture into the window (ScreenView) and draws its own things on top.
// Pause, step back and step forward use the state and input recorded per frame (Lubx.AppTimeline).
using Lub;
using Lubx;

namespace LiderCore;

static class GameApp
{
    // The game (.csproj, directory, or compiled .tcsb). If empty, nothing is opened
    public static string Project = "";
    // Path of the module (.tcsb) to open. If Project is a .tcsb, that; otherwise what Build compiled. If empty, nothing is opened
    public static string Module = "";
    // Compile of the saved version (no compile if Project is a .tcsb)
    // TODO(tcs): a field cannot start with a call: set it in Init(), or let GameBuild be made with new
    public static GameBuild Build = GameBuild.Make("");
    // The opened game (null until the first Step)
    public static AppRef? Ref = null;
    // Texture the game draws to (same size as the window showing the game)
    public static TextureRef? Target = null;
    // On-screen rectangle of the window showing the game (to correct pick positions) and the mapping from input positions to game pixels
    public static readonly InputMap Map = new InputMap { };
    static AppTimeline? timeline = null;
    // Number of applied reloads, number of recreations, and the diagnostic of the last build (values seen last time; changes are reported in Changed)
    static int seenReloads = 0;
    static int seenRestarts = 0;
    static string seenError = "";
    // Whether the last Step advanced (false if the module could not be loaded or OnFrame failed)
    public static bool Stepped = false;
    // Number of frames the game advanced (frames spent paused or recreating are not counted)
    public static int Frames = 0;

    // Sets the number of frames to record (0 = no recording). Previous records are discarded
    public static void Keep(int frames)
    {
        if (timeline is { } t) t.Clear();
        timeline = frames > 0 ? AppTimeline.Make(frames) : null;
    }

    // Discards the recorded frames and resumes if paused (call after loading state from outside; if it stays paused, the state is reverted to the paused frame's state)
    public static void Forget()
    {
        if (timeline is { } t) t.Clear();
    }

    // Rewrites the state of the paused frame (AppTimeline.Edit). false if not paused
    public static bool Edit(Func<bool> change)
    {
        return timeline is { } t && Ref is { } ref1 && t.Edit(ref1, change);
    }

    // Number of recorded frames
    public static int Count() => timeline is { } t ? t.Count : 0;
    // Paused position (how many frames back; -1 if not paused)
    public static int Position() => timeline is { } t ? t.Position : -1;

    // Pauses at the frame back frames ago (does nothing if there is no record)
    public static void Pause(int back)
    {
        if (timeline is { } t) t.Pause(back);
    }

    // Resumes from the paused frame
    public static void Resume()
    {
        if (timeline is { } t) t.Resume();
    }

    // Recreates the game from scratch (starting from OnInit at the beginning of the next Step)
    public static void Restart()
    {
        if (Ref is { } ref1)
            App.Restart(ref1);
    }

    // Texture version. Recreated when the size changes (UseTexture does not change the size if the version is the same)
    public static int SizeVersion(int w, int h)
    {
        return w * 16384 + h;
    }

    // Passes an event to the game's OnEvent. The position is the in-picture position passed earlier with Map.Point, converted to texture pixels (Map)
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    public static void Send(InputEvent e)
    {
        // TODO(tcs): put the event into StepInput.Events of the next App.Step
        if (Ref is { } ref1)
            App.SendEvent(ref1, Map.Event(e));
    }

    // Opens the game (call after setting Project and before Step)
    public static void Open(string project)
    {
        Project = project;
        Build = GameBuild.Make(project);
        Module = Build.Needed() ? "" : project;
    }

    // Advances the game 1 frame.
    // w and h are the picture size in pixels. The mouse position is passed beforehand with Map.Point.
    // keyboard and mouse say whether each is shown to the game
    // Whether it is placed in Space.
    // If it is, the game sees the viewer: during XR the eyes as they are, otherwise lider's camera (SpaceVp), passed as an eye whose render target is the picture (target).
    // If it is not, XR looks inactive to the game, and the game draws to the picture with its own camera
    public static bool InSpace = false;
    // view-projection of the camera with which lider views Space (same format as Xr.View: row-major, forward -Z; Lider sets it every frame)
    public static List<float>? SpaceVp = null;

    // Writes the viewer shown to the game into input
    public static void ShowViewer(StepInput input, bool inSpace, TextureRef target)
    {
        if (!inSpace)
        {
            input.Xr = false;
            return;
        }
        if (Xr.Active() || SpaceVp is not { } spaceVp)
            return;
        // Two eyes are required, so the right eye gets a small throwaway render target
        var spare = Gfx.UseTextureEmpty("lider_game_spare_eye", 8, 8, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        // TODO(tcs): XrTargets of StepInput is gone
        input.XrTargets = [target, spare];
        // TODO(tcs): XrViewProjections of StepInput is gone
        input.XrViewProjections = [spaceVp, spaceVp];
    }

    public static void Step(float dt, bool keyboard, bool mouse, int w, int h)
    {
        Stepped = false;
        if (Build.Needed())
        {
            Build.Tick(dt);
            Module = Build.ModulePath;
        }
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        Map.Set(w, h);
        var target = Gfx.UseTextureEmpty("lider_game", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Target = target;
        if (Module != "" && Target != null)
        {
            var ref1 = Build.Needed() ? App.Use("lider_game_app", Module, Build.Entry) : App.Use("lider_game_app", Module, "");
            Ref = ref1;
            var input = new StepInput { MouseAt = new Vec2(Map.X(), Map.Y()) };
            input.Keyboard = keyboard;
            input.Mouse = mouse;
            ShowViewer(input, InSpace, target);
            var paused = Position() >= 0;
            Stepped = timeline is { } t ? t.Step(ref1, target, dt, input) : App.Step(ref1, target, dt, input);
            if (Stepped && !paused)
                Frames++;
        }
    }

    // Call after Step
    public static Change Changed()
    {
        var change = new Change { };
        if (Ref is not { } ref1)
            return change;
        var status = App.Status(ref1);
        if (status.Reloads != seenReloads)
        {
            change.Reloaded = true;
            change.Notes = status.ReloadNotes;
        }
        if (status.Restarts != seenRestarts)
        {
            change.Reloaded = true;
            change.Restarted = true;
            // The previous VM's state cannot be loaded into a recreated VM
            if (timeline is { } t) t.Clear();
        }
        if (status.BuildError != seenError && status.BuildError != "")
            change.BuildError = status.BuildError;
        // Diagnostics from lider's compile and notices about applied diffs (notices are passed on the frame the game read the diff)
        if (Build.PendingErrors != "")
        {
            change.BuildError = Build.PendingErrors;
            Build.PendingErrors = "";
        }
        if (change.Reloaded && Build.PendingNotes != "")
        {
            change.Notes = Build.PendingNotes;
            Build.PendingNotes = "";
        }
        seenReloads = status.Reloads;
        seenRestarts = status.Restarts;
        seenError = status.BuildError;
        return change;
    }

    // Reads values of the saved version (values of the version lider watches are read with Watched)
    public static List<InspectNode> Inspect(string path, int offset, int count)
    {
        return Ref is { } ref1 ? Sys.Inspect(ref1, path, offset, count) : [];
    }
}

// What happened to the game since the previous call
class Change
{
    // A reload was applied or the game was recreated (the saved version is running)
    public bool Reloaded = false;
    // Recreated
    public bool Restarted = false;
    // Notice about the applied diff (empty if none)
    public string Notes = "";
    // Newly arrived build diagnostic (empty if none)
    public string BuildError = "";
}
