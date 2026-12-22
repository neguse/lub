// The game in its edited version: compiled from the unsaved text of open files (GameBuild's draft) and run next to the saved version (GameApp).
// The text is passed to the compile after typing has paused for Settle seconds.
// When opened and when recreated (the first module and restart), copies the state of the saved version (App.Save and App.Load).
// Paused while the saved version is paused. The value tree and the execution record look only at the saved version.
using Lub;

namespace LiderCore;

static class DraftGame
{
    // Seconds after typing stops before the text is passed to the compile
    public const float Settle = 0.3f;
    // Slot number of the saved copy used to copy state (in a range that does not overlap the numbers AppTimeline uses)
    const int StateSlot = 1000000;

    public static GameBuild? Build = null;
    public static AppRef? Ref = null;
    public static TextureRef? Target = null;
    public static readonly InputMap Map = new InputMap { };
    // Why the state could not be copied (empty if it was copied)
    public static string Notice = "";
    // Copies the saved version's state before the next Step
    public static bool CopyPending = false;
    // Number of times the state was copied
    public static int Copies = 0;
    // The text passed to the compile, and per text, the seconds since it last changed
    static readonly Dictionary<string, string> settled = [];
    static readonly Dictionary<string, string> typing = [];
    static readonly Dictionary<string, float> quiet = [];
    static bool running = false;
    static int seenRestarts = 0;

    public static bool Shown() => Build != null;

    // Label of the side-by-side window (also says so if the compile failed)
    public static string Label()
    {
        if (Build is not { } build || (build.LastKind != "error" && build.LastKind != "faulted"))
            return "編集中";
        return build.Revision > 0 ? "編集中 (変換エラー: 最後に通った版)" : "編集中 (変換エラー)";
    }

    // Opens the edited version (the same game as the saved version)
    public static void Open(string project)
    {
        Build = GameBuild.Make(project, "draft");
        settled.Clear();
        typing.Clear();
        quiet.Clear();
        running = false;
        Notice = "";
    }

    // Closes it (it stops declaring, so the app closes on the next frame)
    public static void Close()
    {
        Build = null;
        Ref = null;
        Target = null;
        Notice = "";
    }

    // Advances 1 frame. docs are the open files (their unsaved text is used).
    // Does not advance if paused (the saved version is paused); w, h, keyboard and mouse are the same as GameApp.Step
    // Whether it is placed in Space (same as GameApp.InSpace)
    public static bool InSpace = false;

    public static void Step(float dt, bool keyboard, bool mouse, bool paused, int w, int h, Dictionary<string, Document> docs)
    {
        if (Build is not { } build)
            return;
        Settled(dt, docs);
        Dictionary<string, string> unsaved = [];
        foreach (var (key, value) in settled.Pairs())
            unsaved[key] = value;
        build.Unsaved = unsaved;
        build.Tick(dt);
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        Map.Set(w, h);
        var target = Gfx.UseTextureEmpty("lider_draft", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Target = target;
        if (build.ModulePath == "" || Target == null)
            return;
        // The module name (<Entry>.draft.tcsb) differs from the entry, so the entry is passed
        var ref1 = App.Use("lider_draft_app", build.ModulePath, build.Entry);
        Ref = ref1;
        // The copy happens after the saved version has advanced this frame. The copied version is already at the same frame, so it does not advance this frame
        if (CopyPending && GameApp.Ref != null && running)
        {
            CopyState();
            return;
        }
        if (paused)
            return;
        var input = new StepInput { MouseAt = new Vec2(Map.X(), Map.Y()) };
        input.Keyboard = keyboard;
        input.Mouse = mouse;
        GameApp.ShowViewer(input, InSpace, target);
        _ = App.Step(ref1, target, dt, input);
        // Copies the saved version's state when it first runs and when it is recreated
        var status = App.Status(ref1);
        if ((status.Running && !running) || status.Restarts != seenRestarts)
            CopyPending = true;
        running = status.Running;
        seenRestarts = status.Restarts;
    }

    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    public static void Send(InputEvent e)
    {
        // TODO(tcs): put the event into StepInput.Events of the next App.Step
        if (Ref is { } ref1)
            App.SendEvent(ref1, Map.Event(e));
    }

    // Copies the saved version's current state into the edited version. If it cannot, puts the reason in Notice
    static void CopyState()
    {
        CopyPending = false;
        string? error = null;
        error = App.Save(GameApp.Ref ?? throw new Exception("no ref1"), StateSlot);
        // TODO(tcs): error may be null here
        // TODO(tcs): error gets its value from what this gives now
        if (error != null || !App.Load(Ref ?? throw new Exception("no ref1"), StateSlot, out error))
        {
            Notice = $"編集中の版に、保存した版の状態を写せません: {error ?? ""} (編集中の版は最初から動いています)";
            Console.WriteLine($"lider: draft state not copied: {error ?? ""}");
        }
        else
        {
            Notice = "";
            Copies++;
            Console.WriteLine("lider: draft state copied");
        }
        App.Drop(StateSlot);
    }

    // Puts the unsaved texts whose typing has paused for Settle seconds into settled (by full path). Saved files are removed from settled
    static void Settled(float dt, Dictionary<string, Document> docs)
    {
        List<string> dirty = [];
        foreach (var (key, value) in docs.Pairs())
        {
            var doc = value;
            if (!doc.Dirty())
                continue;
            var path = key;
            dirty.Add(path);
            var text = doc.Lines().Join("\n");
            if (typing.GetOrNull(path) is not { } before || before != text)
            {
                typing[path] = text;
                quiet[path] = 0;
                continue;
            }
            quiet[path] += dt;
            if (quiet[path] >= Settle)
                settled[path] = text;
        }
        foreach (var path in [.. settled.Pairs().Select(pair => pair.Key)])
            if (!dirty.Contains(path))
            {
                settled.Remove(path);
                typing.Remove(path);
                quiet.Remove(path);
            }
    }

}
