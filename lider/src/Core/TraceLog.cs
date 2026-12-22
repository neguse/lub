// Record of executed lines and assigned values.
// Receives the "file:line" keys returned by lub's Sys.TakeTraceFor and the values returned by Sys.TakeValues every frame, and remembers the last frame each line was passed and the last value of each assignment target.
// Looked up by Age (how many frames ago) so that older entries can be shown fainter.
using Lub;

namespace LiderCore;

// Record of one file in the trace keys
class TracedFile
{
    // Line → last frame it was passed
    public Dictionary<int, int> Lines = [];
    // Last frame any line was passed
    public int Last = 0;
    // Line → values of the assignment targets on that line
    public Dictionary<int, List<TracedValue>> Values = [];
}

// Value of one assignment target (one Sys.TakeValues site)
class TracedValue
{
    public int Line = 0;
    public int Col = 0;
    public string Label = "";
    public string Text = "";
    // Last frame it was assigned, and the frame Text changed (-1 if it has not changed)
    public int At = 0;
    public int ChangedAt = -1;
    // Number of frames the Text before the last change lasted (1 for a value that changes every frame)
    public int Steady = 0;
    // Frame the current Text started
    public int Since = 0;
    // For numbers, keeps the assigned values and their frames in a ring of up to Fade entries (Next is written next, Count is the number held)
    public List<float> Samples = Lists.Repeat(0.0f, TraceLog.Fade);
    public List<int> SampleAt = Lists.Repeat(0, TraceLog.Fade);
    public int Next = 0;
    public int Count = 0;
}

// Result of reading one trace key ("file:line") (File is null for an unreadable key)
class TraceSite
{
    public TracedFile? File = null;
    public int Line = 0;
}

class TraceLog
{
    // Number of frames until it fades out
    public const int Fade = 90;

    public int Frame = 0;
    // Record per file (the path in the trace key)
    Dictionary<string, TracedFile> files = [];
    // Keys already read (the same key arrives every frame, so it is read only the first time)
    Dictionary<string, TraceSite> sites = [];
    // Sites of values already read (the value of an unreadable site belongs to no file)
    Dictionary<string, TracedValue> valueSites = [];
    // lider path → trace path (the same file if the endings match, even when written differently)
    Dictionary<string, string> alias = [];

    // When the filter changes, clears the marks and the values of earlier lines, which may be of another instance.
    // Keeps the file and the last frame it was passed (for the mark of the running file)
    public void Forget()
    {
        valueSites = [];
        foreach (var (_, file) in files.Pairs())
        {
            file.Lines = [];
            file.Values = [];
        }
    }

    // Takes what the game did in a frame: the lines it passed and the values it assigned.
    // When narrowed to one instance, passed are those of that instance only, so lines passed by other instances of the same class do not count
    public void Take(List<string> passed, List<TraceValue> values)
    {
        Frame++;
        foreach (var key in passed)
            Hit(key);
        foreach (var v in values)
            Value(v.Site, v.Text);
    }

    public void Value(string site, string text)
    {
        var v = valueSites.GetOrNull(site) ?? ReadValue(site);
        valueSites[site] = v;
        if (v.At == 0)
            v.Since = Frame;
        else if (v.Text != text)
        {
            v.ChangedAt = Frame;
            v.Steady = Frame - v.Since;
            v.Since = Frame;
        }
        v.Text = text;
        v.At = Frame;
        if (text.ToFloatOrNull() is { } f)
        {
            v.Samples[v.Next] = f;
            v.SampleAt[v.Next] = Frame;
            v.Next = (v.Next + 1) % Fade;
            v.Count = Math.Min(Fade, v.Count + 1);
        }
    }

