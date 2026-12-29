// The game that lider opens and runs: its saved version, and beside it, while the two are compared, the version with the unsaved texts.
// Time is one for both: pausing, going back and going forward follow the recorded frames of the saved version, and the draft stands still meanwhile.
using Lub;
using Lubx;
using LiderEditor;

namespace LiderCore;

class OpenGame
{
    // The game (its .csproj, or a .tcsb). If empty, nothing is opened
    public string Project = "";
    public GameVersion Saved = new GameVersion { Name = "saved" };
    // null while the versions are not compared
    public DraftGame? Draft = null;
    // The version whose values, execution record, load and picture lider looks into (null for the saved one)
    GameVersion? watched = null;
    // The text that is pulled at a handle, which the draft runs before it is saved
    Dictionary<string, string> pulled = [];
    // Number of frames the game advanced (not those spent paused)
    public int Frames = 0;

    // Directory of the game (work if there is no game)
    public string Dir() => Project == "" ? "work" : Paths.Dirname(Project) ?? ".";

    // The versions there are, the one shown in front first
    public List<GameVersion> Versions() => Draft is { } draft ? [draft.Version, Saved] : [Saved];

    // What a version is called while there are two
    public string NameOf(GameVersion version) => Draft is not { } draft ? "Game" : version == draft.Version ? draft.Label() : "保存済み";

    public GameVersion Watched() => watched ?? Saved;

    public void Watch(GameVersion version)
    {
        watched = version;
    }

    // Runs these texts in the place of their files with the next Step, with these values in the running objects, for a pull at a handle (none: the files run again).
    // While the versions are compared only the draft does so, until the pull is saved
    public void Pull(Dictionary<string, string> texts, List<PutValue> values, bool isSaved)
    {
        pulled = Draft != null ? texts : [];
        Saved.RunWith(Dir(), Draft != null ? [] : texts);
        if (Draft == null || isSaved)
            Saved.Put(values);
        if (Draft is { } draft)
            draft.Version.Put(values);
    }

    // Shows the version with the unsaved texts beside the saved one
    public GameVersion Compare()
    {
        var draft = new DraftGame { };
        Draft = draft;
        return draft.Version;
    }

    public void StopComparing()
    {
        if (Draft is { } draft)
            draft.Version.Close();
        Draft = null;
        watched = null;
    }

    // Input goes to both versions, at the same position within their pictures: uv, in a picture that is screenW wide on the display
    public void Point(Vec2 uv, float screenW)
    {
        Saved.Map.Point(uv, screenW);
        if (Draft is { } draft)
            draft.Version.Map.Point(uv, screenW);
    }

    public void Send(InputEvent e)
    {
        Saved.Send(e);
        if (Draft is { } draft)
            draft.Version.Send(e);
    }

    // Advances the saved version by one frame, with a picture of w x h pixels
    public void Step(float dt, int w, int h, GameInput seen)
    {
        Saved.Declare(Project, w, h);
        var paused = Position() >= 0;
        if (Saved.Step(dt, seen) && !paused)
            Frames++;
    }

    // Advances the draft by one frame, after the saved version. docs are the open files, whose unsaved texts it runs
    public void StepDraft(float dt, int w, int h, GameInput seen, List<Document> docs)
    {
        if (Draft is not { } draft)
            return;
        if (Project == "")
        {
            draft.Version.Skip();
            return;
        }
        // While time stands still it does not draw, so its picture stays as it is, in its size
        var still = Position() >= 0 && draft.Version.Picture != null;
        draft.Version.Declare(Project, still ? draft.Version.Map.W : w, still ? draft.Version.Map.H : h);
        var texts = draft.Settled(dt, docs);
        foreach (var (path, text) in pulled.Pairs())
            texts[path] = text;
        draft.Version.RunWith(Dir(), texts);
        // A draft that took the state of the saved version is at its frame already
        if (draft.CopyFrom(Saved) || Position() >= 0)
        {
            draft.Version.Skip();
            return;
        }
        _ = draft.Version.Step(dt, seen);
        var change = draft.Version.Changed();
        if (change.Started || change.Restarted)
            draft.CopyPending = true;
    }

    // Records the frames of the saved version from now on, as many as go into this many MB with all other states that lider keeps (0 disables recording)
    public void Keep(int megabytes)
    {
        if (Saved.Timeline is { } t)
            t.Clear();
        Saved.Timeline = megabytes > 0 ? new AppTimeline { MaxBytes = megabytes * 1024 * 1024 } : null;
    }

    // Number of recorded frames
    public int Kept() => Saved.Timeline is { } t ? t.Count : 0;
    // Paused position (how many frames back; -1 if not paused)
    public int Position() => Saved.Timeline is { } t ? t.Position : -1;

    // Pauses at the frame back frames ago (does nothing if there is no record)
    public void Pause(int back)
    {
        if (Saved.Timeline is { } t)
            t.Pause(back);
    }

    // Resumes from the paused frame
    public void Resume()
    {
        if (Saved.Timeline is { } t)
            t.Resume();
    }

    // Frames left to run until the game pauses again, while it is let run for one frame from the newest one
    int stepping = 0;

    // Whether the game is paused for the user. While it is let run for one frame it still is
    public bool Paused() => Position() >= 0 || stepping > 0;

    // Pauses, or resumes from the paused frame
    public void TogglePause()
    {
        if (Position() < 0)
            Pause(0);
        else
            Resume();
        stepping = 0;
    }

    // While paused, 1 frame back
    public void StepBack()
    {
        var at = Position();
        if (at >= 0 && at + 1 < Kept())
            Pause(at + 1);
    }

    // While paused, 1 frame forward.
    // At the newest frame, runs the game 1 frame, adds it to the record, and pauses there.
    // Resuming recreates the paused frame with the current input, so it runs 2 frames and pauses again on the next frame (another step meanwhile adds 1 frame)
    public void StepForward()
    {
        var at = Position();
        if (stepping > 0)
            stepping++;
        else if (at > 0)
            Pause(at - 1);
        else if (at == 0)
        {
            Resume();
            stepping = 2;
        }
    }

    // Called after each frame: pauses again when the frames of a step have run
    public void EndStep()
    {
        if (stepping == 0)
            return;
        stepping--;
        if (stepping == 0)
            Pause(0);
    }

    // Writes text to the value at path of the watched version, which works while the game is paused. null if done, else why not
    public string? Set(string path, string text) => Position() < 0 ? "ゲームを止めている間だけ書けます" : Watched().Set(path, text);
}
