// File system operations in the form lider uses, on lub's Io (Stat, List, Remove, RealPath).
using System.Collections.Generic;
using Lub;

/// <summary>Result of Disk.Stat.</summary>
public class FileStat
{
    public bool IsDir;
    public int Size;
    // Changes when the content may have changed (Io.Stat)
    public int Version;
}

/// <summary>One entry of Disk.ListDir. Name is the name only (without the directory path).</summary>
public class DirEntry
{
    public string Name = "";
    public bool IsDir;
}

public static class Disk
{
    /// <summary>Returns null if it does not exist.</summary>
    public static FileStat? Stat(string path)
    {
        Io.Stat(path, out var kind, out var size, out var version);
        if (kind == Io.Kind.Missing)
            return null;
        var st = new FileStat();
        st.IsDir = kind == Io.Kind.Directory;
        st.Size = size;
        st.Version = version;
        return st;
    }

    /// <summary>In ascending order of name. Empty if not a directory.</summary>
    public static List<DirEntry> ListDir(string path)
    {
        var entries = new List<DirEntry>();
        Io.List(path, out var names);
        if (names == null || names == "")
            return entries;
        foreach (var line in names.Split('\n'))
        {
            if (line == "")
                continue;
            var e = new DirEntry();
            e.IsDir = line.EndsWith("/");
            var bytes = new TinySystem.Text.Utf8Bytes(line);
            e.Name = e.IsDir ? bytes.Slice(0, bytes.Length - 1).ToString() : line;
            entries.Add(e);
        }
        return entries;
    }

    /// <summary>Where path is on this machine, as an absolute path (Io.RealPath). false for a path that is not on it.</summary>
    public static bool AbsolutePath(string path, out string? absolute)
    {
        Io.RealPath(path, out absolute);
        return absolute != null;
    }

    /// <summary>Returns true if deleted.</summary>
    public static bool Remove(string path)
    {
        return Io.Remove(path, out _);
    }
}
