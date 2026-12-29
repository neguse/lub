// One version of the game: it runs in an app of its own and draws to a texture of the size of the window that shows it (GameView).
// lider copies that texture into the window (ScreenView) and draws its own things on top.
// Its values, execution record and load, and what is drawn in its picture, are read here. All are empty before the first Step.
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

// What the game sees of the viewer in a frame.
// Camera is the one with which lider views Space (same format as XrView.ViewProjection) while the game is placed there.
// It is null while the game is a picture: XR looks inactive to the game then, and it draws with its own camera
record struct GameInput(bool Keyboard, bool Mouse, Mat4? Camera);

// A value for the place at path (Inspect's Path) in the running objects, as Sys.InspectSet reads it
record struct PutValue(string Path, string Text);

class GameVersion
{
    // Tells the versions apart in the names of apps and textures and in the arrangements
    public required string Name;
    // The app and the picture it draws (null until they are first declared)
    public AppRef? Ref = null;
    public TextureRef? Picture = null;
    // The mapping from input positions to pixels of the picture
    public InputMap Map = new InputMap { };
    // Its recorded frames, with which it pauses and goes back (null for a version of which none are recorded)
    public AppTimeline? Timeline = null;
    // The texts that it runs in the place of the files on the disk, by path
    Dictionary<string, string> given = [];
    // What Put wrote last
    List<PutValue> put = [];
    // Events for the next Step
    List<InputEvent> events = [];
    // What Changed saw last
    public bool Running = false;
    int reloads = 0;
    int restarts = 0;
    List<BuildError> errors = [];

