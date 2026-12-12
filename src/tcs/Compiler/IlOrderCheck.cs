using System.Collections.Generic;

namespace Tcs;

/// <summary>export した IL が operand を評価する順に依らないことの検査 (il-spec §4)。backend は node を 1 つずつ写し、operand の順のための一時の変数を作らない。
/// 1 つの node の operand のうち何かをする (program の code を走らせる、何かを書く、fault しうる) ものは高々 1 つで、そのとき他の operand は何もせず、値も変わらない。
/// 受け手の null の検査 (IlNonNull) は node 自身のもので、operand の後に来る: 検査つきの受け手を持つ呼び出しの引数は何もしない。
/// body を作る段 (Compiler/Order.cs) の出口の形を IL の上で確かめるので、bound tree を通らずに作った IL も同じ決まりに従う。</summary>
public sealed class IlOrderCheck
{
    // The instance methods of structs, as "S.M": the first argument of a call of one is the variable the struct is in, not a value
    private readonly Dictionary<string, bool> _onVariable = new Dictionary<string, bool>();
    private readonly Dictionary<string, bool> _records = new Dictionary<string, bool>();
    // The variables in scope where the walk is, in the order they are declared (those of the innermost scope last): their names, and the number of each
    // (two variables of one name are two numbers). _scopes has, for each scope that is open, how many variables were in scope where it starts
    private readonly List<string> _names = new List<string>();
    private readonly List<int> _ids = new List<int>();
    private readonly List<int> _scopes = new List<int>();
    // For each variable, by its number: how many function values deep it is declared
    private readonly List<int> _declaredAt = new List<int>();
    // The names no scope of the body declares (its parameters, `self`): the variable of one is -1 - its index here
    private List<string> _outer = new List<string>();
    // How many function values deep the walk is
    private int _depth;
    // The variables of the body being checked that a function value other than the one that declares them writes: a call can change one
    private List<int> _written = new List<int>();
    // A walk either finds _written or checks the nodes
    private bool _checking;
    // The function values the walk met
    private int _functions;
    private string _where = "";
    // The walk of one child, made once: IlNodes.Each gives it each child of a node
    private readonly System.Action<object> _walk;
    private List<string> _found = new List<string>();

    private IlOrderCheck(ExportResult program)
    {
        _walk = x => Walk(x);
        foreach (var s in program.Structs)
        {
            foreach (var m in s.Methods)
            {
                if (!m.IsStatic) _onVariable[s.Name + "." + m.Name] = true;
            }
        }
        foreach (var c in program.Classes)
        {
            if (c.IsRecord) _records[c.Name] = true;
        }
    }

