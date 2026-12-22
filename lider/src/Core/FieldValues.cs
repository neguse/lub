// Looks up the current values shown on field declaration lines from the game's current values (lub's Sys.Inspect).
// For a static, its value. Instances are found by walking from the game's object and the statics: if there is one, its value; if there are several, the value of the selected instance (nothing is shown until one is selected).
// If there are several, up to MaxMarks instance marks are listed on the class declaration line. Clicking one selects it.
// Instances are identified by InspectNode.Id. The index in a list changes as elements are added or removed, so it is not used to mark an instance.
// lub holds the selected instance weakly, and the selection is cleared when it is collected or no longer reachable (it does not move to another instance).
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
    // Path of the value node (the Path of GameVersion.Inspect; "" for class lines)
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

// An instance found by walking from the roots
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
    // class → path of its static fields
    Dictionary<string, string> statics = [];
    // class → Id of the selected instance
    Dictionary<string, string> selected = [];
    // class → index of the first listed instance
    Dictionary<string, int> pages = [];
    ValueFlash flash = new ValueFlash { };
    int frame = 0;

    // The version whose values are shown (null before the first Refresh), and the frames that the game had advanced by then
    GameVersion? game = null;
    int gameFrames = 0;

    // Called every frame. Everything until the next call is about the version that is watched now
    public void Refresh(OpenGame opened)
    {
        var watched = opened.Watched();
        game = watched;
        gameFrames = opened.Frames;
        flash.Tick();
        var now = frame;
        frame++;
        if (now % DiscoverFrames == 0)
        {
            Discover(watched);
            Forget();
        }
    }

    Dictionary<string, History> histories = [];

    // Appends the current value to key's history and returns it (null if not a number)
    List<float>? Sample(string key, string text)
    {
        if (text.ToFloatOrNull() is not { } v)
            return null;
        var h = histories.GetOrNull(key) ?? new History { };
        histories[key] = h;
        if (h.Frame != gameFrames)
        {
            h.Frame = gameFrames;
            h.Values.Add(v);
            if (h.Values.Count > TraceLog.Fade)
                h.Values.RemoveAt(0);
        }
        return h.Values;
    }

    // Discards histories that have not been shown for a while
    void Forget()
    {
        foreach (var (key, history) in histories.Pairs())
            if (gameFrames - history.Frame > TraceLog.Fade)
                histories.Remove(key);
    }

    // Finds instances by walking from the roots (each instance once, at the first path found), and clears the selection of instances that were collected or are no longer reachable
    void Discover(GameVersion game)
    {
        statics = [];
        foreach (var root in game.Inspect("", 0, MaxChildren))
            if (root.Id == "")
                statics[InspectTree.ClassOf(root.Name)] = root.Path;
        instances = [];
        foreach (var n in game.InspectInstances(MaxDepth, MaxChildren))
        {
            var type = InspectTree.ClassOf(n.Type);
            var list = instances.GetOrNull(type) ?? [];
            instances[type] = list;
            list.Add(new FoundInstance { Path = n.Path, Id = n.Id });
        }
        foreach (var (cls, id) in selected.Pairs())
            if (!game.InspectPinned(cls, id) || instances.GetOrNull(cls) is not { } found || IndexOf(found, id) < 0)
            {
                selected.Remove(cls);
                game.InspectPin(cls, "");
            }
    }

    static int IndexOf(List<FoundInstance> list, string id) => list.IndexOrNull(found => found.Id == id) ?? -1;

    // Current values of the fields among the declarations on lines first to last (from 1)
    public List<FieldValue> For(List<Declaration> declarations, int first, int last)
    {
        List<FieldValue> shown = [];
        Dictionary<string, List<InspectNode>> read = [];
        foreach (var d in declarations)
        {
            if (d.Kind == DeclarationKind.Const || d.Line + 1 < first || d.Line + 1 > last)
                continue;
            if (d.Kind == DeclarationKind.Type)
            {
                if (instances.GetOrNull(d.Name) is { } all && all.Count > 1)
                    shown.Add(ClassLine(d.Line + 1, d.Name, all));
                continue;
            }
            if (d.Name.Cut(".") is not { } parts)
                continue;
            var cls = parts.Before;
            var field = parts.After;
            if (statics.GetOrNull(cls) is { } at && Child(read, at, field) is { } n)
            {
                shown.Add(ValueLine(d.Line + 1, cls, n, n.Path));
                continue;
            }
            if (instances.GetOrNull(cls) is not { } list || list.Count == 0 || Child(read, list[0].Path, field) == null)
                continue;
            var chosen = list.Count == 1 ? 0 : IndexOf(list, selected.GetOrNull(cls) ?? "");
            if (chosen < 0)
                continue;
            // Even if the order shifts before the next search, it does not read a different instance
            var path = Fresh(read, list[chosen]);
            // Remembered per instance, so it follows the same instance and does not light up when the order shifts and the path changes
            if (path != "" && Child(read, path, field) is { } node)
                shown.Add(ValueLine(d.Line + 1, cls, node, $"{list[chosen].Id}.{field}"));
        }
        return shown;
    }

    // The line of a field of class cls whose value is node. key is what its earlier values are remembered under
    FieldValue ValueLine(int line, string cls, InspectNode node, string key) => new FieldValue
    {
        Line = line,
        Class = cls,
        Text = node.Text,
        Path = node.Path,
        Glow = flash.Track(key, node.Text),
        History = Sample(key, node.Text),
    };

    // Marks on the class line. The selected instance is always included, even outside the listed range
    FieldValue ClassLine(int line, string cls, List<FoundInstance> list)
    {
        var row = new FieldValue { Line = line, Class = cls };
        var start = pages.GetOrNull(cls) is { } page && page < list.Count ? page : 0;
        var end = Math.Min(list.Count, start + MaxMarks);
        var id = selected.GetOrNull(cls) ?? "";
        var chosen = IndexOf(list, id);
        var inside = chosen >= start && chosen < end;
        for (var i = start; i < end; i++)
        {
            var found = !inside && chosen >= 0 && i == end - 1 ? list[chosen] : list[i];
            row.Marks.Add(new FieldMark { Class = cls, Id = found.Id, Text = Tag(found.Id), Selected = found.Id == id });
        }
        if (list.Count > MaxMarks)
            row.Marks.Add(new FieldMark { Class = cls, Text = $"… 全 {list.Count} 個" });
        return row;
    }

    // Current path of an instance ("" if the parent has no child with the same Id)
    string Fresh(Dictionary<string, List<InspectNode>> read, FoundInstance found)
    {
        var path = found.Path;
        if ((path.EndsWith("]") ? path.LastIndexOrNull("[") : LastDot(path)) is not { } cut)
            return path;
        var parent = path.Slice(0, cut);
        foreach (var c in Children(read, parent))
            if (c.Id == found.Id)
            {
                found.Path = c.Path;
                return c.Path;
            }
        return "";
    }

    // The child node of path named name
    InspectNode? Child(Dictionary<string, List<InspectNode>> read, string path, string name) =>
        Children(read, path).FirstOrNull(child => child.Name == name);

    // The children of path (those looked up are kept in read)
    List<InspectNode> Children(Dictionary<string, List<InspectNode>> read, string path)
    {
        var children = read.GetOrNull(path) ?? (game is { } g ? g.Inspect(path, 0, MaxChildren) : []);
        read[path] = children;
        return children;
    }

    // Position of the . in front of the last name of path (null for a root)
    static int? LastDot(string path) => path.EndsWith(")") ? null : path.LastIndexOrNull(".");

    // A mark made by shortening the instance Id ("#a3f2"). Used only for display (two can match by chance)
    public static string Tag(string id)
    {
        var digits = "0123456789abcdef";
        var h = 0;
        for (var i = 0; i < id.ByteCount(); i++)
            h = (h * 33 + id.ByteAt(i)) % 65521;
        h = h * 31 % 65521;
        var s = "#";
        for (var shift = 12; shift >= 0; shift -= 4)
            s = $"{s}{digits.Slice((h >> shift) & 15, 1)}";
        return s;
    }

    // The instance whose Id is id (null if none)
    public FoundInstance? Find(string id)
    {
        foreach (var (cls, list) in instances.Pairs())
            if (list.FirstOrNull(found => found.Id == id) is { } found)
                return new FoundInstance { Class = cls, Path = found.Path, Id = id };
        return null;
    }

    // Path of instance id of class cls ("" if not listed)
    public string PathOf(string cls, string id)
    {
        return instances.GetOrNull(cls) is { } list && list.FirstOrNull(found => found.Id == id) is { } one ? one.Path : "";
    }

    public bool IsSelected(string cls, string id)
    {
        return selected.GetOrNull(cls) is { } now && now == id;
    }

    // The app holds the selected instance of cls weakly, and tells when it is gone ("" for path lets it go)
    void Pin(string cls, string path)
    {
        if (game is { } g)
            g.InspectPin(cls, path);
    }

    void Choose(string cls, FoundInstance found)
    {
        selected[cls] = found.Id;
        Pin(cls, found.Path);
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
            at = LastDot(at) is { } dot ? at.Slice(0, dot) : "";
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
            Pin(cls, "");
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
    // The frame of the game appended last
    public int Frame = -1;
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
        foreach (var (key, value) in seen.Pairs())
            if (frame - value.LastFrame > 60)
                seen.Remove(key);
    }

    public float Track(string path, string text)
    {
        var v = seen.GetOrNull(path) ?? new SeenValue { Text = text, Since = frame };
        seen[path] = v;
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
