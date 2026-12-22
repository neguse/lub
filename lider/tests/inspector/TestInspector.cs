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
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int removedAt = 0;
    int stopAt = 0;
    string first = "";

    public void Init()
    {
        lider.Init(640, 360, overlay: true);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        // Wait for the game build
        if (lider.GameFrames() == 0)
            return;
        frames++;
        if (Test.Failed || frames < 20)
            return;
        var w = lider.Work();
        var view = lider.Inspector();
        var tree = view.Tree;
        if (frames == 20)
        {
            Test.Check(view.Shown, "the inspector is not shown at the start");
            tree.Toggle("Busy");
            return;
        }
        if (frames == 22)
        {
            Test.Check(Keys(tree, 1, "Busy.") == "Busy.Count Busy.Stop Busy.Crates Busy.Tick() Busy.Never()", $"the members of Busy are {Keys(tree, 1, "Busy.")}");
            Test.Check(Row(tree, "Busy.Tick()").Method && Row(tree, "Busy.Tick()").Glow > 0.5f, "the running method does not glow");
            Test.Check(Row(tree, "Busy.Never()").Glow == 0, "the method that never ran glows");
            Test.Check(Row(tree, "Busy.Tick()").Target == "Busy.Tick", $"the method row goes to {Row(tree, "Busy.Tick()").Target}");
            if (Test.Failed)
                return;
            // Pressing → jumps to the declaration
            w.FocusOn($"{Options.Root}/Target.cs");
            var before = w.Focus();
            Press(view, "Busy.Tick()", 1 - 0.5f * 32 / InspectView.PxW);
            Test.Check(w.Focus() != before && lider.FocusFile().Path.EndsWith("game/Game.cs") && lider.FocusFile().Text(lider.FocusFile().Line()).Contains("void Tick"), "pressing → did not jump to the method");
            w.Back();
            Test.Check(w.Focus() == before, "going back did not return");
            // Narrow to the class with ≫
            Press(view, "Busy", 1 - 1.5f * 32 / InspectView.PxW);
            Test.Check(tree.Crumbs().Join("|") == "全体|Busy", $"the crumbs are {tree.Crumbs().Join("|")}");
            return;
        }
        if (frames == 24)
        {
            Test.Check(Keys(tree, 0, "") == "Busy.Count Busy.Stop Busy.Crates Busy.Tick() Busy.Never()", $"the class scope lists {Keys(tree, 0, "")}");
            // Narrow to a node
            lider.EnterScope(Row(tree, "Busy.Crates"));
            return;
        }
        if (frames == 26)
        {
            Test.Check(tree.Crumbs().Join("|") == "全体|Busy|Crates", $"the node crumbs are {tree.Crumbs().Join("|")}");
            var crateOrNull = Found(tree, "Busy.Crates[0]");
            Test.Check(crateOrNull is { } crate && crate.Depth == 0 && crate.Id != "", "the node scope does not list the crates");
            if (Test.Failed)
                return;
            // Narrowing to an instance also selects it in the editor
            var c = crateOrNull ?? throw new Exception("no crate");
            lider.EnterScope(c);
            Test.Check(lider.Fields().IsSelected("Crate", c.Id), "the editor did not select the crate");
            return;
        }
        if (frames == 28)
        {
            var id = tree.ScopeId;
            Test.Check(tree.Crumbs().Join("|") == $"全体|Crate|{FieldValues.Tag(id)}", $"the instance crumbs are {tree.Crumbs().Join("|")}");
            Test.Check(Keys(tree, 0, "") == "Busy.Crates[0].Hp Busy.Crates[0].Name Crate.Hit()", $"the instance scope lists {Keys(tree, 0, "")}");
            Test.Check(Row(tree, "Crate.Hit()").Glow == 0, "Hit glows for the crate that did not run it");
            // Press the whole breadcrumb
            var uv = view.CrumbCenter(0);
            lider.ClickAlong(PointAt(uv));
            Test.Check(tree.ScopeClass == "" && tree.ScopeId == "", "pressing the first crumb did not go back to all");
            // Narrow to an instance with the editor's marker
            lider.ToggleInstance("Crate", id);
            Test.Check(tree.ScopeId == id && tree.ScopeClass == "Crate", "the editor mark did not scope the inspector");
            return;
        }
        if (frames == 29)
        {
            // Narrowing to the second Crate, which runs Hit, makes Hit light up
            first = tree.ScopeId;
            lider.ScopeToInstance(lider.Values("Busy.Crates")[1].Id);
            return;
        }
        if (frames == 32)
        {
            Test.Check(Found(tree, "Crate.Hit()") != null && Row(tree, "Crate.Hit()").Glow > 0.5f, "Hit does not glow for the crate that runs it");
            lider.ScopeToInstance(first);
            return;
        }
        if (frames == 34)
        {
            Test.Check(tree.ScopeId == first, "did not scope back to the first crate");
            Test.Check(lider.Values("Busy.Crates").Count == 2, "the game removed the first crate too early");
            return;
        }
        if (frames > 34 && removedAt == 0)
        {
            // Wait until the game removes the first Crate
            if (lider.Values("Busy.Crates").Count == 1)
                removedAt = frames;
            Test.Check(frames < 600, "the game did not remove the first crate");
            return;
        }
        if (removedAt > 0 && frames == removedAt + 20)
        {
            // When the narrowed instance can no longer be traced, it goes back to the class (tracing again from the statics happens every 15 frames)
            Test.Check(tree.ScopeId == "" && tree.ScopeClass == "Crate", $"a lost instance did not go back to the class: {tree.Crumbs().Join("|")}");
            tree.ScopeTo(lider.OpenedGame().Watched(), 0);
            return;
        }
        if (removedAt > 0 && frames > removedAt + 20 && stopAt == 0)
        {
            // Wait until the game stops running Tick
            if (Found(tree, "Busy.Stop") != null && Row(tree, "Busy.Stop").Text == "true")
                stopAt = frames;
            Test.Check(frames < 600, "the game did not stop");
            return;
        }
        if (stopAt > 0 && frames == stopAt + TraceLog.Fade + 2)
        {
            Test.Check(Found(tree, "Busy.Tick()") != null && Row(tree, "Busy.Tick()").Glow == 0, "the method still glows after it stopped");
            Test.Pass();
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

    static InspectRow? Found(InspectTree tree, string key) => tree.Rows.FirstOrNull(row => row.Key == key);

    static InspectRow Row(InspectTree tree, string key) => Found(tree, key) ?? throw new Exception($"the inspector has no row {key}");

    // Press at horizontal position u on the row of the board that has key
    void Press(InspectView view, string key, float u)
    {
        var i = view.Tree.Rows.IndexOrNull(row => row.Key == key) ?? throw new Exception($"the inspector has no row {key}");
        var lineH = Ed.LineHeight(lider.FocusWindow().Code().ViewId());
        lider.ClickAlong(PointAt(new Vec2(u, (view.RowY(i) + lineH * 0.5f) / InspectView.PxH)));
    }

    // Where a position inside the board is in the space
    Vec3 PointAt(Vec2 uv)
    {
        var scale = 1.4f; // of the board without XR
        var r = Space.R;
        var angle = lider.BoardAngle() + (uv.X - 0.5f) * InspectView.W() * scale / r;
        var y = (0.5f - uv.Y) * InspectView.H() * scale;
        return Space.At(angle, y, r);
    }
}
