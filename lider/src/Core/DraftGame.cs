// The version of the game with the unsaved texts of the open files (App.Edit), next to the saved version.
// A text is passed on after typing has paused for Settle seconds.
// When it first runs and when it started over, it takes the state of the saved version (App.Save and App.Load).
using Lub;
using LiderEditor;

namespace LiderCore;

class DraftGame
{
    // Seconds after typing stops before the text is passed on
    public const float Settle = 0.3f;
    // Slot number used to copy the state (in a range that does not overlap the numbers AppTimeline uses)
    const int StateSlot = 1000000;

    public GameVersion Version = new GameVersion { Name = "draft" };
    // Why the state could not be copied (empty if it was copied)
    public string Notice = "";
    // Whether it takes the state of the saved version with the next frame
    public bool CopyPending = false;
    // Number of times the state was copied
    public int Copies = 0;
    // Per unsaved file: the text it had last, the seconds since it changed, and whether the app has it
    Dictionary<string, DraftText> texts = [];

    // Label of its window (also says so if the build failed)
    public string Label()
    {
        var status = Version.Ref is { } app ? App.Status(app) : new AppStatus(false, 0, 0, [], []);
        if (status.BuildErrors.Count == 0)
            return "編集中";
        return status.Running ? "編集中 (変換エラー: 最後に通った版)" : "編集中 (変換エラー)";
    }

    // Takes the state of the saved version if it is to (see CopyPending) and both run. true if it tried. If it cannot, Notice says why
    public bool CopyFrom(GameVersion saved)
    {
        if (!CopyPending || !Version.Running || saved.Ref is not { } from || Version.Ref is not { } to)
            return false;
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
        return true;
    }

    // Gives the app the unsaved texts whose typing has paused for Settle seconds, and the files on the disk again once they are saved.
    // dir is the directory of the game
    public void PassTexts(string dir, float dt, Dictionary<string, Document> docs)
    {
        if (Version.Ref is not { } app)
            return;
        foreach (var (path, doc) in docs.Pairs())
        {
            // A doc without a name is no source of the game
            if (doc.Path == "")
                continue;
            // The path as the build of the game names it
            var source = Paths.From(dir, path);
            if (!doc.Dirty())
            {
                if (texts.GetOrNull(path) is { } last && last.Passed)
                    App.Edit(app, source, null);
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
            App.Edit(app, source, text);
            typed.Pending = false;
            typed.Passed = true;
        }
    }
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
