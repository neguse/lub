// The arrangements that the user goes back to by name: the two of lider, and those that the user recorded.
// The recorded ones are in a file of the project. One that has the name of an arrangement of lider takes its place.
using Lub;
using LiderCore;

class Arrangements
{
    // The picture of the game fills the display, with the inspector and the code over it
    public const string Overlay = "overlay";
    // The picture of the game at the left, the code and the inspector at the right
    public const string SideBySide = "side-by-side";

    public List<Arrangement> All = [];
    // Those of them that the user recorded
    List<Arrangement> recorded = [];
    // Name of the one that lider went to last
    public string Current = "";
    // Whether the file was read
    bool loaded = false;

    static string PathIn(Workspace w) => $"{w.Root}/.lider/arrangements.txt";

    // Makes the two of lider from the screens as they are at the start
    public void Init(Workspace w, Screen backdrop)
    {
        var overlay = Arrangement.Capture(Overlay, w);
        var side = Arrangement.Capture(SideBySide, w);
        foreach (var spec in side.Screens)
        {
            spec.Windows.Clear();
            if (spec.Name != backdrop.Name)
                continue;
            // It stands in the world: in XR it does not follow the head, and one turns to see its edges
            spec.Anchor = ScreenAnchor.World;
            spec.Layout = "MainStack mains=1";
            spec.Windows = ["game:saved", "game:draft", Arrangement.AllCode, "inspector"];
        }
        foreach (var spec in overlay.Screens)
        {
            spec.Windows.Clear();
            if (spec.Name == backdrop.Name)
            {
                spec.Layout = "Even";
                spec.Windows = ["game:saved", "game:draft"];
            }
            else if (spec.Name == w.CodeScreen.Name)
                spec.Windows = ["inspector", Arrangement.AllCode];
        }
        All = [side, overlay];
        Current = Overlay;
    }

    // Reads the file, once, when it can be read. true if that added names
    public bool Load(Workspace w)
    {
        if (loaded)
            return false;
        var file = Io.LoadText(PathIn(w));
        if (file.Status == IoStatus.Pending)
            return false;
        loaded = true;
        if (file.Text is not { } text)
            return false;
        foreach (var arrangement in Arrangement.Read(text))
            Keep(arrangement);
        return true;
    }

    // Records how the windows are now, in place of an arrangement of the same name
    public void Record(Workspace w, string name)
    {
        Keep(Arrangement.Capture(name, w));
        Current = name;
        List<string> lines = [];
        foreach (var arrangement in recorded)
            foreach (var line in arrangement.Lines())
                lines.Add(line);
        _ = w.Editor.Write(PathIn(w), $"{lines.Join("\n")}\n");
    }

    void Keep(Arrangement arrangement)
    {
        Put(recorded, arrangement);
        Put(All, arrangement);
    }

    static void Put(List<Arrangement> list, Arrangement arrangement)
    {
        if (list.IndexOrNull(item => item.Name == arrangement.Name) is { } at)
            list[at] = arrangement;
        else
            list.Add(arrangement);
    }

    public Arrangement? Find(string name) => All.FirstOrNull(item => item.Name == name);

    // Name of the one after the current one
    public string Next() => All[((All.IndexOrNull(item => item.Name == Current) ?? 0) + 1) % All.Count].Name;
}
