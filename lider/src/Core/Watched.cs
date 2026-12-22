// The game lider is watching: the saved version (GameApp) or the version being edited (DraftGame).
// Game values, execution records, load, and objects drawn in the picture are read through here (returns empty before opening).
using Lub;

namespace LiderCore;

static class Watched
{
    // The version being watched
    public static GameVersion Version = GameVersion.Saved;
    // Number of times the watched version was switched (used to recreate per-version state when it switches)
    public static int Switches = 0;

    static AppRef? Ref() => Version == GameVersion.Draft ? DraftGame.Ref : GameApp.Ref;
    static InputMap Map() => Version == GameVersion.Draft ? DraftGame.Map : GameApp.Map;

    // Switches the watched version. Makes the previous version stop counting per-line load
    public static void Watch(GameVersion version)
    {
        if (version == Version)
            return;
        ProfileLines(false);
        Version = version;
        Switches++;
    }

    // While paused, updates the value at path (Inspect's Path) to the value in text (Sys.InspectSet).
    // For the saved version, writes to the state before the paused frame is advanced and recreates that frame (discarding the recorded frames after it).
    // The version being edited does not advance while paused, so it writes to the current state.
    // null if written; otherwise the reason, and the value stays unchanged
    public static string? Set(string path, string text)
    {
        if (Ref() is not { } app || GameApp.Position() < 0)
            return "ゲームを止めている間だけ書けます";
        return Version == GameVersion.Draft ? Sys.InspectSet(app, path, text) : GameApp.Edit(() => Sys.InspectSet(app, path, text));
    }

    // Writes the state of the watched version to save slot number slot (App.Save). null if written, otherwise the reason
    public static string? Save(int slot) => Ref() is { } app ? App.Save(app, slot) : "ゲームがまだ動いていない";

    // Loads save slot number slot into the watched version (App.Load). null if loaded; otherwise the reason, and the state stays unchanged.
    // If loaded while paused, discards the recorded frames and continues from the loaded state
    public static string? Load(int slot)
    {
        if (Ref() is not { } app)
            return "ゲームがまだ動いていない";
        if (App.Load(app, slot) is { } reason)
            return reason;
        if (Version == GameVersion.Saved && GameApp.Position() >= 0)
            GameApp.Forget();
        return null;
    }

    // Finds what is drawn at position uv in the picture (top-left is 0,0, bottom-right is 1,1) (the result is PickResult)
    public static void Pick(Vec2 uv)
    {
        if (Ref() is { } app)
            Gfx.Pick(app, Gfx.MainTex, (int)(uv.X * Map().W), (int)(uv.Y * Map().H));
    }

    public static PickHit? PickResult() => Ref() is { } app ? Gfx.PickResult(app) : null;

    public static List<InspectNode> Inspect(string path, int offset, int count) => Ref() is { } app ? Sys.Inspect(app, path, offset, count) : [];

    public static List<InspectInstance> InspectInstances(int maxDepth, int maxChildren) =>
        Ref() is { } app ? Sys.InspectInstances(app, maxDepth, maxChildren) : [];

    public static void InspectPin(string key, string path)
    {
        if (Ref() is { } app)
            Sys.InspectPin(app, key, path);
    }

    public static bool InspectPinned(string key, string id) => Ref() is { } app && Sys.InspectPinned(app, key, id);

    public static List<string> TakeTraceFor(string key) => Ref() is { } app ? Sys.TakeTraceFor(app, key) : [];

    public static List<TraceValue> TakeValues() => Ref() is { } app ? Sys.TakeValues(app) : [];

    public static void ProfileLines(bool on)
    {
        if (Ref() is { } app)
            Sys.ProfileLines(app, on);
    }

    public static List<ProfileLine> TakeProfile() => Ref() is { } app ? Sys.TakeProfile(app) : [];

    public static List<GcPause> TakeGcPauses() => Ref() is { } app ? Sys.TakeGcPauses(app) : [];

    public static List<KeptObject> TakeKept() => Ref() is { } app ? Sys.TakeKept(app) : [];

    public static List<GpuPass> TakeGpuPasses() => Ref() is { } app ? Sys.TakeGpuPasses(app) : [];
}
