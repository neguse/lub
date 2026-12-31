// File paths. A path is one that lub's Io names from lider's project or a mount such as work/, never one of the machine.
// A doc is named by its full path. What is typed and shown is the path in the project dir, the directory of the code that lider shows.
using Lub;

namespace LiderEditor;

static class Paths
{
    public static bool Exists(string path) => path != "" && Io.Stat(path).Kind != IoKind.Missing;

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

    // The path that is shown for a full path: the one in the project dir if it is inside of it
    public static string ToProject(string projectDir, string path)
    {
        path = Normalize(path);
        return projectDir != "." && IsIn(projectDir, path) ? path.Slice(projectDir.ByteCount() + 1) : path;
    }

    // Whether a full path is that of something in dir
    public static bool IsIn(string dir, string path) => dir == "." ? !path.StartsWith("../") : path.StartsWith($"{dir}/");

    // The full path of a path in the project dir
    public static string Absolute(string projectDir, string path) => Normalize($"{projectDir}/{path}");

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

    // Files and dirs in the dir of text that start with text (paths in the project dir; dirs get "/")
    public static List<string> Suggest(string projectDir, string text)
    {
        List<string> found = [];
        var path = text.LastIndexOrNull("/") is { } slash ? text.Slice(0, slash + 1) : "";
        var lower = text.ToLowerAscii();
        foreach (var e in Io.ListDirectory(Absolute(projectDir, path)) ?? [])
        {
            var file = $"{path}{e.Name}{(e.Kind == IoKind.Directory ? "/" : "")}";
            if (file.ToLowerAscii().StartsWith(lower))
                found.Add(file);
        }
        return found;
    }

    const int MaxProjectFiles = 2000;

    // Files under the project dir (paths in it). null if there are too many
    public static List<string>? ProjectFiles(string projectDir)
    {
        List<string> files = [];
        return Walk(projectDir, "", files, 0) ? files : null;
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
