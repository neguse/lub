// Looks up the current values shown on field declaration lines from the game's current values (lub's Sys.Inspect).
// For a static, its value. Instances are found by walking from statics: if there is one, its value; if there are several, the value of the selected instance (nothing is shown until one is selected).
// If there are several, up to MaxMarks instance marks are listed on the class declaration line. Clicking one selects it.
// Instances are identified by their table address (InspectNode.Id). The index in a list changes as elements are added or removed, so it is not used to mark an instance.
// lub holds the selected instance weakly, and the selection is cleared when it is collected or no longer reachable from statics (it does not move to another instance).
using Lub;

namespace LiderCore;

// One clickable mark on a class declaration line
class FieldMark
{
    public string Class = "";
    // Instance Id. "" is the mark that shows more
    public string Id = "";
    // Text to show ("#a3f2", "… 全 9 個")
    public string Text = "";
    public bool Selected = false;
    // Where it was drawn in the window (set by PanelView when drawing)
    public float X0 = 0;
    public float X1 = 0;
}

class FieldValue
{
    // Line (from 1)
    public required int Line;
    // Value ("" for class lines)
    public string Text = "";
    // Path of the value node (the Path of Watched.Inspect; "" for class lines)
    public string Path = "";
    // Strength of the highlight after a change (0 to 1)
    public float Glow = 0;
    // For numbers, the values of recent frames (oldest first; null if not a number)
    public List<float>? History = null;
    // The field's class, or the class of the declaration
    public string Class = "";
    // Marks on the class line (marks for the several instances, and the mark that shows more)
    public List<FieldMark> Marks = [];
}

// An instance found by walking from statics
class FoundInstance
{
    public string Class = "";
    public string Path = "";
    public string Id = "";
}

class FieldValues
{
    // Interval for searching for instances again, and the limits on walk depth and children per node
    const int DiscoverFrames = 15;
    const int MaxDepth = 8;
    const int MaxChildren = 1000;
    // Number of instances listed on a class line
    const int MaxMarks = 4;

    // class → found instances (in the order found)
    Dictionary<string, List<FoundInstance>> instances = [];
    // class → Id of the selected instance
    Dictionary<string, string> selected = [];
    // class → index of the first listed instance
    Dictionary<string, int> pages = [];
    ValueFlash flash = new ValueFlash { };
    int frame = 0;

    // Called every frame
    public void Refresh()
    {
        flash.Tick();
        var now = frame;
        frame++;
        if (now % DiscoverFrames == 0)
        {
            Discover();
            Forget();
        }
    }

    Dictionary<string, History> histories = [];

    // Appends the current value to key's history and returns it (null if not a number)
    List<float>? Sample(string key, string text)
    {
        if (text.ToFloatOrNull() is not { } v)
            return null;
        var hOrNull = histories.GetOrNull(key);
        if (hOrNull == null)
        {
            var hNow = new History { };
            hOrNull = hNow;
            histories[key] = hNow;
        }
        var h = hOrNull ?? throw new Exception("no h");
        if (h.Frame != GameApp.Frames)
        {
            h.Frame = GameApp.Frames;
            h.Values.Add(v);
            if (h.Values.Count > TraceLog.Fade)
                h.Values.RemoveAt(0);
        }
        return h.Values;
    }

    // Discards histories that have not been shown for a while
    void Forget()
    {
        List<string> gone = [];
        foreach (var (key2, value) in histories.Pairs())
            if (GameApp.Frames - value.Frame > TraceLog.Fade)
                gone.Add(key2);
        foreach (var key in gone)
            histories.Remove(key);
    }

    // Finds instances by walking from statics (each instance once, at the first path found), and clears the selection of instances that were collected or are no longer reachable
    void Discover()
    {
        instances = [];
        foreach (var n in Watched.InspectInstances(MaxDepth, MaxChildren))
        {
            var listOrNull = instances.GetOrNull(n.Type);
            if (listOrNull == null)
            {
                List<FoundInstance> listNow = [];
                listOrNull = listNow;
                instances[n.Type] = listNow;
            }
            var list = listOrNull ?? throw new Exception("no list");
            list.Add(new FoundInstance { Path = n.Path, Id = n.Id });
        }
        List<string> gone = [];
        foreach (var (key, value) in selected.Pairs())
            if (!Watched.InspectPinned(key, value) || instances.GetOrNull(key) is not { } found || IndexOf(found, value) < 0)
                gone.Add(key);
        foreach (var cls in gone)
        {
            selected.Remove(cls);
            Watched.InspectPin(cls, "");
        }
    }

