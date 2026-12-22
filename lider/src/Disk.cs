// File system operations in the form lider uses, on lub's Io (Stat, List, Remove).
using Lub;

/// <summary>Result of Disk.Stat.</summary>
class FileStat
{
    public bool IsDir = false;
    public int Size = 0;
    // Changes when the content may have changed (Io.Stat)
    public int Version = 0;
}

/// <summary>One entry of Disk.ListDir. Name is the name only (without the directory path).</summary>
class DirEntry
{
    public string Name = "";
    public bool IsDir = false;
}

static class Disk
{
    /// <summary>Returns null if it does not exist.</summary>
    public static FileStat? Stat(string path)
    {
        var stat = Io.Stat(path);
        if (stat.Kind == IoKind.Missing)
            return null;
        var st = new FileStat { };
        st.IsDir = stat.Kind == IoKind.Directory;
        st.Size = stat.Size;
        st.Version = stat.Version;
        return st;
    }

    /// <summary>In ascending order of name. Empty if not a directory.</summary>
    public static List<DirEntry> ListDir(string path)
    {
        List<DirEntry> entries = [];
        // TODO(tcs): List gives its results in another way now
        // TODO(tcs): Io.ListDirectory(path) gives a List<IoEntry>?, IoEntry(string Name, IoKind Kind)
        Io.List(path, out var namesOrNull);
        if (namesOrNull is not { } names || names == "")
            return entries;
        foreach (var line in names.SplitBy("\n"))
        {
            if (line == "")
                continue;
            var e = new DirEntry { };
            e.IsDir = line.EndsWith("/");
            var bytes = line;
            e.Name = e.IsDir ? bytes.Slice(0, bytes.ByteCount() - 1) : line;
            entries.Add(e);
        }
        return entries;
    }

    /// <summary>Returns true if deleted.</summary>
    public static bool Remove(string path)
    {
        return Io.Remove(path) == null;
    }
}
