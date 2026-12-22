// Writes unsaved text to the drafts dir and, on the next launch, puts it back into the windows still unsaved.
// Drafts are not the files themselves, so they do not enter the game. lider's --drafts is the dir (if missing, no drafts are made)
using Lub;
using LiderEditor;

namespace LiderCore;

class Drafts
{
    public const float WriteSeconds = 1;

    public required string Dir;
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
        if (!Document.Booted)
            Document.Boot(8, 16);
        foreach (var e in Disk.ListDir(Dir))
        {
            var path = w.PathOf(PathOf(e.Name));
            var draft = $"{Dir}/{e.Name}";
            if (!w.Files.Contains(path))
            {
                EditorHost.RemoveFile(draft);
                continue;
            }
            w.FocusOn(path);
            var doc = w.Docs[path];
            if (EditorHost.Restore(doc.Id, draft))
            {
                doc.Sync();
                written[path] = doc.Revision;
            }
            else
                EditorHost.RemoveFile(draft);
        }
    }

    public void Tick(Workspace w, float dt)
    {
        since += dt;
        if (since < WriteSeconds)
            return;
        since = 0;
        foreach (var (key, value) in w.Docs.Pairs())
        {
            var path = key;
            var doc = value;
            if (doc.Dirty())
            {
                if (w.Files.Contains(path) && (written.GetOrNull(path) is not { } revision || revision != doc.Revision))
                {
                    _ = Io.SaveText(DraftOf(w, path), doc.Lines().Join("\n"));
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
        EditorHost.RemoveFile(DraftOf(w, path));
    }

    string DraftOf(Workspace w, string path)
    {
        return $"{Dir}/{NameOf(w.Relative(path))}";
    }
}