    static int IndexOf(List<FoundInstance> list, string id)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i].Id == id)
                return i;
        return -1;
    }

    // Current values of the fields among the declarations on lines first to last (from 1)
    public List<FieldValue> For(List<Declaration> declarations, int first, int last)
    {
        List<FieldValue> shown = [];
        Dictionary<string, List<InspectNode>> read = [];
        foreach (var d in declarations)
        {
            if (d.Const || d.Line + 1 < first || d.Line + 1 > last)
                continue;
            var parts = PartsOf(d.Name);
            if (d.IsType)
            {
                var type = parts.Last;
                if (instances.GetOrNull(type) is { } all && all.Count > 1)
                    shown.Add(ClassLine(d.Line + 1, type, all));
                continue;
            }
            if (parts.Class == "")
                continue;
            var cls = parts.Class;
            var field = parts.Last;
            var value = new FieldValue { Line = d.Line + 1, Class = cls };
            var nodeOrNull = Child(read, cls, field);
            if (nodeOrNull is { } n)
            {
                value.Text = n.Text;
                value.Path = n.Path;
                value.Glow = flash.Track(n.Path, n.Text);
                value.History = Sample(n.Path, n.Text);
                shown.Add(value);
                continue;
            }
            if (instances.GetOrNull(cls) is not { } list || list.Count == 0 || !IsField(read, list[0].Path, field))
                continue;
            var oneOrNull = list.Count == 1 ? list[0] : null;
            if (oneOrNull == null && selected.GetOrNull(cls) is { } id && IndexOf(list, id) >= 0)
                oneOrNull = list[IndexOf(list, id)];
            if (oneOrNull is not { } one)
                continue;
            // Even if the order shifts before the next search, it does not read a different instance
            var path = Fresh(read, one);
            nodeOrNull = path != "" ? Child(read, path, field) : null;
            if (nodeOrNull is not { } node)
                continue;
            value.Text = node.Text;
            value.Path = node.Path;
            // Remembered per instance so it does not light up when the order shifts and the path changes
            value.Glow = flash.Track($"{one.Id}.{field}", node.Text);
            // Remembered per instance so it follows the same instance even if the order shifts
            value.History = Sample($"{one.Id}.{field}", node.Text);
            shown.Add(value);
        }
        return shown;
    }

    Dictionary<string, NameParts> names = [];

    NameParts PartsOf(string name)
    {
        var partsOrNull = names.GetOrNull(name);
        if (partsOrNull is { } p)
            return p;
        var parts = new NameParts { };
        partsOrNull = parts;
        var dot = LastDot(name);
        parts.Last = Utf8.From(name, dot + 1);
        if (dot >= 0)
        {
            var start = LastDot(Utf8.Sub(name, 0, dot)) + 1;
            parts.Class = Utf8.Sub(name, start, dot - start);
        }
        names[name] = parts;
        return parts;
    }

    // Marks on the class line. The selected instance is always included, even outside the listed range
    FieldValue ClassLine(int line, string cls, List<FoundInstance> list)
    {
        var row = new FieldValue { Line = line, Class = cls };
        var start = pages.GetOrNull(cls) is { } page && page < list.Count ? page : 0;
        var end = Math.Min(list.Count, start + MaxMarks);
        var idOrNull = selected.GetOrNull(cls);
        var chosen = idOrNull is { } id ? IndexOf(list, id) : -1;
        var inside = chosen >= start && chosen < end;
        for (var i = start; i < end; i++)
        {
            var found = !inside && chosen >= 0 && i == end - 1 ? list[chosen] : list[i];
            row.Marks.Add(new FieldMark { Class = cls, Id = found.Id, Text = Tag(found.Id), Selected = found.Id == idOrNull });
        }
        if (list.Count > MaxMarks)
            row.Marks.Add(new FieldMark { Class = cls, Text = $"… 全 {list.Count} 個" });
        return row;
    }

    // Current path of an instance ("" if the parent has no child with the same Id)
    static string Fresh(Dictionary<string, List<InspectNode>> read, FoundInstance found)
    {
        var path = found.Path;
        var cut = -1;
        if (path.EndsWith("]"))
        {
            for (var i = Utf8.Bytes(path) - 1; i >= 0 && cut < 0; i--)
                if (Utf8.At(path, i) == '[')
                    cut = i;
        }
        else
            cut = LastDot(path);
        if (cut <= 0)
            return path;
        var parent = Utf8.Sub(path, 0, cut);
        _ = Child(read, parent, "");
        foreach (var c in read[parent])
            if (c.Id == found.Id)
            {
                found.Path = c.Path;
                return c.Path;
            }
        return "";
    }

    static bool IsField(Dictionary<string, List<InspectNode>> read, string path, string name)
    {
        return Child(read, path, name) != null;
    }

    // The child node of path named name (children looked up are recorded in read)
    static InspectNode? Child(Dictionary<string, List<InspectNode>> read, string path, string name)
    {
        var childrenOrNull = read.GetOrNull(path);
        if (childrenOrNull == null)
        {
            var c = Watched.Inspect(path, 0, MaxChildren);
            childrenOrNull = c;
            read[path] = c;
        }
        var children = childrenOrNull ?? throw new Exception("no children");
        foreach (var c in children)
            if (c.Name == name)
                return c;
        return null;
    }

    static int LastDot(string s)
    {
        for (var i = Utf8.Bytes(s) - 1; i >= 0; i--)
            if (Utf8.At(s, i) == '.')
                return i;
        return -1;
    }

    // A mark made by shortening the instance Id ("#a3f2"). Used only for display (two can match by chance)
    public static string Tag(string id)
    {
        var digits = "0123456789abcdef";
        var h = 0;
        var u = id;
        for (var i = 0; i < u.ByteCount(); i++)
            h = (h * 33 + u.ByteAt(i)) % 65521;
        h = h * 31 % 65521;
        var s = "#";
        for (var shift = 12; shift >= 0; shift -= 4)
            s = $"{s}{Utf8.Sub(digits, (h >> shift) & 15, 1)}";
        return s;
    }

    // The instance found from statics whose Id is id (null if none)
    public FoundInstance? Find(string id)
    {
        foreach (var (key, value) in instances.Pairs())
        {
            var at = IndexOf(value, id);
            if (at >= 0)
                return new FoundInstance { Class = key, Path = value[at].Path, Id = id };
        }
        return null;
    }

    // Path of instance id of class cls ("" if not listed)
    public string PathOf(string cls, string id)
    {
        if (instances.GetOrNull(cls) is { } list && IndexOf(list, id) >= 0)
            return list[IndexOf(list, id)].Path;
        return "";
    }

    public bool IsSelected(string cls, string id)
    {
        return selected.GetOrNull(cls) is { } now && now == id;
    }

    void Choose(string cls, FoundInstance found)
    {
        selected[cls] = found.Id;
        Watched.InspectPin(cls, found.Path);
    }

    // Selects the nearest instance among path and its ancestors (from an inspector line)
    public void Select(string path)
    {
        var at = path;
        while (at != "")
        {
            foreach (var (key, value) in instances.Pairs())
                foreach (var found in value)
                    if (found.Path == at)
                    {
                        Choose(key, found);
                        return;
                    }
            var dot = LastDot(at);
            at = dot < 0 ? "" : Utf8.Sub(at, 0, dot);
        }
    }

    // Selects an instance (deselects it if already selected)
    public void Toggle(string cls, string id)
    {
        if (instances.GetOrNull(cls) is not { } list || IndexOf(list, id) < 0)
            return;
        if (IsSelected(cls, id))
        {
            selected.Remove(cls);
            Watched.InspectPin(cls, "");
            return;
        }
        Choose(cls, list[IndexOf(list, id)]);
    }

    // Lists the next instances on the class line (after the last comes the first)
    public void NextPage(string cls)
    {
        if (instances.GetOrNull(cls) is not { } list)
            return;
        var next = (pages.GetOrNull(cls) ?? 0) + MaxMarks;
        pages[cls] = next < list.Count ? next : 0;
    }
}

