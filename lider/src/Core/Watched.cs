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
    // Returns false if it cannot write; the value stays unchanged and the reason goes into error
    public static string? Set(string path, string text)
    {
        string? error = "ゲームを止めている間だけ書けます";
        if (Ref() is not { } app || GameApp.Position() < 0)
            return error;
        if (Version == GameVersion.Draft)
            return Sys.InspectSet(app, path, text);
        string? reason = null;
        // TODO(tcs): reason gets its value from what this gives now
        var ok = GameApp.Edit(() => Sys.InspectSet(path, text, out reason, app));
        error = ok ? null : reason ?? "止めた frame の状態を読み書きできません";
        return ok ? null : error;
    }

    // Writes the state of the watched version to save slot number slot (App.Save). Returns false if it cannot write, with the reason in error
    public static string? Save(int slot)
    {
        string? error = "ゲームがまだ動いていない";
        // TODO(tcs): error gets its value from what this gives now
        return Ref() is { } ref1 && App.Save(ref1, slot, out error) ? null : error;
    }

    // Loads save slot number slot into the watched version (App.Load). Returns false if it cannot load; the state stays unchanged and the reason goes into error.
    // If loaded while paused, discards the recorded frames and continues from the loaded state
    public static string? Load(int slot)
    {
        string? error = "ゲームがまだ動いていない";
        // TODO(tcs): error gets its value from what this gives now
        if (Ref() is not { } ref1 || !App.Load(ref1, slot, out error))
            return error;
        if (Version == GameVersion.Saved && GameApp.Position() >= 0)
            GameApp.Forget();
        return null;
    }

    // Finds what is drawn at position uv in the picture (top-left is 0,0, bottom-right is 1,1) (the result is PickResult)
    public static void Pick(Vec2 uv)
    {
        if (Ref() != null)
            Gfx.Pick(Ref(), Gfx.MainTex, (int)(uv.X * Map().W), (int)(uv.Y * Map().H));
    }

    public static PickHit? PickResult()
    {
        return Ref() != null ? Gfx.PickResult(Ref()) : null;
    }

    public static List<InspectNode> Inspect(string path, int offset, int count)
    {
        return Ref() != null ? Sys.Inspect(Ref(), path, offset, count) : [];
    }

    public static List<InspectInstance> InspectInstances(int maxDepth, int maxChildren)
    {
        return Ref() != null ? Sys.InspectInstances(Ref(), maxDepth, maxChildren) : [];
    }

    public static void InspectPin(string key, string path)
    {
        if (Ref() != null)
            Sys.InspectPin(Ref(), key, path);
    }

    public static bool InspectPinned(string key, string id)
    {
        return Ref() != null && Sys.InspectPinned(Ref(), key, id);
    }

    public static List<string> TakeTraceFor(string key)
    {
        return Ref() != null ? Sys.TakeTraceFor(Ref(), key) : [];
    }

    public static List<TraceValue> TakeValues()
    {
        return Ref() != null ? Sys.TakeValues(Ref()) : [];
    }

    public static void ProfileLines(bool on)
    {
        if (Ref() != null)
            Sys.ProfileLines(Ref(), on);
    }

    public static List<ProfileLine> TakeProfile()
    {
        return Ref() != null ? Sys.TakeProfile(Ref()) : [];
    }

    public static List<GcPause> TakeGcPauses()
    {
        return Ref() != null ? Sys.TakeGcPauses(Ref()) : [];
    }

    public static List<KeptObject> TakeKept()
    {
        return Ref() != null ? Sys.TakeKept(Ref()) : [];
    }

    public static List<GpuPass> TakeGpuPasses()
    {
        return Ref() != null ? Sys.TakeGpuPasses(Ref()) : [];
    }
}
