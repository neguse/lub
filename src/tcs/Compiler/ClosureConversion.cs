using System.Collections.Generic;

namespace Tcs;

// One function of the stage Lifted: the body itself, or a function value lifted out of it. What a lowering pass gives that is not a tree.
public sealed class LoweredFunction
{
    // The function value it is lifted from (null: the body itself), and the function type of that value
    public readonly LambdaSym? Lambda;
    public readonly TypeSym? Type;
    // The parameters a function value has, and those the body reads
    public readonly List<LocalSym> Params;
    // The cells it captures from the functions around it, in the order it first uses them: its closure (BoundMakeClosure) passes them in this order
    public readonly List<LocalSym> Captures;
    public readonly BoundBlock Body;
    // The number the next function value made for this function takes (IlGen makes some): after those written in it
    public readonly int NextLambda;

    public LoweredFunction(LambdaSym? lambda, TypeSym? type, List<LocalSym> parameters, List<LocalSym> captures, BoundBlock body, int nextLambda)
    {
        Lambda = lambda;
        Type = type;
        Params = parameters;
        Captures = captures;
        Body = body;
        NextLambda = nextLambda;
    }
}

// Closure conversion: the pass that gives the tree of the stage Lifted. Each function value (BoundLambda) becomes a function of its own, and the value a closure
// of it (BoundMakeClosure) over the cells it captures.
//   - A local that a function value other than the one that declares it uses (LocalSym.Captured) is a cell: its declaration makes a new cell (BoundCellDecl),
//     and every read and write of it goes through the cell (CellPlace). A captured parameter is copied into a new cell where its function starts, and is used
//     through that cell everywhere.
//   - `this` of a class read inside a function value is read from a cell the body makes where it starts: the body itself keeps reading its parameter.
//   - A lifted function lists the cells it captures in the order it first uses them, the cells a function value inside it captures among them.
// Because desugar declares a foreach variable inside the loop, each iteration makes a cell of its own; a for variable is declared once, so every iteration shares it.
// The pass reads only the facts of the locals the binder wrote (Captured, IsParam), and walks only a body that has a function value.
public sealed class ClosureConversion : BoundRewriter
{
    // A function being converted
    private sealed class Frame
    {
        public readonly LambdaSym? Lambda;
        // The locals it declares: its parameters, their cells, its locals
        public readonly HashSet<LocalSym> Own = new HashSet<LocalSym>();
        // The parameters it has, and the cell of each that a function value captures
        public readonly List<LocalSym> Parameters = new List<LocalSym>();
        public readonly Dictionary<LocalSym, LocalSym> Cells = new Dictionary<LocalSym, LocalSym>();
        // What it runs first: the cells of its captured parameters (and of `this`)
        public readonly List<BoundStat> Entry = new List<BoundStat>();
        public readonly List<LocalSym> Captures = new List<LocalSym>();
        public int NextLambda;

        public Frame(LambdaSym? lambda)
        {
            Lambda = lambda;
        }
    }

    // The functions lifted so far, innermost first
    private readonly List<LoweredFunction> _lifted = new List<LoweredFunction>();
    // The functions being converted, the body first and the innermost last
    private readonly List<Frame> _frames = new List<Frame>();
    private Frame _frame;
    // The cell `this` is read from inside function values (null until one reads it), made by the body where it starts
    private LocalSym? _thisCell;

    private ClosureConversion()
    {
        _frame = new Frame(null);
        _frames.Add(_frame);
    }

    /// <summary>body (stage Explicit) の関数を、本体と、持ち上げた関数値 (内側のものが先) の列にする。先頭が本体。関数値の無い body は、歩かずにそのまま 1 つの関数である。</summary>
    public static List<LoweredFunction> Convert(BoundBlock body, bool hasLambdas)
    {
        var result = new List<LoweredFunction>();
        if (!hasLambdas)
        {
            result.Add(new LoweredFunction(null, null, new List<LocalSym>(), new List<LocalSym>(), body, 0));
            return result;
        }
        var pass = new ClosureConversion();
        var converted = pass.Block(body);
        if (pass._thisCell != null)
        {
            var cell = pass._thisCell;
            pass._frame.Entry.Insert(0, new BoundCellDecl(cell, new ThisValue(cell.Type, BoundPos.None), cell.Type, BoundPos.None));
        }
        result.Add(pass.Finish(pass._frame, null, converted));
        foreach (var f in pass._lifted) result.Add(f);
        return result;
    }

    private LoweredFunction Finish(Frame frame, TypeSym? type, BoundBlock body)
    {
        if (frame.Entry.Count > 0)
        {
            var stats = new List<BoundStat>(frame.Entry);
            foreach (var s in body.Stats) stats.Add(s);
            body = new BoundBlock(stats);
        }
        return new LoweredFunction(frame.Lambda, type, frame.Parameters, frame.Captures, body, frame.NextLambda);
    }

    // A captured parameter of the frame: a new cell, which takes the value of the parameter where the function starts.
    // It has the name of the parameter, which every later use names: the parameter is read only by the declaration of its cell
    private static LocalSym ParamCell(Frame frame, LocalSym p, int pos)
    {
        var cell = new LocalSym(p.Name, p.Type);
        cell.IlName = p.IlName;
        frame.Own.Add(cell);
        frame.Cells[p] = cell;
        frame.Entry.Add(new BoundCellDecl(cell, new LocalPlace(p, p.Type, pos), p.Type, pos));
        return cell;
    }

    // A use of the cell in the function being converted: one it does not declare, it captures
    private void Use(LocalSym cell)
    {
        if (!_frame.Own.Contains(cell) && !_frame.Captures.Contains(cell)) _frame.Captures.Add(cell);
    }