// History of numeric values over recent frames (one per frame the game advanced; appended only while shown)
class History
{
    public List<float> Values = [];
    // The last frame appended (GameApp.Frames)
    public int Frame = -1;
}

// The last part of a declaration name and the part before it (the class; "" if there is only one part). Cached per name to avoid splitting every frame
class NameParts
{
    public string Class = "";
    public string Last = "";
}

// Remembers values, and when a value that has not changed for a while (SteadyFrames) changes, returns a highlight strength for the following SteadyFrames
class ValueFlash
{
    public const int SteadyFrames = 20;
    Dictionary<string, SeenValue> seen = [];
    int frame = 0;

    public void Tick()
    {
        frame++;
        // Forgets values that are no longer looked up
        if (frame % 60 != 0)
            return;
        List<string> stale = [];
        foreach (var (key, value) in seen.Pairs())
            if (frame - value.LastFrame > 60)
                stale.Add(key);
        foreach (var k in stale)
            seen.Remove(k);
    }

    public float Track(string path, string text)
    {
        var vOrNull = seen.GetOrNull(path);
        if (vOrNull == null)
        {
            var vNow = new SeenValue { Text = text, Since = frame };
            vOrNull = vNow;
            seen[path] = vNow;
        }
        var v = vOrNull ?? throw new Exception("no v");
        v.LastFrame = frame;
        if (v.Text != text)
        {
            v.ChangedAt = v.Since <= frame - SteadyFrames ? frame : -1;
            v.Text = text;
            v.Since = frame;
        }
        if (v.ChangedAt < 0)
            return 0;
        return Math.Max(0, 1 - (float)(frame - v.ChangedAt) / SteadyFrames);
    }
}

class SeenValue
{
    public string Text = "";
    // The frame when it became the current Text
    public required int Since;
    // The frame when it changed after a steady period (-1 = none)
    public int ChangedAt = -1;
    public int LastFrame = 0;
}