    /// <summary>決まりに合わない所の説明を found に足す。</summary>
    public static void Check(ExportResult program, List<string> found)
    {
        var check = new IlOrderCheck(program);
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) check.Body(f.Init, c.Name + "." + f.Name, found);
            foreach (var m in c.Methods) check.Method(m.Body, m.ParameterDefaults, c.Name + "." + m.Name, found);
            foreach (var k in c.Ctors)
            {
                check.Method(k.Body, k.ParameterDefaults, c.Name + "." + k.Name, found);
                foreach (var a in k.BaseArgs) check.Body(a, c.Name + "." + k.Name, found);
            }
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) check.Body(f.Init, s.Name + "." + f.Name, found);
            foreach (var f in s.StaticFields) check.Body(f.Init, s.Name + "." + f.Name, found);
            foreach (var m in s.Methods) check.Method(m.Body, m.ParameterDefaults, s.Name + "." + m.Name, found);
            foreach (var k in s.Ctors) check.Method(k.Body, k.ParameterDefaults, s.Name + "." + k.Name, found);
        }
    }

    private void Method(IlBlock? body, List<IlExpr?> defaults, string where, List<string> found)
    {
        Body(body, where, found);
        foreach (var d in defaults) Body(d, where, found);
    }

    private void Body(object? body, string where, List<string> found)
    {
        if (body == null) return;
        _where = where;
        _found = found;
        _written = new List<int>();
        _outer = new List<string>();
        // Only a function value writes a variable it does not declare: a body with none has no such variable, and one walk checks it
        int before = found.Count;
        _functions = 0;
        _checking = true;
        Start(body);
        if (_functions == 0) return;
        // The body has function values: what the walk found did not know the variables they write. Find them, and check again
        while (found.Count > before) found.RemoveAt(found.Count - 1);
        _checking = false;
        Start(body);
        _checking = true;
        Start(body);
    }

    // Both walks number the variables in the order they are declared, so a variable has the same number in both
    private void Start(object body)
    {
        _names.Clear();
        _ids.Clear();
        _scopes.Clear();
        _declaredAt.Clear();
        _depth = 0;
        Enter();
        Walk(body);
    }

    private void Enter()
    {
        _scopes.Add(_names.Count);
    }

    private void Leave()
    {
        int start = _scopes[_scopes.Count - 1];
        _scopes.RemoveAt(_scopes.Count - 1);
        while (_names.Count > start)
        {
            _names.RemoveAt(_names.Count - 1);
            _ids.RemoveAt(_ids.Count - 1);
        }
    }

    private void Declare(string name)
    {
        _names.Add(name);
        _ids.Add(_declaredAt.Count);
        _declaredAt.Add(_depth);
    }

    // The variable a name is where the walk is
    private int Variable(string name)
    {
        // The last one declared is the one in sight
        for (int i = _names.Count - 1; i >= 0; i--)
        {
            if (_names[i] == name) return _ids[i];
        }
        int at = _outer.IndexOf(name);
        if (at < 0)
        {
            at = _outer.Count;
            _outer.Add(name);
        }
        return -1 - at;
    }

    // A write to a variable that a function value around the write does not declare
    private void Write(IlExpr place)
    {
        while (true)
        {
            if (place is IlParen p) place = p.E;
            else if (place is IlField f && IsStruct(f.Recv.Ty)) place = f.Recv;
            else break;
        }
        if (!(place is IlVar v)) return;
        int id = Variable(v.Name);
        // A parameter of the body is declared outside every function value
        int declaredAt = id < 0 ? 0 : _declaredAt[id];
        if (declaredAt < _depth && !_written.Contains(id)) _written.Add(id);
    }

    private void Block(IlBlock block, string? declared)
    {
        Enter();
        if (declared != null) Declare(declared);
        foreach (var s in block.Stats) Walk(s);
        Leave();
    }

    // The scopes are those of IlCaptures: a block is one, a loop declares its variable in its body, and a local is declared after its initial value
    private void Walk(object node)
    {
        // A variable and a literal have no operand, declare nothing and write nothing
        if (node is IlVar || node is IlLit) return;
        if (_checking)
        {
            string? broken = Rule(node);
            if (broken != null) _found.Add(_where + ": " + broken + ": " + IlNodes.Dump(node));
        }
        switch (node)
        {
            case IlBlock block:
                Block(block, null);
                return;
            case IlLocal local:
                if (local.Init != null) Walk(local.Init);
                Declare(local.Name);
                return;
            case IlAssign assign:
                if (!_checking) Write(assign.Target);
                break;
            case IlMultiAssign multi:
                foreach (var value in multi.Values) Walk(value);
                foreach (var target in multi.Targets)
                {
                    if (multi.Declare && target is IlVar declared) Declare(declared.Name);
                    else
                    {
                        Walk(target);
                        if (!_checking) Write(target);
                    }
                }
                return;
            case IlClosure closure:
                _functions++;
                _depth++;
                Enter();
                foreach (var p in closure.Params) Declare(p);
                if (closure.Body != null) Block(closure.Body, null);
                if (closure.ExprBody != null) Walk(closure.ExprBody);
                Leave();
                _depth--;
                return;
            case IlNumericFor loop:
                Walk(loop.Start);
                Walk(loop.Limit);
                Block(loop.Body, loop.Var);
                return;
            case IlForeachList each:
                Walk(each.Coll);
                Block(each.Body, each.Var);
                return;
            case IlForeachDict each:
                Walk(each.Coll);
                Block(each.Body, each.Var);
                return;
            case IlForeachRunes each:
                Walk(each.Str);
                Block(each.Body, each.Var);
                return;
            case IlIife iife:
                Enter();
                foreach (var s in iife.Stats) Walk(s);
                Leave();
                return;
        }
        IlNodes.Each(node, _walk);
    }

    /// <summary>node が決まりに合わない所の説明。合えば null。</summary>
    public string? Rule(object node)
    {
        var ops = Operands(node);
        if (ops == null) return null;
        int acting = 0;
        foreach (var x in ops)
        {
            if (Acts(x)) acting++;
        }
        // With no operand that acts, the node has nothing more to hold: whether the others change is not asked
        if (acting == 0) return null;
        int changing = 0;
        foreach (var x in ops)
        {
            if (!Acts(x) && !IsFixed(x)) changing++;
        }
        if (acting + changing > 1) return "operands depend on the order they are evaluated in";
        // The check of a receiver is the node's own and comes after the arguments: none of them acts
        List<IlExpr>? after = null;
        if (node is IlInvoke invoke && invoke.Recv is IlNonNull) after = invoke.Args;
        if (node is IlDynCall dyn && dyn.Callee is IlNonNull) after = dyn.Args;
        if (after != null)
        {
            foreach (var a in after)
            {
                if (Acts(a)) return "an argument acts before the check of the receiver";
            }
        }
        return null;
    }

    // The operands of a node that are evaluated one after another, whatever their values (null for a node with one operand or none, and for a node that
    // evaluates an operand only when it needs it: `&&`, `||`, `??`, a conditional, the default of a `T?`). An operand that is a place gives the operands that find the place
    private List<IlExpr>? Operands(object node)
    {
        // The list is made only for a node that has operands to give: most nodes have none
        List<IlExpr> r;
        switch (node)
        {
            case IlBin bin:
                if (bin.Op == IlBinOp.And || bin.Op == IlBinOp.Or || bin.Op == IlBinOp.Coalesce) return null;
                r = new List<IlExpr>();
                r.Add(bin.L);
                r.Add(bin.R);
                return r;
            case IlLiftedBin lifted:
                r = new List<IlExpr>();
                r.Add(lifted.L);
                r.Add(lifted.R);
                return r;
            case IlIndex index:
                r = new List<IlExpr>();
                r.Add(index.Recv);
                r.Add(index.Idx);
                return r;
            case IlCall call:
                // A built-in method called on a variable of a value type reads the variable when it is called (il-spec §10)
                return call.Callee == "Math.CompareTo" ? OnVariable(call.Args) : call.Args;
            case IlStaticCall stat:
                return _onVariable.ContainsKey(stat.Owner + "." + stat.Method) ? OnVariable(stat.Args) : stat.Args;
            case IlHostCall host: return host.Args;
            case IlNewObj made: return made.Args;
            case IlInvoke invoke:
                r = new List<IlExpr>();
                r.Add(Unchecked(invoke.Recv));
                foreach (var a in invoke.Args) r.Add(a);
                return r;
            case IlDynCall dyn:
                r = new List<IlExpr>();
                r.Add(Unchecked(dyn.Callee));
                foreach (var a in dyn.Args) r.Add(a);
                return r;
            case IlTable table:
                r = new List<IlExpr>();
                foreach (var entry in table.Entries)
                {
                    if (entry.Key != null) r.Add(entry.Key);
                    r.Add(entry.Value);
                }
                return r;
            case IlWith with:
                r = new List<IlExpr>();
                r.Add(Unchecked(with.Src));
                foreach (var o in with.Overrides) r.Add(o.Value);
                return r;
            case IlAssign assign:
                r = new List<IlExpr>();
                PlaceOperands(assign.Target, r);
                r.Add(assign.Value);
                return r;
        }
        return null;
    }

    // The arguments of a call on a variable: the operands that find the variable, then the other arguments
    private List<IlExpr> OnVariable(List<IlExpr> args)
    {
        if (args.Count == 0 || !IsVariable(args[0])) return args;
        var r = new List<IlExpr>();
        PlaceOperands(args[0], r);
        for (int i = 1; i < args.Count; i++) r.Add(args[i]);
        return r;
    }

    private static IlExpr Unchecked(IlExpr recv)
    {
        return recv is IlNonNull check ? check.E : recv;
    }

    // Whether e is a variable (il-spec §10): a local, a static field, a field of an object, an element of an array, and a field of a struct that is in one
    private static bool IsVariable(IlExpr e)
    {
        if (e is IlParen p) return IsVariable(p.E);
        if (e is IlVar || e is IlStaticField) return true;
        if (e is IlIndex index) return index.PlusOne && index.Recv.Ty != null && Plain(index.Recv.Ty).Kind == IlTypeKind.Array;
        if (e is IlField field) return !IsStruct(field.Recv.Ty) || IsVariable(field.Recv);
        return false;
    }

    // The values that find a place: the object a field is in (its check is the place's own), the collection and the index of an element
    private static void PlaceOperands(IlExpr place, List<IlExpr> r)
    {
        if (place is IlParen p) PlaceOperands(p.E, r);
        else if (place is IlIndex index)
        {
            r.Add(index.Recv);
            r.Add(index.Idx);
        }
        else if (place is IlField field)
        {
            if (IsStruct(field.Recv.Ty) && IsVariable(field.Recv)) PlaceOperands(field.Recv, r);
            else r.Add(Unchecked(field.Recv));
        }
    }

    private static IlType Plain(IlType t) => t.IsAnnotation ? t.Elem : t;

    private static bool IsStruct(IlType? t)
    {
        return t != null && (t.Kind == IlTypeKind.Struct || t.Kind == IlTypeKind.KeyValuePair);
    }

    /// <summary>e が何かをするか: program の code を走らせる、何かを書く、fault しうる。</summary>
    public static bool Acts(IlExpr e)
    {
        switch (e)
        {
            case IlLit:
            case IlVar:
                return false;
            // The nodes a body is mostly made of, read without a list of their children. A field read and an operator do nothing themselves
            case IlField field: return Acts(field.Recv);
            case IlBin bin: return Acts(bin.L) || Acts(bin.R);
            case IlClosure:
            case IlMethodGroup:
            case IlStructDescriptor:
                return false;
            // A null reference, a null collection, an index out of range, a key that is not there
            case IlNonNull:
            case IlIndex:
            case IlLen:
            case IlNullableValue:
            case IlCast:
            // A call runs code, and a static field read may run the initializers of its type
            case IlInvoke:
            case IlDynCall:
            case IlHostCall:
            case IlHostValue:
            case IlStaticField:
            // Each evaluation makes another object, and a constructor runs
            case IlNewArray:
            case IlNewQueue:
            case IlNewHashSet:
            case IlWith:
            case IlIife:
                return true;
            // The zero value of a struct is a value
            case IlNewObj made:
                return !(made.Ctor == "new" && IsStruct(made.Ty));
            // The equality of two structs compares their fields
            case IlStaticCall stat:
                if (stat.Method != "op_Equality") return true;
                break;
            case IlCall call:
                if (!IsQuiet(call.Callee)) return true;
                break;
            // A tuple is a value; a collection and an object of the host are made
            case IlTable table:
                if (table.ElementType != null || table.KeyType != null || table.ObjectType != null) return true;
                break;
            case IlLiftedBin lifted:
                if (lifted.Op == IlLiftedOp.DivInt || lifted.Op == IlLiftedOp.RemInt) return true;
                break;
        }
        foreach (var x in IlTyped.Children(e))
        {
            if (Acts(x)) return true;
        }
        return false;
    }

    // The built-in calls that only make a value from their arguments: the text of a value, a comparison of references, what a type argument gives
    private static bool IsQuiet(string callee)
    {
        switch (callee)
        {
            case "__tcs_str":
            case "__tcs_fstr":
            case "__tcs_bstr":
            case "__tcs_cstr":
            case "__tcs_nstr":
            case "__tcs_tstr":
            case "__tcs_fmod":
            case "__tcs_refeq":
            case "__tcs_dv":
            case "__tcs_tc":
            case "__tcs_etd":
            case "String.FormatEnum":
            case "String.FormatFloat":
            case "String.FormatInt":
            case "String.Align":
            case "Char.ConvertFromUtf32":
            case "TinySystem.Utf8.Default":
                return true;
        }
        return false;
    }

    /// <summary>e の値が、同じ node のほかの operand が何をしても変わらず、e 自身は何もしないか。</summary>
    public bool IsFixed(IlExpr e)
    {
        switch (e)
        {
            case IlLit:
            case IlClosure:
            case IlMethodGroup:
            case IlStructDescriptor:
                return true;
            case IlVar v: return _written.Count == 0 || !_written.Contains(Variable(v.Name));
            // A field of a struct is part of the value of the struct; a field of an object is a variable anything can write
            case IlField field: return IsStruct(field.Recv.Ty) && IsFixed(field.Recv);
            // == on two records of the same type reads their fields
            case IlBin bin:
                if ((bin.Op == IlBinOp.Eq || bin.Op == IlBinOp.Ne) && IsRecord(bin.L.Ty) && IsRecord(bin.R.Ty)) return false;
                break;
        }
        if (Acts(e)) return false;
        foreach (var x in IlTyped.Children(e))
        {
            if (!IsFixed(x)) return false;
        }
        return true;
    }

    private bool IsRecord(IlType? t)
    {
        return t != null && Plain(t).Kind == IlTypeKind.Class && _records.ContainsKey(Plain(t).Name);
    }
}
