// Writes unsaved text to the drafts dir and, on the next launch, puts it back into the windows still unsaved.
// Drafts are not the files themselves, so they do not enter the game. lider's --drafts is the dir (if missing, no drafts are made)
using Lub;
using LiderEditor;

namespace LiderCore;

class Drafts
{
    public const float WriteSeconds = 1;

    public required string Dir;
    // Why a draft could not be written ("" if all could). It is tried again every WriteSeconds
    public string Notice = "";
    // Path of the written draft file and the Document.Revision at the time of writing
    Dictionary<string, int> written = [];
    float since = 0;

    // The dir is flat, so each draft is named after its path from Root with '/' replaced by %2F
    public static string NameOf(string relative)
    {
        return relative.Replace("%", "%25").Replace("/", "%2F");
    }

    public static string PathOf(string name)
    {
        return name.Replace("%2F", "/").Replace("%25", "%");
    }

    public void Restore(Workspace w)
    {
        foreach (var e in Io.ListDirectory(Dir) ?? [])
        {
            var path = w.PathOf(PathOf(e.Name));
            var draft = $"{Dir}/{e.Name}";
            if (!w.Files.Contains(path))
            {
                _ = Io.Remove(draft);
                continue;
            }
            if (Io.LoadText(draft).Text is not { } text)
                continue;
            w.FocusOn(path);
            var doc = w.Open(path);
            if (doc.View.Doc.Restore(text))
            {
                _ = doc.Sync();
                written[path] = doc.Revision;
            }
            else
                _ = Io.Remove(draft);
        }
    }

    public void Tick(Workspace w, float dt)
    {
        since += dt;
        if (since < WriteSeconds)
            return;
        since = 0;
        Notice = "";
        foreach (var doc in w.Docs)
        {
            var path = doc.Path();
            if (doc.Dirty())
            {
                if (w.Files.Contains(path) && (written.GetOrNull(path) is not { } revision || revision != doc.Revision))
                {
                    var draft = DraftOf(w, path);
                    if (Io.SaveText(draft, doc.Lines().Join("\n")) is { } error)
                        Notice = $"{draft} に書けません: {error}";
                    else
                        written[path] = doc.Revision;
                }
            }
            else if (written.ContainsKey(path))
                Forget(w, path);
        }
    }

    // Deletes the draft for path
    public void Forget(Workspace w, string path)
    {
        written.Remove(path);
        _ = Io.Remove(DraftOf(w, path));
    }

    string DraftOf(Workspace w, string path)
    {
        return $"{Dir}/{NameOf(w.Relative(path))}";
    }
}
