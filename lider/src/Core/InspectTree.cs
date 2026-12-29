// Inspector lines: lists the game's current values (lub's Sys.Inspect) and recently executed methods (TraceLog), walking only the open nodes.
// The roots are the classes of the game that have a value: first that of the game's object, then those with static fields.
// Under a class, methods (with execution marks) and static fields (with values) are listed in the order of declaration in the source. Under an instance, fields are listed in declaration order.
// Sequences (List and arrays) whose elements are all instances of the same class become a table, with one element per row and fields as columns.
// Sequences with more than ChunkSize elements are split into nodes of ChunkSize each.
// Values are looked up again on every Refresh, and when a value that has not changed for a while (SteadyFrames) changes, Glow is set for the following SteadyFrames.
// Scope: everything / class / instance / a node below it. Only the children of the scoped node are listed, and the breadcrumbs (Crumbs) go back up a level.
using Lub;

namespace LiderCore;

class InspectRow
{
    // The class that the root of the line is or belongs to, and the path of that root
    public required string Root;
    public required string RootPath;
    // Key for opening and closing (the node's Path; for a chunk, the sequence's Path + "#" + the chunk index; for a method, "class.method()")
    public string Key = "";
    public required int Depth;
    public string Name = "";
    // Id of the instance ("" otherwise)
    public string Id = "";
    // Whether the instance with Id is selected (set by InspectView)
    public bool Selected = false;
    // Name, and the instance mark
    public string Label() => Id == "" ? Name : $"{Name} {FieldValues.Tag(Id)}";
    public string Text = "";
    // Name of the declaration to jump to (the class for class and instance, "class.member" for fields and methods; "" if none)
    public string Target = "";
    // Whether the file of Target's class is executing (set by InspectView)
    public bool Running = false;
    public bool Openable = false;
    public bool Open = false;
    // The same table as an ancestor (cannot be opened)
    public bool Cycle = false;
    // Column names for a table header, per-column values for a table row ("" for missing fields). null otherwise
    public List<string>? Cells = null;
    public bool Header = false;
    // A method line (Glow is the recent-execution strength)
    public bool Method = false;
    // A line that can be scoped into with ≫ (class, instance, node with children)
    public bool Scopable = false;
    // Highlight strength from a change in the Text and Cells values, or the recent-execution strength for methods (0 to 1)
    public float Glow = 0;
    public List<float>? CellGlow = null;
    // The drawn value (Text, or the per-column values of a table row; values that did not fit the width end with …; set by InspectView)
    public List<string> Shown = [];
}

// A class at the top of the tree, and where its values are: its object, its static fields, or both
record struct InspectRoot(string Name, List<string> Paths);

class InspectTree
{
    public const int ChunkSize = 100;
    public const int MaxColumns = 8;
    // Key that weakly holds the scoped instance (Sys.InspectPin; InspectorPanel.TakeTrace also uses it to look up the lines for that instance)
    public const string ScopePin = "lider_scope";

    public List<InspectRow> Rows = [];
    Dictionary<string, bool> opened = [];
    ValueFlash flash = new ValueFlash { };

    // Scope: class (ScopeClass), instance (ScopeBase is its Path, ScopeId its Id), and a node below it (ScopePath). For everything, all are ""
    public string ScopeClass = "";
    public string ScopeBase = "";
    public string ScopeId = "";
    public string ScopePath = "";
    // Path of the root that the scoped class or node belongs to
    string scopeRoot = "";

    public bool IsOpen(string key)
    {
        return opened.ContainsKey(key);
    }

    public void Toggle(string key)
    {
        if (IsOpen(key))
            opened.Remove(key);
        else
            opened[key] = true;
    }

