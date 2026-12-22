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
        return path != "" && Disk.Stat(path) != null;
    }

    public static bool IsDir(string path)
    {
        var stOrNull = path != "" ? Disk.Stat(path) : null;
        return stOrNull is { } st && st.IsDir;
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
            filename = Str.From(filename, Str.Len(ProjectDir) + 1);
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
        var u = path;
        for (var i = u.ByteCount() - 1; i > 0; i--)
            if (u.ByteAt(i) == '/')
                return i + 1 < u.ByteCount() ? Str.Slice(path, 0, i) : null;
        return null;
    }

    // Deletes the file (false if it cannot)
    public static bool Remove(string path)
    {
        return Disk.Remove(path);
    }

    // Files and dirs in text's dir that start with text (paths in the project dir; dirs get "/")
    public static List<string> Suggest(string text)
    {
        List<string> res = [];
        var slash = -1;
        var u = text;
        for (var i = 0; i < u.ByteCount(); i++)
            if (u.ByteAt(i) == '/')
                slash = i;
        var path = Str.Slice(text, 0, slash + 1);
        var dir = Absolute(path);
        if (!IsDir(dir))
            return res;
        var lower = Str.Lower(text);
        foreach (var e in Disk.ListDir(dir))
        {
            var file = $"{path}{e.Name}";
            if (e.IsDir)
                file = $"{file}/";
            if (Str.Lower(file).StartsWith(lower))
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
        List<DirEntry> dirs = [];
        foreach (var e in Disk.ListDir(dir))
        {
            if (Ignored(e.Name, e.IsDir))
                continue;
            if (e.IsDir)
                dirs.Add(e);
            else
            {
                files.Add($"{prefix}{e.Name}");
                if (files.Count > MaxProjectFiles)
                    return false;
            }
        }
        foreach (var e in dirs)
            if (!Walk($"{dir}/{e.Name}", $"{prefix}{e.Name}/", files, depth + 1))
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
