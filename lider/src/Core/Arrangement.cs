// Arrangement: which screen is where and with which rule, and which window is on which screen in which order.
// It can be recorded under a name and restored. Both the stacked form and the side-by-side form are arrangements.
// Windows are identified by key: code is "code:" plus the open file (the path from Root joined with "|"), the game picture is "game:saved" and "game:draft", and the inspector is "inspector".
// "code:*" means every code window not on another line, and code windows opened after restoring are also put on the screen that has it.
using Lub;

namespace LiderCore;

class ScreenSpec
{
    public string Name = "";
    public ScreenShape Shape = ScreenShape.Plane;
    public ScreenAnchor Anchor = ScreenAnchor.View;
    public Vec3 Position = new Vec3(0, 0, 1);
    public Vec2 Size = new Vec2(1, 1);
    public float Opacity = 1;
    // Rule (in the Layouts.Describe notation)
    public string Layout = "Full";
    public List<string> Windows = [];
}

class Arrangement
{
    public const string AllCode = "code:*";

    public string Name = "";
    public List<ScreenSpec> Screens = [];
    // Key of the window placed in Space (empty if none). It is restored to the place in Screens where this key is written
    public string Space = "";

    // Records the current arrangement
    public static Arrangement Capture(string name, Workspace w)
    {
        var a = new Arrangement { Name = name };
        // The window placed in Space is also recorded in the order of the Screen it returns to
        var inSpace = w.InSpace;
        w.TakeFromSpace();
        if (inSpace is { } taken)
            a.Space = KeyOf(w, taken);
        var home = w.Home ?? w.CodeScreen;
        foreach (var screen in w.Screens)
        {
            // Screens whose rule stacks from an edge (hints, search) show fixed content, so they are not recorded
            if (screen.Layout is Stack)
                continue;
            var spec = new ScreenSpec
            {
                Name = screen.Name,
                Shape = screen.Shape,
                Anchor = screen.Anchor,
                Position = screen.Position,
                Size = screen.Size,
                Opacity = screen.Opacity,
                Layout = Layouts.Describe(screen.Layout),
            };
            foreach (var window in screen.Windows)
            {
                var key = KeyOf(w, window);
                if (key != "")
                    spec.Windows.Add(key);
            }
            if (screen == home)
                spec.Windows.Add(AllCode);
            a.Screens.Add(spec);
        }
        if (inSpace is { } apart)
            w.PutInSpace(apart);
        return a;
    }

    // Restores the arrangement. Changes the shape and rule of screens with matching names and puts the windows back in the recorded order.
    // Windows not in the arrangement stay on their current screen, after the recorded ones
    public void Apply(Workspace w)
    {
        front.Clear();
        w.TakeFromSpace();
        List<Window> all = [];
        foreach (var screen in w.Screens)
            if (screen.Layout is not Stack)
                foreach (var window in screen.Windows)
                    all.Add(window);
        List<Window> placed = [];
        Screen? home = null;
        // The window listed right after "code:*" (newly opened code windows go before it)
        Window? after = null;
        var afterAll = false;
        // Code windows with no line recording their key by name are placed at "code:*"
        List<string> named = [];
        foreach (var spec in Screens)
            foreach (var key in spec.Windows)
                named.Add(key);
        foreach (var spec in Screens)
        {
            if (ScreenNamed(w, spec.Name) is not { } screen)
                continue;
            screen.Shape = spec.Shape;
            screen.Anchor = spec.Anchor;
            screen.Position = spec.Position;
            screen.Size = spec.Size;
            screen.Opacity = spec.Opacity;
            screen.Layout = Layouts.Parse(spec.Layout);
            List<Window> order = [];
            foreach (var key in spec.Windows)
            {
                if (key == AllCode)
                {
                    home = screen;
                    afterAll = true;
                    foreach (var window in all)
                        if (!placed.Contains(window) && window.Content is Code && !named.Contains(KeyOf(w, window)))
                        {
                            order.Add(window);
                            placed.Add(window);
                        }
                    continue;
                }
                foreach (var window in all)
                    if (!placed.Contains(window) && KeyOf(w, window) == key)
                    {
                        order.Add(window);
                        placed.Add(window);
                        if (afterAll && after == null)
                            after = window;
                        break;
                    }
            }
            afterAll = false;
            Put(w, screen, order);
        }
        w.Home = home == w.CodeScreen ? null : home;
        w.HomeBefore = after;
        if (Space != "")
            foreach (var window in all)
                if (KeyOf(w, window) == Space)
                {
                    w.PutInSpace(window);
                    break;
                }
    }