    // Breadcrumb names (the first is everything)
    public List<string> Crumbs()
    {
        List<string> crumbs = ["全体"];
        if (ScopeClass == "")
            return crumbs;
        crumbs.Add(ScopeClass);
        if (ScopeBase != "")
            crumbs.Add(FieldValues.Tag(ScopeId));
        var under = ScopeBase != "" ? ScopeBase : scopeRoot;
        if (ScopePath != "" && ScopePath != under)
            crumbs.Add(ScopePath.StartsWith($"{under}.") ? ScopePath.Slice(under.ByteCount() + 1) : ScopePath);
        return crumbs;
    }

    // Goes back to the i-th breadcrumb level of the values of game
    public void ScopeTo(GameVersion game, int i)
    {
        if (i <= 0)
            ScopeClass = "";
        if (i <= 1)
        {
            ScopeBase = "";
            ScopeId = "";
            ScopePath = "";
            game.InspectPin(ScopePin, "");
        }
        else if (i == 2 && ScopeBase != "")
            ScopePath = ScopeBase;
    }

    // Scopes into a line (a class root to the class, an instance to the instance, any other node to that node)
    public void Enter(GameVersion game, InspectRow row)
    {
        if (!row.Scopable)
            return;
        if (row.Id != "" && row.Key != row.RootPath)
        {
            EnterInstance(game, row.Target, row.Id, row.Key);
            return;
        }
        if (row.Depth == 0 && ScopeClass == "")
        {
            ScopeTo(game, 1);
            ScopeClass = row.Root;
            return;
        }
        if (ScopeClass == "")
            ScopeClass = row.Root;
        scopeRoot = row.RootPath;
        ScopePath = row.Key;
    }

    // Scopes into the instance at path (class cls, Id id)
    public void EnterInstance(GameVersion game, string cls, string id, string path)
    {
        ScopeClass = cls;
        ScopeBase = path;
        ScopePath = path;
        ScopeId = id;
        game.InspectPin(ScopePin, path);
    }

    // When the scoped instance's path changes (elements were added to or removed from the sequence), moves the scope along with the node below it
    public void Rebase(string path)
    {
        if (ScopeBase == "" || path == ScopeBase)
            return;
        ScopePath = $"{path}{ScopePath.Slice(ScopeBase.ByteCount())}";
        ScopeBase = path;
    }

    // Rebuilds Rows by walking the open nodes from the roots of the values of game.
    // With work and search, lists methods under classes and orders fields by declaration (otherwise in Sys.Inspect order)
    public void Refresh(GameVersion game, Workspace? work = null, Search? search = null)
    {
        flash.Tick();
        Rows.Clear();
        // If the scoped instance is collected or no longer reachable, goes back to the class (does not move to another instance)
        if (ScopeId != "" && !game.InspectPinned(ScopePin, ScopeId))
            ScopeTo(game, 1);
        if (ScopePath != "")
        {
            var inside = new Walk { Game = game, Work = work, Search = search, Root = ScopeClass, RootPath = scopeRoot };
            // Under an instance, also lists the methods hit on that instance (TraceLog holds only that instance's lines)
            if (ScopePath == ScopeBase)
                AddMembers(inside, ScopeClass, ScopePath, 0, true);
            else
                AddRange(inside, ScopePath, 0, 1000, 0, ScopeClass);
            return;
        }
        foreach (var top in Roots(game))
        {
            var walk = new Walk { Game = game, Work = work, Search = search, Root = top.Name, RootPath = top.Paths[0] };
            if (ScopeClass == "")
                AddRoot(walk, top);
            else if (top.Name == ScopeClass)
                AddRootMembers(walk, top, 0);
        }
    }

    // The roots. The class of the game comes once, with its object and with its static fields
    static List<InspectRoot> Roots(GameVersion game)
    {
        Dictionary<string, InspectRoot> roots = [];
        foreach (var n in game.Inspect("", 0, 1000))
        {
            var name = ClassOf(n.Id != "" ? n.Type : n.Name);
            if (roots.GetOrNull(name) is { } same)
                same.Paths.Add(n.Path);
            else
                roots[name] = new InspectRoot(name, [n.Path]);
        }
        return roots.Pairs().Select(root => root.Value);
    }

