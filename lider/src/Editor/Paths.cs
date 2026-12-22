// File paths and the file system (a reduced version of Lite XL core's project dir and common path functions).
// A path is one lider names through lub's Io (its project, or a mount such as work/), never one of the machine.
// The project dir is the directory of the code lider shows (Lider sets it to its workspace), or else lider's own project (".").
// A doc is named by its full path (the project dir and the path in it); what is typed and shown is the path in the project dir.
using Lub;

namespace LiderEditor;

static class Paths
{
    public static string ProjectDir = ".";
    static bool projectDirSet = false;

    public static void Init()
    {
        if (!projectDirSet)
            SetProjectDir(".");
    }

    public static void SetProjectDir(string dir)
    {
        ProjectDir = Normalize(dir);
        projectDirSet = true;
    }

    public static bool Exists(string path)
    {
        return path != "" && Io.Stat(path).Kind != IoKind.Missing;
    }

    public static bool IsDir(string path)
    {
        return path != "" && Io.Stat(path).Kind == IoKind.Directory;
    }

    // Removes "." and cancels ".." against the preceding part
    public static string Normalize(string path)
    {
        List<string> accu = [];
        foreach (var part in path.SplitBy("/"))
        {
            if (part == "" || part == ".")
                continue;
            if (part == ".." && accu.Count > 0 && accu[accu.Count - 1] != "..")
                accu.RemoveAt(accu.Count - 1);
            else
                accu.Add(part);
        }
        var npath = accu.Join("/");
        return npath == "" ? "." : npath;
    }

    // A full path: if inside the project dir, the path from there
    public static string ToProject(string filename)
    {
        filename = Normalize(filename);
        if (ProjectDir != "." && filename.StartsWith($"{ProjectDir}/"))
            filename = filename.Slice(ProjectDir.ByteCount() + 1);
        return filename;
    }

    // The full path of a path in the project dir
    public static string Absolute(string filename)
    {
        return Normalize($"{ProjectDir}/{filename}");
    }

    // The dir part of path (null if none)
    public static string? Dirname(string path)
    {
        return path.LastIndexOrNull("/") is { } slash && slash > 0 && slash + 1 < path.ByteCount() ? path.Slice(0, slash) : null;
    }

    // The path that leads from dir to path, both full ("../x" for one outside dir)
    public static string From(string dir, string path)
    {
        List<string> from = dir == "." ? [] : dir.SplitBy("/");
        var to = path.SplitBy("/");
        var same = 0;
        while (same < from.Count && same + 1 < to.Count && from[same] == to[same])
            same++;
        var up = Lists.Repeat("../", from.Count - same).Join("");
        return $"{up}{to.Skip(same).Join("/")}";
    }

    // Deletes the file (false if it cannot)
    public static bool Remove(string path)
    {
        return Io.Remove(path) == null;
    }

    // Files and dirs in text's dir that start with text (paths in the project dir; dirs get "/")
    public static List<string> Suggest(string text)
    {
        List<string> res = [];
        var path = text.LastIndexOrNull("/") is { } slash ? text.Slice(0, slash + 1) : "";
        var dir = Absolute(path);
        if (!IsDir(dir))
            return res;
        var lower = text.ToLowerAscii();
        foreach (var e in Io.ListDirectory(dir) ?? [])
        {
            var file = $"{path}{e.Name}{(e.Kind == IoKind.Directory ? "/" : "")}";
            if (file.ToLowerAscii().StartsWith(lower))
                res.Add(file);
        }
        return res;
    }

    public const int MaxProjectFiles = 2000;

    // Files under the project dir (paths from the project). null if there are too many
    public static List<string>? ProjectFiles()
    {
        List<string> files = [];
        if (!Walk(ProjectDir, "", files, 0))
            return null;
        return files;
    }

    static bool Walk(string dir, string prefix, List<string> files, int depth)
    {
        if (depth > 16)
            return true;
        List<string> dirs = [];
        foreach (var e in Io.ListDirectory(dir) ?? [])
        {
            if (Ignored(e.Name, e.Kind == IoKind.Directory))
                continue;
            if (e.Kind == IoKind.Directory)
                dirs.Add(e.Name);
            else
            {
                files.Add($"{prefix}{e.Name}");
                if (files.Count > MaxProjectFiles)
                    return false;
            }
        }
        foreach (var name in dirs)
            if (!Walk($"{dir}/{name}", $"{prefix}{name}/", files, depth + 1))
                return false;
        return true;
    }

    // Lite XL's config.ignore_files (also excludes dirs starting with '.')
    static bool Ignored(string name, bool dir)
    {
        if (dir)
            return name.StartsWith(".") || name == "node_modules" || name == "__pycache__" || name == "CVS";
        if (name == "desktop.ini" || name == ".DS_Store" || name == ".directory")
            return true;
        foreach (var ext in ".pyc .pyo .exe .dll .obj .o .a .lib .so .dylib .ncb .sdf .suo .pdb .idb .class .psd .db".SplitBy(" "))
            if (name.EndsWith(ext))
                return true;
        return false;
    }
}
