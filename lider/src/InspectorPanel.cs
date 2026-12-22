// The inspector: the values of the game as a tree, or the load of its lines, on one board (InspectView) in one window.
// The tree can be narrowed to an instance. Then the code windows mark the lines that this instance runs, and show its values.
using Lub;
using LiderCore;

class InspectorPanel
{
    public InspectView Board = new InspectView { };
    // Init puts the board in
    public Window Window = new Window { Content = new GameView { } };
    // Instance whose lines are marked (the ScopeId of the tree when the marks were taken last)
    string traced = "";

    public void Init()
    {
        Window.Content = new Inspector { View = Board };
    }

    // ---- Where it is

    // Outside XR the code windows are large, so the text of the inspector is made about the same size
    public static float Scale(Stage stage) => stage.Eye.Unrolled() ? 1.4f : 1;

    public BoardPlace Place(Stage stage) => stage.InspectorPlace(Window);
    // Its left edge (meters at radius Space.R)
    public float Left(Stage stage) => Place(stage).Angle * Space.R - Place(stage).W * 0.5f;
    public bool Seen(Stage stage) => stage.ShowsInspector(Window);

    // Where ray meets the board (0..1 within it, null if it does not)
    public Vec2? At(Stage stage, Ray ray)
    {
        if (!Seen(stage))
            return null;
        var place = Place(stage);
        // What is on flat screens is drawn before the code, so the parts hidden behind code cannot be pointed at
        if (place.Screen.OnPlane() && stage.CodeAt(ray) != null)
            return null;
        return stage.Hit(place, ray);
    }

    // Puts the window on a screen while it is shown, and takes it away while not.
    // beside: it stays right to the left of the focused code window
    public void Arrange(Stage stage, bool beside)
    {
        var w = stage.Work;
        // It is first put where new code windows go. Afterwards it stays on the screen that it was moved to
        var on = w.ScreenOf(Window);
        var home = w.Home ?? w.CodeScreen;
        if (on != null && !Board.Shown)
        {
            w.TakeOut(Window);
            Window.Position = null;
            Window.ViewportRect = null;
            on = null;
        }
        if (Board.Shown && on == null)
        {
            // Leftmost on the code screen (single row), and last on other screens
            if (home == w.CodeScreen)
                home.Windows.Insert(0, Window);
            else
                home.Windows.Add(Window);
            on = home;
        }
        var row = w.CodeScreen.Windows;
        if (beside && on == w.CodeScreen && w.FocusWindow is { } focus && row.Contains(focus))
        {
            row.Remove(Window);
            row.Insert(row.IndexOrNull(window => window == focus) ?? 0, Window);
        }
        // The first code window goes in the middle of the code screen (the inspector is lined up to its left).
        // While that screen is fixed to the view, the view cannot be moved sideways, so the focused window goes in the middle
        if (w.CodeScreen.Anchor == ScreenAnchor.View && w.Focused() is { } focused && row.Contains(focused))
            w.CodeScreen.Origin = focused;
        else
            w.CodeScreen.Origin = row.FirstOrNull(window => window.Content is Code);
        // In a single row, the px of the board and the scale decide the size of the window
        Window.PxW = Board.PxW;
        Window.PxH = Board.PxH;
        Window.Scale = Scale(stage);
        // On flat screens, the rectangle that the arrangement rule gave to the window decides the px of the board
        if (on is { } plane && plane.OnPlane() && Window.Position != null)
            Board.SetSize(Place(stage).W / Scale(stage), Place(stage).H / Scale(stage));
        // A hidden window keeps no focus
        if (w.Focused() == Window && !Seen(stage))
            w.FocusCode();
    }

    // Draws the board if it is on a round screen, and tells whether it did. On flat screens it is shown like the picture of the game
    public bool DrawRound(Stage stage, Canvas world)
    {
        if (!Seen(stage) || Board.Texture is not { } texture || Place(stage).Screen.OnPlane())
            return false;
        var place = Place(stage);
        var on = stage.Eye.CanvasOf(place.Screen, world);
        Theme.Plate(on, Theme.Surface, place.Angle, place.Y, Space.R, place.W, place.H);
        Quad3d.Curved(on, texture, new Color(1, 1, 1, 1), place.Angle, place.Y, Space.R, place.W, place.H, 0, 1);
        return true;
    }

    // ---- What a press on it does

    // The load was pressed at uv: shows another resource, or goes to the place of a row
    public void PressLoad(Workspace w, LoadProfile costs, Search search, Vec2 uv)
    {
        var tab = Board.TabAt(uv);
        if (tab >= 0)
            costs.Metric = tab;
        if (Board.LoadAt(uv) is { } load)
        {
            w.FocusCode();
            search.GoToPlace(w, load.Path, load.Line - 1);
        }
    }