    void AddRoot(Walk walk, InspectRoot top)
    {
        var open = IsOpen(walk.RootPath);
        Rows.Add(new InspectRow
        {
            Root = walk.Root,
            RootPath = walk.RootPath,
            Key = walk.RootPath,
            Depth = 0,
            Name = walk.Root,
            Target = walk.Root,
            Openable = true,
            Open = open,
            Scopable = true,
        });
        if (open)
            AddRootMembers(walk, top, 1);
    }

    // Lists the methods of a root once, and the fields of its object and its static ones
    void AddRootMembers(Walk walk, InspectRoot top, int depth)
    {
        for (var i = 0; i < top.Paths.Count; i++)
        {
            walk.RootPath = top.Paths[i];
            AddMembers(walk, walk.Root, walk.RootPath, depth, i == 0);
        }
    }

    // The name of a class without its namespace, as the declarations name it
    public static string ClassOf(string type) => type.LastIndexOrNull(".") is { } dot ? type.Slice(dot + 1) : type;

    // Turns node n in the owning class (owner) into a line
    void AddNode(Walk walk, InspectNode n, int depth, string owner)
    {
        var target = n.Id != "" ? ClassOf(n.Type) : owner != "" && !n.Name.StartsWith("[") ? $"{owner}.{n.Name}" : "";
        var row = new InspectRow
        {
            Root = walk.Root,
            RootPath = walk.RootPath,
            Key = n.Path,
            Depth = depth,
            Name = n.Name,
            Id = n.Id,
            Target = target,
            Text = n.Text,
            Openable = n.Count > 0,
            Open = n.Count > 0 && IsOpen(n.Path),
            Cycle = n.Cycle,
            Scopable = !n.Cycle && n.Count > 0,
            Glow = flash.Track(n.Path, n.Text),
        };
        Rows.Add(row);
        if (!row.Open)
            return;
        if (n.Id != "")
        {
            AddMembers(walk, ClassOf(n.Type), n.Path, depth + 1, false);
            return;
        }
        if (n.Count <= ChunkSize)
        {
            AddRange(walk, n.Path, 0, n.Count, depth + 1, owner);
            return;
        }
        for (var at = 0; at < n.Count; at += ChunkSize)
        {
            var len = Math.Min(ChunkSize, n.Count - at);
            var key = $"{n.Path}#{at / ChunkSize}";
            var chunk = new InspectRow
            {
                Root = walk.Root,
                RootPath = walk.RootPath,
                Key = key,
                Depth = depth + 1,
                Name = $"[{at}…{at + len - 1}]",
                Text = $"{len} 個",
                Openable = true,
                Open = IsOpen(key),
            };
            Rows.Add(chunk);
            if (chunk.Open)
                AddRange(walk, n.Path, at, len, depth + 2, owner);
        }
    }

    // Lists the children of the node at path of class cls in declaration order. With methods, also lists the class's methods (with execution marks).
    // Fields whose declaration is not found follow at the end
    void AddMembers(Walk walk, string cls, string path, int depth, bool methods)
    {
        var fields = walk.Game.Inspect(path, 0, 1000);
        Dictionary<string, bool> used = [];
        foreach (var m in MembersOf(walk, cls))
        {
            var name = m.Decl.Name.Slice(cls.ByteCount() + 1);
            if (m.Decl.Kind == DeclarationKind.Method)
            {
                if (methods)
                    Rows.Add(new InspectRow
                    {
                        Root = walk.Root,
                        RootPath = walk.RootPath,
                        Key = $"{cls}.{name}()",
                        Depth = depth,
                        Name = $"{name}()",
                        Target = m.Decl.Name,
                        Method = true,
                        Glow = m.Glow,
                    });
                continue;
            }
            foreach (var f in fields)
                if (f.Name == name && !used.ContainsKey(name))
                {
                    used[name] = true;
                    AddNode(walk, f, depth, cls);
                }
        }
        foreach (var f in fields)
            if (!used.ContainsKey(f.Name))
                AddNode(walk, f, depth, cls);
    }

