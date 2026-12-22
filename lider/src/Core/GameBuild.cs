// Compiles one version of the game with the tcs inside lub (TcsSession).
// The saved version (named saved) uses the files on disk, and the edited version (named draft) uses the unsaved text (Unsaved) in place of the files on disk.
// If the game is a .csproj, inputs are collected with the same rules lub uses to open a .csproj (App.Inputs); if it is a directory (web), the inputs are the .cs files under it and cs-lib (cs-lib/..., which lub serves).
// The module goes to <game-dir>/.lub/<Entry>.tcsb (<Entry>.<name>.tcsb for versions other than saved), and diffs go to the .batch next to it. The game app opens and reads them.
// Every frame, checks the versions of the input files (the Io.LoadText version; reloaded when the modification time changes) and the unsaved texts, and recompiles everything that changed in one batch.
// If the game has not read the previous diff yet, waits until it does.
// When tcs faults in the session, the next change opens the session again with every file.
using Lub;
using LiderEditor;

namespace LiderCore;

class GameBuild
{
    // Interval for searching for inputs again (seconds)
    public const float ScanSeconds = 2;

    // The game (.csproj or directory)
    public required string Project;
    // Version name (saved or draft)
    public required string Name;
    // Texts used in place of files on disk (full path, as App.Inputs names it → text)
    public Dictionary<string, string> Unsaved = [];
    public string Entry = "";
    // Path of the compiled module (opened by GameApp). "" until the inputs are collected
    public string ModulePath = "";
    string batchPath = "";
    public required TcsSession Session;
    bool opened = false;
    // tcs faulted in the session: the next change opens it again
    bool faulted = false;
    // Versions of the files passed to the compile ("d" plus the version for disk, "u" plus the text for unsaved text)
    Dictionary<string, string> sent = [];
    List<string> sources = [];
    List<string> refs = [];
    List<string> traces = [];
    float sinceScan = ScanSeconds;
    // The last build diagnostic and the applied-diff notice not handed over yet
    public string PendingErrors = "";
    public string PendingNotes = "";
    // Number of successful compiles
    public int Revision = 0;
    // Number of results received, and the kind of the last result
    public int Results = 0;
    public string LastKind = "";

    public static GameBuild Make(string project, string name = "saved") =>
        new GameBuild { Project = project, Name = name, Session = new TcsSession { Name = name } };

    // If the game is a .tcsb (already compiled), does not compile
    public bool Needed() => Project != "" && !Project.EndsWith(".tcsb");

    // Called every frame
    public void Tick(float dt)
    {
        if (!Needed())
            return;
        sinceScan += dt;
        if (sinceScan >= ScanSeconds)
        {
            sinceScan = 0;
            if (!Gather())
                return;
        }
        if (Entry == "")
            return;
        if (!opened)
        {
            Open();
            return;
        }
        // The game has not read the previous diff yet
        if (Disk.Stat(batchPath) != null)
            return;
        List<string> paths = [];
        List<string> texts = [];
        foreach (var path in sources)
        {
            var (text, key) = Version(path);
            if (text == null || (sent.GetOrNull(path) is { } seen && seen == key))
                continue;
            sent[path] = key;
            paths.Add(path);
            texts.Add(text);
        }
        List<string> removed = [];
        foreach (var path in sent.Pairs().Select(pair => pair.Key))
            if (!sources.Contains(path))
                removed.Add(path);
        foreach (var path in removed)
            sent.Remove(path);
        if (paths.Count + removed.Count == 0)
            return;
        if (faulted)
        {
            Open();
            return;
        }
        Session.Update(removed, paths, texts);
        Take();
    }

    void Open()
    {
        List<string> paths = [];
        List<string> texts = [];
        foreach (var path in sources)
        {
            var (text, key) = Version(path);
            if (text == null)
                continue;
            paths.Add(path);
            texts.Add(text);
            sent[path] = key;
        }
        List<string> refTexts = [];
        foreach (var path in refs)
        {
            if (Read(path) is { } text)
                refTexts.Add(text);
        }
        Session.Open(Entry, ModulePath, batchPath, [], traces, refTexts, paths, texts);
        opened = true;
        faulted = false;
        Take();
    }

