// The game in its edited version: a second app of the same project whose open files have their unsaved text (App.Edit), next to the saved version (GameApp).
// A text is passed on after typing has paused for Settle seconds.
// When opened and when it started over, copies the state of the saved version (App.Save and App.Load).
// Paused while the saved version is paused. The value tree and the execution record look only at the watched version (Watched).
using Lub;
using LiderEditor;

namespace LiderCore;

static class DraftGame
{
    // Seconds after typing stops before the text is passed on
    public const float Settle = 0.3f;
    // Slot number of the saved copy used to copy state (in a range that does not overlap the numbers AppTimeline uses)
    const int StateSlot = 1000000;

    static bool shown = false;
    public static AppRef? Ref = null;
    public static TextureRef? Target = null;
    public static InputMap Map = new InputMap { };
    static List<InputEvent> events = [];
    // Why the state could not be copied (empty if it was copied)
    public static string Notice = "";
    // Copies the saved version's state before the next Step
    public static bool CopyPending = false;
    // Number of times the state was copied
    public static int Copies = 0;
    // Whether it is placed in Space (same as GameApp.InSpace)
    public static bool InSpace = false;
    // Per unsaved file: the text it had last, the seconds since it changed, and whether the app has it
    static Dictionary<string, DraftText> texts = [];
    static bool running = false;
    static int seenRestarts = 0;

    public static bool Shown() => shown;

    public static AppStatus Status() => Ref is { } app ? App.Status(app) : new AppStatus(false, 0, 0, [], []);

    // Label of the side-by-side window (also says so if the build failed)
    public static string Label()
    {
        var status = Status();
        if (status.BuildErrors.Count == 0)
            return "編集中";
        return status.Running ? "編集中 (変換エラー: 最後に通った版)" : "編集中 (変換エラー)";
    }

    // Opens the edited version
    public static void Open()
    {
        shown = true;
        texts.Clear();
        running = false;
        Notice = "";
    }

    // Closes it (it stops declaring, so the app closes on the next frame)
    public static void Close()
    {
        shown = false;
        Ref = null;
        Target = null;
        Notice = "";
    }

    // Advances 1 frame. docs are the open files (their unsaved text is used).
    // Does not advance if paused (the saved version is paused); w, h, keyboard and mouse are the same as GameApp.Step
    public static void Step(float dt, bool keyboard, bool mouse, bool paused, int w, int h, Dictionary<string, Document> docs)
    {
        var sent = events;
        events = [];
        if (!shown || GameApp.Project == "")
            return;
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        Map.Set(w, h);
        var target = Gfx.UseTextureEmpty("lider_draft", w, h, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Target = target;
        var app = App.Use("lider_draft_app", GameApp.Project, Options.Entry);
        Ref = app;
        PassTexts(app, dt, docs);
        // The copy happens after the saved version has advanced this frame. The copied version is already at the same frame, so it does not advance this frame
        if (CopyPending && GameApp.Ref is { } saved && running)
        {
            CopyState(saved, app);
            return;
        }
        if (paused)
            return;
        var input = new StepInput { MouseAt = Map.At(), Keyboard = keyboard, Mouse = mouse, Events = sent };
        GameApp.ShowViewer(input, InSpace, target);
        _ = App.Step(app, target, dt, input);
        // Copies the saved version's state when it first runs and when it started over
        var status = App.Status(app);
        if ((status.Running && !running) || status.Restarts != seenRestarts)
            CopyPending = true;
        running = status.Running;
        seenRestarts = status.Restarts;
    }

    // Passes an event with the next Step (as GameApp.Send)
    public static void Send(InputEvent e)
    {
        if (shown)
            events.Add(Map.Event(e));
    }

    // Copies the saved version's current state into the edited version. If it cannot, puts the reason in Notice
    static void CopyState(AppRef from, AppRef to)
    {
        CopyPending = false;
        if ((App.Save(from, StateSlot) ?? App.Load(to, StateSlot)) is { } reason)
        {
            Notice = $"編集中の版に、保存した版の状態を写せません: {reason} (編集中の版は最初から動いています)";
            Console.WriteLine($"lider: draft state not copied: {reason}");
        }
        else
        {
            Notice = "";
            Copies++;
            Console.WriteLine("lider: draft state copied");
        }
        App.Drop(StateSlot);
    }

    // Gives the app the unsaved texts whose typing has paused for Settle seconds, and the files on the disk again once they are saved
    static void PassTexts(AppRef app, float dt, Dictionary<string, Document> docs)
    {
        foreach (var (path, doc) in docs.Pairs())
        {
            // A doc without a name is no source of the game
            if (doc.Path == "")
                continue;
            if (!doc.Dirty())
            {
                if (texts.GetOrNull(path) is { } last && last.Passed)
                    App.Edit(app, SourceOf(path), null);
                texts.Remove(path);
                continue;
            }
            var text = doc.Lines().Join("\n");
            if (texts.GetOrNull(path) is not { } typed)
            {
                texts[path] = new DraftText { Text = text };
                continue;
            }
            typed.Quiet = typed.Text == text ? typed.Quiet + dt : 0;
            if (typed.Text != text)
                typed.Pending = true;
            typed.Text = text;
            if (typed.Quiet < Settle || !typed.Pending)
                continue;
            App.Edit(app, SourceOf(path), text);
            typed.Pending = false;
            typed.Passed = true;
        }
    }

    // The path as the build of the game names it: from the directory of the project
    static string SourceOf(string path) => Paths.From(GameApp.Dir(), path);
}

// The unsaved text of a file
class DraftText
{
    public required string Text;
    // Seconds since it changed
    public float Quiet = 0;
    // Whether the app does not have it yet, and whether the app ever got a text of this file
    public bool Pending = true;
    public bool Passed = false;
}