    // Reads "file:line:col:target" (the target contains no ':')
    TracedValue ReadValue(string site)
    {
        var target = LastColon(site);
        var place = site.Slice(0, Math.Max(0, target));
        var column = LastColon(place);
        if (column <= 0 || place.Slice(column + 1).ToIntOrNull() is not { } col)
            return new TracedValue { };
        var line = Read(place.Slice(0, column));
        var v = new TracedValue { Line = line.Line, Col = col, Label = site.Slice(target + 1) };
        if (line.File is not { } file)
            return v;
        var list = file.Values.GetOrNull(v.Line) ?? [];
        file.Values[v.Line] = list;
        var at = 0;
        while (at < list.Count && list[at].Col <= col)
            at++;
        list.Insert(at, v);
        return v;
    }

    public void Hit(string key)
    {
        var site = sites.GetOrNull(key) ?? Read(key);
        sites[key] = site;
        if (site.File is not { } file)
            return;
        file.Lines[site.Line] = Frame;
        file.Last = Frame;
    }

    TraceSite Read(string key)
    {
        var colon = LastColon(key);
        if (colon <= 0 || key.Slice(colon + 1).ToIntOrNull() is not { } line)
            return new TraceSite { };
        var name = key.Slice(0, colon);
        if (!files.ContainsKey(name))
        {
            files[name] = new TracedFile { };
            // When a new file arrives, retries the lookups that were not found
            alias = [];
        }
        return new TraceSite { File = files[name], Line = line };
    }

    // Position of the last : (-1 if there is none)
    public static int LastColon(string s) => s.LastIndexOrNull(":") ?? -1;

    TracedFile? Find(string path)
    {
        var name = alias.GetOrNull(path) ?? Match(path, files.Pairs().Select(file => file.Key)) ?? "";
        alias[path] = name;
        return files.GetOrNull(name);
    }

    // Whether one matches the tail of the other at a '/' boundary
    public static bool SamePath(string a, string b)
    {
        if (a == b)
            return true;
        return a.ByteCount() > b.ByteCount() ? a.EndsWith($"/{b}") : b.EndsWith($"/{a}");
    }

    // The entry in paths that is the same file as path: the same path, or if there is none, the one with the longest SamePath match.
    // If two or more share the longest match (Same.cs against p/Same.cs and q/Same.cs), picks none of them
    public static string? Match(string path, List<string> paths)
    {
        string? best = null;
        var bestLength = -1;
        var tie = false;
        foreach (var p in paths)
        {
            if (p == path)
                return p;
            if (!SamePath(p, path))
                continue;
            var length = Math.Min(p.ByteCount(), path.ByteCount());
            if (length > bestLength)
            {
                best = p;
                bestLength = length;
                tie = false;
            }
            else if (length == bestLength)
            {
                tie = true;
            }
        }
        return tie ? null : best;
    }

    // How many frames ago it was passed (-1 if not passed, also -1 if earlier than Fade)
    public int Age(string path, int line)
    {
        if (Find(path) is not { } file || file.Lines.GetOrNull(line) is not { } at)
            return -1;
        var age = Frame - at;
        return age < Fade ? age : -1;
    }

    // Whether any part of this file was passed within Fade
    public bool Active(string path)
    {
        return Find(path) is { } file && Frame - file.Last < Fade;
    }

    // Executed lines of the file at path → last frame passed (null if there is no record)
    public Dictionary<int, int>? LinesOf(string path)
    {
        return Find(path) is { } file ? file.Lines : null;
    }

    // Values assigned to the targets on line line within Fade frames (in column order)
    public List<TracedValue> ValuesAt(string path, int line)
    {
        List<TracedValue> shown = [];
        if (Find(path) is not { } file || file.Values.GetOrNull(line) is not { } list)
            return shown;
        foreach (var v in list)
            if (Frame - v.At < Fade)
                shown.Add(v);
        return shown;
    }

    // Brightness from 0 (old) to 1 (this frame)
    public static float Glow(int age)
    {
        return age < 0 ? 0 : 1.0f - (float)age / Fade;
    }
}