    void Take()
    {
        foreach (var r in Session.Take())
        {
            Console.WriteLine($"lider: build {Name} {r.Kind} (revision {r.Revision})");
            Results++;
            LastKind = r.Kind;
            faulted = r.Kind == "faulted";
            if (r.Kind == "error" || faulted)
            {
                PendingErrors = r.Errors.Join("\n");
                Console.WriteLine(PendingErrors);
                continue;
            }
            Revision = r.Revision;
            if (r.Notes.Count > 0)
                PendingNotes = r.Notes.Join("\n");
        }
    }

    // Collects the inputs. false if they cannot be collected
    bool Gather()
    {
        if (Project.EndsWith(".csproj"))
        {
            if (App.Inputs(Project) is not { } inputs)
                return false;
            Set(inputs.Entry, Lines(inputs.Sources), Lines(inputs.Refs), Lines(inputs.Dirs), DirOf(Project));
            return true;
        }
        // Directory (web): the .cs files under it and cs-lib
        List<string> found = [];
        List<string> refFiles = [];
        Walk(Project, found, refFiles, 0);
        List<string> libFound = [];
        Walk("cs-lib", libFound, refFiles, 0);
        foreach (var path in libFound)
            if (path.EndsWith("/lub_stub.cs"))
                refFiles.Add(path);
            else
                found.Add(path);
        var entry = Options.Entry != "" ? Options.Entry : EntryIn(found);
        if (entry == "")
            return false;
        Set(entry, found, refFiles, [Project], Project);
        return true;
    }

    void Set(string entry, List<string> found, List<string> refFiles, List<string> dirs, string dir)
    {
        // If the entry changes, reopens (a changed entry cannot be applied to the running version)
        if (opened && entry != Entry)
        {
            opened = false;
            sent.Clear();
        }
        Entry = entry;
        sources = found;
        refs = refFiles;
        traces = dirs;
        var stem = $"{dir}/.lub/{entry}{(Name == "saved" ? "" : $".{Name}")}";
        ModulePath = $"{stem}.tcsb";
        batchPath = $"{stem}.batch";
    }

    // Name of the static class with OnFrame (the first in path order; "" if none)
    static string EntryIn(List<string> paths)
    {
        foreach (var path in paths)
        {
            if (Read(path) is not { } text)
                continue;
            var at = Utf8.IndexOf(text, "static void OnFrame(");
            if (at < 0)
                continue;
            var cls = Utf8.LastIndexOf(Utf8.Sub(text, 0, at), "static class ");
            if (cls < 0)
                continue;
            var name = "";
            var rest = Utf8.From(text, cls + Utf8.Bytes("static class "));
            for (var i = 0; i < Utf8.Bytes(rest); i++)
            {
                var c = Utf8.At(rest, i);
                if (!(c == '_' || (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')))
                    break;
                name = $"{name}{Utf8.Encode(c)}";
            }
            if (name != "")
                return name;
        }
        return "";
    }

    // Like the dotnet default, does not descend into bin / obj or directories starting with '.'
    static void Walk(string dir, List<string> found, List<string> refFiles, int depth)
    {
        if (depth > 8)
            return;
        foreach (var e in Disk.ListDir(dir))
        {
            if (e.Name.StartsWith("."))
                continue;
            var path = $"{dir}/{e.Name}";
            if (e.IsDir)
            {
                if (e.Name != "bin" && e.Name != "obj")
                    Walk(path, found, refFiles, depth + 1);
            }
            else if (e.Name.EndsWith(".ref.cs"))
                refFiles.Add(path);
            else if (e.Name.EndsWith(".cs"))
                found.Add(path);
        }
    }

    static List<string> Lines(string text)
    {
        List<string> lines = [];
        foreach (var line in text.SplitBy("\n"))
            if (line != "")
                lines.Add(line);
        return lines;
    }

    static string DirOf(string path)
    {
        var slash = Utf8.LastIndexOf(path, "/");
        return slash > 0 ? Utf8.Sub(path, 0, slash) : ".";
    }

    // The text of path and a stamp for checking whether it changed. null if unreadable
    (string? Version, string Key) Version(string path)
    {
        if (Unsaved.GetOrNull(path) is { } text)
        {
            return (text, $"u{text}");
        }
        var diskFile = Io.LoadText(path);
        var disk = diskFile.Text;
        return (diskFile.Status == IoStatus.Ready ? disk : null, $"d{diskFile.Version}");
    }

    static string? Read(string path)
    {
        var file = Io.LoadText(path);
        var text = file.Text;
        return file.Status == IoStatus.Ready ? text : null;
    }
}