    // The cell a local is used through in the function being converted (null: the local is not captured)
    private LocalSym? CellOf(LocalSym local, int pos)
    {
        LocalSym? cell;
        for (int i = _frames.Count - 1; i >= 0; i--)
        {
            if (_frames[i].Cells.TryGetValue(local, out cell)) return cell;
        }
        if (!local.Captured) return null;
        // A parameter no function value declares is one of the body: the body makes its cell where it starts
        if (local.IsParam)
        {
            var body = _frames[0];
            if (!body.Own.Contains(local))
            {
                body.Own.Add(local);
                body.Parameters.Add(local);
            }
            return ParamCell(body, local, pos);
        }
        return local;
    }

    public BoundBlock Block(BoundBlock block) => BoundRewrite.Block(block, this);

    public BoundPattern Pattern(BoundPattern p) => BoundRewrite.Pattern(p, this);

    public BoundStat Stat(BoundStat s)
    {
        if (s is BoundLocalDecl decl)
        {
            var init = decl.Init != null ? Expr(decl.Init) : null;
            _frame.Own.Add(decl.Local);
            if (decl.Local.Captured) return new BoundCellDecl(decl.Local, init, decl.DeclaredType, decl.Pos);
            return init == decl.Init ? decl : decl with { Init = init };
        }
        return BoundRewrite.Stat(s, this);
    }

    public Place Place(Place p)
    {
        if (p is LocalPlace local) return Local(local);
        return BoundRewrite.Place(p, this);
    }

    public BoundExpr Expr(BoundExpr e)
    {
        if (e is LocalPlace local) return Local(local);
        if (e is ThisValue me && _frame.Lambda != null)
        {
            if (_thisCell == null)
            {
                _thisCell = new LocalSym("this", me.Type);
                _thisCell.IlName = Names.ThisCell;
                _frames[0].Own.Add(_thisCell);
            }
            Use(_thisCell);
            return new CellPlace(_thisCell, me.Type, me.Pos);
        }
        if (e is BoundLambda function) return Lifted(function);
        return BoundRewrite.Expr(e, this);
    }

    private Place Local(LocalPlace local)
    {
        var cell = CellOf(local.Local, local.Pos);
        if (cell == null)
        {
            // A parameter of the body that no function value captures
            if (local.Local.IsParam && _frames.Count == 1 && _frame.Own.Add(local.Local)) _frame.Parameters.Add(local.Local);
            return local;
        }
        Use(cell);
        return new CellPlace(cell, local.Type, local.Pos);
    }

    // A function value: lifted, and made here over the cells it captures, which are used here
    private BoundExpr Lifted(BoundLambda function)
    {
        if (function.Lambda.Ordinal >= _frame.NextLambda) _frame.NextLambda = function.Lambda.Ordinal + 1;
        var frame = new Frame(function.Lambda);
        foreach (var p in function.Params)
        {
            frame.Own.Add(p);
            frame.Parameters.Add(p);
            if (p.Captured) ParamCell(frame, p, function.Pos);
        }
        var outer = _frame;
        _frames.Add(frame);
        _frame = frame;
        var body = Block(function.Body);
        _frames.RemoveAt(_frames.Count - 1);
        _frame = outer;
        _lifted.Add(Finish(frame, function.Type, body));
        foreach (var cell in frame.Captures) Use(cell);
        return new BoundMakeClosure(function.Lambda, frame.Captures, function.Type, function.Pos);
    }

    /// <summary>stage Lifted の出口の形を確かめる: 関数値が残らず、どの LocalPlace と CellPlace も自分の関数の local (parameter、宣言、capture) を指し、
    /// どの BoundMakeClosure も出力の関数を指して、その関数の capture を渡す。満たせば ""。</summary>
    public static string Violation(List<LoweredFunction> functions)
    {
        var byLambda = new Dictionary<LambdaSym, LoweredFunction>();
        foreach (var f in functions)
        {
            if (f.Lambda == null) continue;
            if (byLambda.ContainsKey(f.Lambda)) return "closure conversion: a function value is lifted twice";
            byLambda[f.Lambda] = f;
        }
        foreach (var f in functions)
        {
            var check = new LiftedCheck(byLambda, f);
            check.Node(f.Body);
            if (check.Found != "") return "closure conversion: " + check.Found;
        }
        return "";
    }

    private sealed class LiftedCheck
    {
        private readonly Dictionary<LambdaSym, LoweredFunction> _byLambda;
        private readonly HashSet<LocalSym> _known = new HashSet<LocalSym>();
        private readonly System.Action<object> _walk;
        public string Found = "";

        public LiftedCheck(Dictionary<LambdaSym, LoweredFunction> byLambda, LoweredFunction f)
        {
            _byLambda = byLambda;
            foreach (var p in f.Params) _known.Add(p);
            foreach (var c in f.Captures) _known.Add(c);
            _walk = x => Node(x);
        }

        public void Node(object node)
        {
            if (Found != "") return;
            if (node is BoundLocalDecl decl) _known.Add(decl.Local);
            else if (node is BoundCellDecl cellDecl) _known.Add(cellDecl.Local);
            else if (node is BoundLambda) Found = "a function value is left in a function";
            else if (node is LocalPlace local && !_known.Contains(local.Local)) Found = local.Local.IlName + " is not a local of its function";
            else if (node is CellPlace cell && !_known.Contains(cell.Local)) Found = "the cell " + cell.Local.IlName + " is not one of its function";
            else if (node is BoundMakeClosure make)
            {
                LoweredFunction? target;
                if (!_byLambda.TryGetValue(make.Lambda, out target)) Found = "a closure of a function that is not lifted";
                else if (make.Cells != target.Captures) Found = "a closure does not pass the captures of its function";
            }
            BoundNodes.Each(node, _walk);
        }
    }
}