    // Puts windows into the screen's order in this order (moving any that were on other screens).
    // They follow the ones placed before, and windows not in the arrangement remain after them
    void Put(Workspace w, Screen screen, List<Window> windows)
    {
        var at = front.GetOrNull(screen) ?? 0;
        foreach (var window in windows)
        {
            if (w.ScreenOf(window) != screen)
                w.MoveTo(window, screen);
            screen.Windows.Remove(window);
            screen.Windows.Insert(Math.Min(at, screen.Windows.Count), window);
            at++;
        }
        front[screen] = at;
    }

    // During Apply, per screen, how many windows have been placed from the front of the order
    Dictionary<Screen, int> front = [];

    static Screen? ScreenNamed(Workspace w, string name) => w.Screens.FirstOrNull(screen => screen.Name == name);

    // Key that identifies a window ("" for content the arrangement does not identify)
    public static string KeyOf(Workspace w, Window window) => window.Content switch
    {
        Code code => $"code:{code.Tabs.Select(doc => w.Relative(doc.Path)).Join("|")}",
        GameView view => view.Version == GameVersion.Saved ? "game:saved" : "game:draft",
        Inspector => "inspector",
        Diff or Hints or Asset or Osk or Search => "",
    };

    // Lines written to the file: "arrangement name", "space key" if a window is placed in Space, "screen name shape anchor x y z width height opacity rule" per screen, and "window key" per window
    public List<string> Lines()
    {
        List<string> lines = [$"arrangement {Name}"];
        if (Space != "")
            lines.Add($"space {Space}");
        foreach (var s in Screens)
        {
            lines.Add($"screen {s.Name} {(s.Shape == ScreenShape.Plane ? "plane" : "cylinder")} {(s.Anchor == ScreenAnchor.View ? "view" : "world")} {s.Position.X} {s.Position.Y} {s.Position.Z} {s.Size.X} {s.Size.Y} {s.Opacity} {s.Layout}");
            foreach (var key in s.Windows)
                lines.Add($"window {key}");
        }
        return lines;
    }

    // Reads arrangements from lines in the Lines format (unreadable lines are skipped)
    public static List<Arrangement> Read(string text)
    {
        List<Arrangement> all = [];
        Arrangement? arrangement = null;
        ScreenSpec? screen = null;
        foreach (var line in text.SplitBy("\n"))
        {
            if (line.StartsWith("arrangement "))
            {
                var started = new Arrangement { Name = line.Slice(12) };
                all.Add(started);
                arrangement = started;
                screen = null;
            }
            else if (line.StartsWith("space ") && arrangement is { } spaced)
                spaced.Space = line.Slice(6);
            else if (line.StartsWith("screen ") && arrangement is { } a)
            {
                var f = line.SplitBy(" ");
                if (f.Count < 11)
                    continue;
                var spec = new ScreenSpec
                {
                    Name = f[1],
                    Shape = f[2] == "plane" ? ScreenShape.Plane : ScreenShape.Cylinder,
                    Anchor = f[3] == "view" ? ScreenAnchor.View : ScreenAnchor.World,
                    Position = new Vec3(Number(f[4]), Number(f[5]), Number(f[6])),
                    Size = new Vec2(Number(f[7]), Number(f[8])),
                    Opacity = Number(f[9]),
                };
                var layout = f[10];
                for (var i = 11; i < f.Count; i++)
                    layout = $"{layout} {f[i]}";
                spec.Layout = layout;
                a.Screens.Add(spec);
                screen = spec;
            }
            else if (line.StartsWith("window ") && screen is { } s)
                s.Windows.Add(line.Slice(7));
        }
        return all;
    }

    static float Number(string s)
    {
        return s.ToFloatOrNull() ?? 0;
    }
}
