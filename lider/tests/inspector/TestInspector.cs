// Inspector: under each class, fields (values) and methods (execution markers) are listed in declaration order. The classes belong to the game (game/Game.cs).
//   - Shown from startup
//   - Methods being run light up, and methods not being run do not light up but their rows remain. They disappear after not being run for a while
//   - Pressing the → on a row jumps to the declaration, and Ctrl+- goes back
//   - The ≫ on a row narrows down: a class row to the class, an instance row to the instance, and a node with children to that node. Pressing a breadcrumb goes back to that level
//   - Narrowing to an instance also selects that instance in the editor. Pressing an instance marker on a class line in the editor also narrows the inspector to that instance
//   - Narrowing to an instance also lists methods under that instance, and only the methods run by that instance light up
//   - When the narrowed instance can no longer be traced, it goes back to the class
// The game removes the first Crate at a fixed frame, and stops running Tick from a later fixed frame. Both are waited for by watching the game's values.
// Frames are counted from when the game starts running.
using Lub;
using LiderCore;
using LiderEditor;

class TestInspector : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;
    int removedAt = 0;
    int stopAt = 0;
    string first = "";

    public void Init()
    {
        TestInit();
        lider.Init();
        // Check in the overlay layout (code windows lined up in a horizontal row on the cylindrical screen in space)
        _ = Lider.Arrange(Lider.Overlay);
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    void TestFrame(float dt)
    {
        // Wait for the game build
        if (GameApp.Frames == 0)
            return;
        frames++;
        if (failed || frames < 20)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        var view = Lider.Inspector;
        var tree = view.Tree;
        if (frames == 20)
        {
            Check(view.Shown, "the inspector is not shown at the start");
            tree.Toggle("Busy");
            return;
        }
        if (frames == 22)
        {
            Check(Keys(tree, 1, "Busy.") == "Busy.Count Busy.Stop Busy.Crates Busy.Tick() Busy.Never()", $"the members of Busy are {Keys(tree, 1, "Busy.")}");
            Check((Row(tree, "Busy.Tick()") ?? throw new Exception("no row")).Method && (Row(tree, "Busy.Tick()") ?? throw new Exception("no row")).Glow > 0.5f, "the running method does not glow");
            Check((Row(tree, "Busy.Never()") ?? throw new Exception("no row")).Glow == 0, "the method that never ran glows");
            Check((Row(tree, "Busy.Tick()") ?? throw new Exception("no row")).Target == "Busy.Tick", $"the method row goes to {(Row(tree, "Busy.Tick()") ?? throw new Exception("no row")).Target}");
            if (failed)
                return;
            // Pressing → jumps to the declaration
            w.FocusOn($"{Options.Root}/Target.cs");
            var before = w.Focus();
            Press(w, view, tree.Rows.IndexOrNull(item => item == Row(tree, "Busy.Tick()")) ?? -1, 1 - 0.5f * 32 / InspectView.PxW);
            Check(w.Focus() != before && (w.Focus() ?? throw new Exception("no focus")).Path.EndsWith("game/Game.cs") && (w.Focus() ?? throw new Exception("no focus")).Text((w.Focus() ?? throw new Exception("no focus")).Line()).Contains("void Tick"), "pressing → did not jump to the method");
            w.Back();
            Check(w.Focus() == before, "going back did not return");
            // Narrow to the class with ≫
            Press(w, view, tree.Rows.IndexOrNull(item => item == Row(tree, "Busy")) ?? -1, 1 - 1.5f * 32 / InspectView.PxW);
            Check(tree.Crumbs().Join("|") == "全体|Busy", $"the crumbs are {tree.Crumbs().Join("|")}");
            return;
        }
        if (frames == 24)
        {
            Check(Keys(tree, 0, "") == "Busy.Count Busy.Stop Busy.Crates Busy.Tick() Busy.Never()", $"the class scope lists {Keys(tree, 0, "")}");
            // Narrow to a node
            Lider.EnterScope(Row(tree, "Busy.Crates") ?? throw new Exception("no row"));
            return;
        }
        if (frames == 26)
        {
            Check(tree.Crumbs().Join("|") == "全体|Busy|Crates", $"the node crumbs are {tree.Crumbs().Join("|")}");
            var crateOrNull = Row(tree, "Busy.Crates[0]");
            Check(crateOrNull is { } crate && crate.Depth == 0 && crate.Id != "", "the node scope does not list the crates");
            if (failed)
                return;
            // Narrowing to an instance also selects it in the editor
            var c = crateOrNull ?? throw new Exception("no crate");
            Lider.EnterScope(c);
            Check(Lider.Fields.IsSelected("Crate", c.Id), "the editor did not select the crate");
            return;
        }
        if (frames == 28)
        {
            var id = tree.ScopeId;
            Check(tree.Crumbs().Join("|") == $"全体|Crate|{FieldValues.Tag(id)}", $"the instance crumbs are {tree.Crumbs().Join("|")}");
            Check(Keys(tree, 0, "") == "Busy.Crates[0].Hp Busy.Crates[0].Name Crate.Hit()", $"the instance scope lists {Keys(tree, 0, "")}");
            Check((Row(tree, "Crate.Hit()") ?? throw new Exception("no row")).Glow == 0, "Hit glows for the crate that did not run it");
            // Press the whole breadcrumb
            var uv = view.CrumbCenter(0);
            Lider.Click(w, RayAt(uv), false);
            Check(tree.ScopeClass == "" && tree.ScopeId == "", "pressing the first crumb did not go back to all");
            // Narrow to an instance with the editor's marker
            Lider.ToggleInstance("Crate", id);
            Check(tree.ScopeId == id && tree.ScopeClass == "Crate", "the editor mark did not scope the inspector");
            return;
        }
        if (frames == 29)
        {
            // Narrowing to the second Crate, which runs Hit, makes Hit light up
            first = tree.ScopeId;
            Lider.ScopeToInstance(GameApp.Inspect("Busy.Crates", 1, 1)[0].Id);
            return;
        }
        if (frames == 32)
        {
            Check(Row(tree, "Crate.Hit()") != null && (Row(tree, "Crate.Hit()") ?? throw new Exception("no row")).Glow > 0.5f, "Hit does not glow for the crate that runs it");
            Lider.ScopeToInstance(first);
            return;
        }
        if (frames == 34)
        {
            Check(tree.ScopeId == first, "did not scope back to the first crate");
            Check(GameApp.Inspect("Busy.Crates", 0, 100).Count == 2, "the game removed the first crate too early");
            return;
        }
        if (frames > 34 && removedAt == 0)
        {
            // Wait until the game removes the first Crate
            if (GameApp.Inspect("Busy.Crates", 0, 100).Count == 1)
                removedAt = frames;
            Check(frames < 600, "the game did not remove the first crate");
            return;
        }
        if (removedAt > 0 && frames == removedAt + 20)
        {
            // When the narrowed instance can no longer be traced, it goes back to the class (tracing again from the statics happens every 15 frames)
            Check(tree.ScopeId == "" && tree.ScopeClass == "Crate", $"a lost instance did not go back to the class: {tree.Crumbs().Join("|")}");
            tree.ScopeTo(0);
            return;
        }
        if (removedAt > 0 && frames > removedAt + 20 && stopAt == 0)
        {
            // Wait until the game stops running Tick
            if (Row(tree, "Busy.Stop") != null && (Row(tree, "Busy.Stop") ?? throw new Exception("no row")).Text == "true")
                stopAt = frames;
            Check(frames < 600, "the game did not stop");
            return;
        }
        if (stopAt > 0 && frames == stopAt + TraceLog.Fade + 2)
        {
            Check(Row(tree, "Busy.Tick()") != null && (Row(tree, "Busy.Tick()") ?? throw new Exception("no row")).Glow == 0, "the method still glows after it stopped");
            if (failed)
                return;
            Console.WriteLine("PASS");
            App.Quit(0);
        }
    }

    // Keys of the rows at depth whose key starts with prefix
    static string Keys(InspectTree tree, int depth, string prefix)
    {
        List<string> keys = [];
        foreach (var r in tree.Rows)
            if (r.Depth == depth && r.Key.StartsWith(prefix))
                keys.Add(r.Key);
        return keys.Join(" ");
    }

    static InspectRow? Row(InspectTree tree, string key)
    {
        foreach (var r in tree.Rows)
            if (r.Key == key)
                return r;
        return null;
    }

    // Press at horizontal position u on the i-th row of the board
    static void Press(Workspace w, InspectView view, int i, float u)
    {
        var lineH = EditorHost.LineHeight(w.FocusWindow is { } focusWindow ? focusWindow.Code().ViewId() : 0);
        Lider.Click(w, RayAt(new Vec2(u, (view.RowY(i) + lineH * 0.5f) / InspectView.PxH)), false);
    }

    // Ray pointing at a position inside the board
    static Ray RayAt(Vec2 uv)
    {
        var scale = Space.Flat ? 1.4f : 1;
        var r = Space.R;
        var angle = Lider.BoardAngle() + (uv.X - 0.5f) * InspectView.W() * scale / r;
        var y = (0.5f - uv.Y) * InspectView.H() * scale;
        return new Ray(new Vec3(0, 0, 0), Space.At(angle, y, r));
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