    // The tree was pressed at uv. Gives the row back if its value is to be changed
    public InspectRow? PressTree(Workspace w, OpenGame game, FieldValues fields, Search search, Vec2 uv)
    {
        var crumb = Board.CrumbAt(uv);
        if (crumb >= 0)
        {
            ScopeTo(game, fields, crumb);
            return null;
        }
        if (Board.RowAt(uv) is not { } row)
            return null;
        if (row.Target != "" && Board.OnJump(uv))
        {
            fields.Select(row.Key);
            w.FocusCode();
            search.GoTo(w, row.Target);
        }
        else if (row.Scopable && Board.OnScope(uv))
            EnterScope(game, fields, row);
        else if (row.Openable && !row.Cycle)
            Board.Tree.Toggle(row.Key);
        else if (Editable(game, row))
            return row;
        return null;
    }

    // Whether the value of row can be changed: the game is paused, and the row is no method, no separator, and none that opens
    static bool Editable(OpenGame game, InspectRow row) => game.Paused() && !row.Openable && row.Text != "";

    // Tells the hints what can be done at uv
    public void Hint(HintContext c, OpenGame game, Vec2 uv)
    {
        c.Target = HintTarget.Inspect;
        if (Board.Load)
        {
            c.Jump = Board.LoadAt(uv) != null;
            return;
        }
        c.Crumb = Board.CrumbAt(uv) >= 0;
        if (Board.RowAt(uv) is not { } row)
            return;
        c.Openable = row.Openable && !row.Cycle;
        c.Editable = Editable(game, row);
        c.Open = row.Open;
        c.Jump = row.Target != "" && Board.OnJump(uv);
        c.Scope = row.Scopable && Board.OnScope(uv);
    }

    // The load of the row at uv in words (nothing if there is no load there)
    public List<string> LoadAt(Vec2 uv) => Board.LoadAt(uv) is { } load
        ? LoadProfile.Detail(load.Cost, $"{load.Place}{(load.Sub != "" ? $" ← {load.Sub}" : "")}  {load.Where}", load.Draws > 0 ? $"{load.Draws} draws" : "")
        : [];

    // ---- The instance that the tree is narrowed to. The code windows show its values too (FieldValues)

    // Narrows the tree to a row
    public void EnterScope(OpenGame game, FieldValues fields, InspectRow row)
    {
        Board.Tree.Enter(game.Watched(), row);
        if (row.Id != "")
            fields.Select(row.Key);
    }

    // Narrows to the instance with id (does nothing if it has not been found by tracing from statics)
    public void ScopeToInstance(OpenGame game, FieldValues fields, string id)
    {
        if (fields.Find(id) is not { } found)
            return;
        fields.Select(found.Path);
        Board.Tree.EnterInstance(game.Watched(), found.Class, id, found.Path);
    }

    // Goes back to the i-th level of the breadcrumbs. An instance that is left is no longer selected in the code either
    void ScopeTo(OpenGame game, FieldValues fields, int i)
    {
        var tree = Board.Tree;
        var cls = tree.ScopeClass;
        var id = tree.ScopeId;
        tree.ScopeTo(game.Watched(), i);
        if (id != "" && tree.ScopeId == "" && fields.IsSelected(cls, id))
            fields.Toggle(cls, id);
    }

    // The mark of an instance on the line of its class was pressed in the code: selects it and narrows the tree to it, or undoes both
    public void ToggleInstance(OpenGame game, FieldValues fields, string cls, string id)
    {
        var tree = Board.Tree;
        fields.Toggle(cls, id);
        var path = fields.PathOf(cls, id);
        if (fields.IsSelected(cls, id) && path != "")
            tree.EnterInstance(game.Watched(), cls, id, path);
        else if (tree.ScopeId == id)
            tree.ScopeTo(game.Watched(), 1);
    }

    // Follows the instance to where it is found now by tracing from statics. Goes back to its class when it is found no more
    public void FollowScope(OpenGame game, FieldValues fields)
    {
        var tree = Board.Tree;
        if (tree.ScopeId == "")
            return;
        var path = fields.PathOf(tree.ScopeClass, tree.ScopeId);
        if (path == "")
            tree.ScopeTo(game.Watched(), 1);
        else
            tree.Rebase(path);
    }

    // Takes what the game ran and assigned since the last frame: of the instance that the tree is narrowed to, or of all
    public void TakeTrace(Workspace w, OpenGame game)
    {
        var changed = Board.Tree.ScopeId != traced;
        traced = Board.Tree.ScopeId;
        w.Trace.Take(game.Watched().TakeTraceFor(traced != "" ? InspectTree.ScopePin : ""), game.Watched().TakeValues());
        // The lines taken now ran before the scope changed, so they are of other instances too
        if (changed)
            w.Trace.ForgetLines();
    }
}