    // Direct declarations of class cls (methods and fields, not types), in source order.
    // Methods get their recent-execution strength
    static List<Member> MembersOf(Walk walk, string cls)
    {
        List<Member> members = [];
        if (walk.Work is not { } w || walk.Search is not { } s)
            return members;
        foreach (var path in w.Files)
        {
            var decls = s.DeclarationsIn(path);
            List<float>? known = null;
            for (var i = 0; i < decls.Count; i++)
            {
                var d = decls[i];
                if (d.Kind == DeclarationKind.Type || !d.Name.StartsWith($"{cls}."))
                    continue;
                var glows = known ?? MethodGlows(w, path, decls);
                known = glows;
                members.Add(new Member { Decl = d, Glow = glows[i] });
            }
        }
        return members;
    }

    // Recent-execution strength per declaration in path (methods only; 0 for others).
    // An executed line counts toward the nearest method before it (lines in lambdas count toward the enclosing method)
    public static List<float> MethodGlows(Workspace w, string path, List<Declaration> decls)
    {
        var ages = Lists.Repeat(TraceLog.Fade, decls.Count);
        if (w.Trace.LinesOf(path) is { } lines)
            foreach (var (line, passed) in lines.Pairs())
            {
                var at = -1;
                for (var i = 0; i < decls.Count; i++)
                    if (decls[i].Kind == DeclarationKind.Method && decls[i].Line + 1 <= line)
                        at = i;
                if (at >= 0)
                    ages[at] = Math.Min(ages[at], w.Trace.Frame - passed);
            }
        return ages.Select(age => age >= TraceLog.Fade ? 0 : TraceLog.Glow(age));
    }

    // Adds count children of path starting at offset, as table or tree lines
    void AddRange(Walk walk, string path, int offset, int count, int depth, string owner)
    {
        var children = walk.Game.Inspect(path, offset, count);
        if (!SameClass(children))
        {
            foreach (var c in children)
                AddNode(walk, c, depth, owner);
            return;
        }
        var columns = walk.Game.Inspect(children[0].Path, 0, MaxColumns).Select(f => f.Name);
        var type = ClassOf(children[0].Type);
        Rows.Add(new InspectRow { Root = walk.Root, RootPath = walk.RootPath, Key = $"{path}#columns", Depth = depth, Name = type, Cells = columns, Header = true });
        foreach (var c in children)
        {
            List<string> cells = [];
            List<float> glow = [];
            var fields = walk.Game.Inspect(c.Path, 0, MaxColumns);
            foreach (var col in columns)
            {
                var text = fields.FirstOrNull(f => f.Name == col) is { } field ? field.Text : "";
                cells.Add(text);
                glow.Add(flash.Track($"{c.Path}.{col}", text));
            }
            var row = new InspectRow
            {
                Root = walk.Root,
                RootPath = walk.RootPath,
                Key = c.Path,
                Depth = depth,
                Name = c.Name,
                Id = c.Id,
                Target = type,
                Text = c.Text,
                Openable = c.Count > 0,
                Open = c.Count > 0 && IsOpen(c.Path),
                Cycle = c.Cycle,
                Scopable = !c.Cycle && c.Count > 0,
                Cells = cells,
                CellGlow = glow,
            };
            Rows.Add(row);
            if (row.Open)
                AddMembers(walk, type, c.Path, depth + 1, false);
        }
    }

    // true for a sequence whose elements are all instances of the same class
    static bool SameClass(List<InspectNode> children) =>
        children.Count >= 2 && children.All(c => c.Id != "" && c.Type == children[0].Type && c.Name.StartsWith("["));
}

// What one Refresh reads from, and the root whose rows are being added
class Walk
{
    public required GameVersion Game;
    public Workspace? Work = null;
    public Search? Search = null;
    public required string Root;
    public required string RootPath;
}

// A direct declaration of a class and, for methods, its recent-execution strength
class Member
{
    public required Declaration Decl;
    public required float Glow;
}