    // Declares its app and its picture of w x h pixels for this frame (without a project, only the picture)
    public void Declare(string project, int w, int h)
    {
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        Map.Set(w, h);
        Picture = Gfx.UseTextureEmpty($"lider_{Name}", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        if (project != "")
            Ref = App.Use($"lider_{Name}_app", project, Options.Entry);
    }

    // It is not declared any more, so its app closes with this frame
    public void Close()
    {
        Ref = null;
        Picture = null;
    }

    // Runs these texts in the place of the files with these paths from the next Step on, and every other file as it is on the disk. dir is the directory of the game
    public void RunWith(string dir, Dictionary<string, string> texts)
    {
        if (Ref is not { } app)
            return;
        foreach (var (path, text) in texts.Pairs())
            if (given.GetOrNull(path) != text)
                App.Edit(app, Paths.From(dir, path), text);
        foreach (var (path, _) in given.Pairs())
            if (!texts.ContainsKey(path))
                App.Edit(app, Paths.From(dir, path), null);
        given = texts;
    }

    // The text that runs in the place of the file with this path (null if the file does)
    public string? GivenFor(string path) => given.GetOrNull(path);

    // Holds the running objects at these values, though the game may write others in every frame.
    // While paused, the state before the paused frame has them once: each write forgets the frames after it
    public void Put(List<PutValue> values)
    {
        var isNew = values.Count != put.Count;
        for (var i = 0; i < values.Count && !isNew; i++)
            isNew = values[i] != put[i];
        put = values;
        if (Ref is not { } app)
            return;
        foreach (var value in values)
            if (Timeline is not { } t || t.Position < 0)
                _ = Sys.InspectSet(app, value.Path, value.Text);
            else if (isNew)
                _ = t.Edit(app, () => Sys.InspectSet(app, value.Path, value.Text));
    }

    // Passes an event with the next Step. Its position is the one that Map was pointed at
    public void Send(InputEvent e)
    {
        events.Add(Map.Event(e));
    }

    // Leaves out a frame: the events for it are gone
    public void Skip()
    {
        events = [];
    }

    // Runs one frame of the game. false if nothing runs yet or the frame failed
    public bool Step(float dt, GameInput seen)
    {
        var sent = events;
        events = [];
        if (Ref is not { } app || Picture is not { } picture)
            return false;
        var input = new StepInput { MouseAt = Map.At(), Keyboard = seen.Keyboard, Mouse = seen.Mouse, Events = sent };
        ShowViewer(input, seen.Camera, picture);
        return Timeline is { } t ? t.Step(app, picture, dt, input) : App.Step(app, picture, dt, input);
    }

    // In Space the game gets the eyes of XR as they are, or without XR the camera of lider as an eye whose render target is the picture
    static void ShowViewer(StepInput input, Mat4? camera, TextureRef picture)
    {
        if (camera is not { } view)
        {
            input.Xr = false;
            return;
        }
        if (Xr.Active())
            return;
        // Two eyes are required, so the right eye gets a small throwaway render target
        var spare = Gfx.UseTextureEmpty("lider_game_spare_eye", 8, 8, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        input.Eyes = [new StepEye(picture, view), new StepEye(spare, view)];
    }

    public AppStatus Status() => Ref is { } app ? App.Status(app) : new AppStatus(false, 0, 0, [], [], null);

    // What happened to it since the last call (after a Step)
    public Change Changed()
    {
        var status = Status();
        var change = new Change { Started = status.Running && !Running, Restarted = status.Restarts != restarts };
        change.Reloaded = change.Restarted || status.Reloads != reloads;
        if (change.Reloaded)
            change.Notes = status.ReloadNotes;
        // There is one only when the state could not go on with what was saved
        if (change.Restarted)
            change.Notes = [.. change.Notes.Select(note => note with { Text = $"ゲームは最初からやり直しました: {note.Text}" })];
        if (!Same(status.BuildErrors, errors))
            change.Errors = status.BuildErrors;
        // The frames from before the start are another run
        if (change.Restarted && Timeline is { } t)
            t.Clear();
        Running = status.Running;
        reloads = status.Reloads;
        restarts = status.Restarts;
        errors = status.BuildErrors;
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

    // Starts the game over (from Init, with the next Step)
    public void Restart()
    {
        if (Ref is { } app)
            App.Restart(app);
    }

    // Writes text to the value at path (Inspect's Path). null if done, else why not, and the value stays.
    // With recorded frames it is the state before the paused frame that changes, and the frames after it are forgotten
    public string? Set(string path, string text)
    {
        if (Ref is not { } app)
            return "ゲームがまだ動いていない";
        return Timeline is { } t ? t.Edit(app, () => Sys.InspectSet(app, path, text)) : Sys.InspectSet(app, path, text);
    }

    // Writes the state to save slot number slot (App.Save). null if done, else why not
    public string? Save(int slot) => Ref is { } app ? App.Save(app, slot) : "ゲームがまだ動いていない";

    // Loads save slot number slot (App.Load). null if done, else why not, and the state stays.
    // While paused it forgets the recorded frames and goes on from the loaded state: a paused frame would take its own state again
    public string? Load(int slot)
    {
        if (Ref is not { } app)
            return "ゲームがまだ動いていない";
        if (App.Load(app, slot) is { } reason)
            return reason;
        if (Timeline is { } t && t.Position >= 0)
            t.Clear();
        return null;
    }

    // Looks up what is drawn at position uv in the picture (top-left is 0,0, bottom-right is 1,1). The answer comes with PickResult
    public void Pick(Vec2 uv)
    {
        if (Ref is { } app)
            Gfx.Pick(app, Gfx.MainTex, (int)(uv.X * Map.W), (int)(uv.Y * Map.H));
    }

    public PickHit? PickResult() => Ref is { } app ? Gfx.PickResult(app) : null;

    public List<InspectNode> Inspect(string path, int offset, int count) => Ref is { } app ? Sys.Inspect(app, path, offset, count) : [];

    public List<InspectInstance> InspectInstances(int maxDepth, int maxChildren) =>
        Ref is { } app ? Sys.InspectInstances(app, maxDepth, maxChildren) : [];

    public void InspectPin(string key, string path)
    {
        if (Ref is { } app)
            Sys.InspectPin(app, key, path);
    }

    public bool InspectPinned(string key, string id) => Ref is { } app && Sys.InspectPinned(app, key, id);

    // The lines passed in the last frame, and only by the instance that is pinned under key unless it is empty
    public List<string> TakeTraceFor(string key) => Ref is { } app ? Sys.TakeTraceFor(app, key) : [];

    public List<TraceValue> TakeValues() => Ref is { } app ? Sys.TakeValues(app) : [];

    public void ProfileLines(bool on)
    {
        if (Ref is { } app)
            Sys.ProfileLines(app, on);
    }

    public List<ProfileLine> TakeProfile() => Ref is { } app ? Sys.TakeProfile(app) : [];

    public List<GcPause> TakeGcPauses() => Ref is { } app ? Sys.TakeGcPauses(app) : [];

    public List<KeptObject> TakeKept() => Ref is { } app ? Sys.TakeKept(app) : [];

    public List<GpuPass> TakeGpuPasses() => Ref is { } app ? Sys.TakeGpuPasses(app) : [];
}

// What happened to a version since the last look
class Change
{
    // It runs for the first time
    public bool Started = false;
    // A reload was applied, or it started over
    public bool Reloaded = false;
    public bool Restarted = false;
    // What the reload could not keep, or that it kept nothing
    public List<ReloadNote> Notes = [];
    // The errors of the last build when they are others than before (null if they are not; empty when it passed)
    public List<BuildError>? Errors = null;
}
