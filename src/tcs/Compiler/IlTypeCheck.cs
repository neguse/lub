using System.Collections.Generic;

namespace Tcs;

/// <summary>export した IL が IL の決まりに合うことの検査。backend は、これを通った IL だけを受け取る。
/// 値の式と local はすべて型を持つ (型を持たなくてよい式は、行き先が型を決める null の literal と、それを包む括弧だけ。local の型は宣言か初期値が持つ)。
/// 演算は、その演算が受ける型の operand を持つ。</summary>
public static class IlTypeCheck
{
    /// <summary>決まりに合わない所の説明。全部が合えば空。型の無い式があるときは、それだけを返す (operand の決まりは型を読むため)。</summary>
    public static List<string> Violations(ExportResult program)
    {
        var found = Untyped(program);
        if (found.Count > 0) return found;
        WalkProgram(program, true, found);
        return found;
    }

    /// <summary>型を持たない式と local の説明。全部が型を持てば空。</summary>
    public static List<string> Untyped(ExportResult program)
    {
        var found = new List<string>();
        WalkProgram(program, false, found);
        return found;
    }

    private static void WalkProgram(ExportResult program, bool operands, List<string> found)
    {
        var w = new IlPlaceWalk(program, operands, found);
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) WalkField(w, f, c.Name);
            foreach (var m in c.Methods) WalkMethod(w, m, c.Name);
            foreach (var ctor in c.Ctors) WalkCtor(w, ctor, c.Name, c.BaseName);
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) WalkField(w, f, s.Name);
            foreach (var f in s.StaticFields) WalkField(w, f, s.Name);
            foreach (var m in s.Methods) WalkMethod(w, m, s.Name);
            foreach (var ctor in s.Ctors) WalkCtor(w, ctor, s.Name, null);
        }
    }

    private static void WalkField(IlPlaceWalk w, ExField f, string owner)
    {
        w.Where = owner + "." + f.Name;
        w.Returns = null;
        w.Place(f.Type, f.Init, f.Init);
        w.Walk(f.Init);
    }

    private static void WalkMethod(IlPlaceWalk w, ExMethod m, string owner)
    {
        w.Where = owner + "." + m.Name;
        w.Returns = m.ReturnType;
        w.Walk(m.Body);
        w.Returns = null;
        for (int i = 0; i < m.ParameterDefaults.Count; i++)
        {
            if (i < m.ParameterTypes.Count) w.Place(m.ParameterTypes[i], m.ParameterDefaults[i], m.ParameterDefaults[i]);
            w.Walk(m.ParameterDefaults[i]);
        }
    }

    private static void WalkCtor(IlPlaceWalk w, ExCtor ctor, string owner, string? baseName)
    {
        w.Where = owner + "." + ctor.Name;
        w.Returns = null;
        w.Walk(ctor.Body);
        if (baseName != null) w.BaseArguments(baseName, ctor.BaseArgs);
        foreach (var a in ctor.BaseArgs) w.Walk(a);
        for (int i = 0; i < ctor.ParameterDefaults.Count; i++)
        {
            if (i < ctor.ParameterTypes.Count) w.Place(ctor.ParameterTypes[i], ctor.ParameterDefaults[i], ctor.ParameterDefaults[i]);
            w.Walk(ctor.ParameterDefaults[i]);
        }
    }

    // ---- Operands. A rule returns what is wrong, or null ----

    // The integer types: they all run as one integer in both backends (an enum is its value)
    private static bool IsInteger(IlType? t)
    {
        if (t == null) return false;
        return t.Kind == IlTypeKind.Int || t.Kind == IlTypeKind.Char || t.Kind == IlTypeKind.Byte || t.Kind == IlTypeKind.UInt
            || t.Kind == IlTypeKind.Short || t.Kind == IlTypeKind.Enum;
    }

    private static bool IsNumber(IlType? t) => IsInteger(t) || t != null && t.Kind == IlTypeKind.Float;

    private static bool IsBool(IlType? t) => t != null && t.Kind == IlTypeKind.Bool;

    private static string Show(IlType? t) => t == null ? "null" : t.Text;

    // ---- Places. The value that goes to a place has the type of the place: the builder puts the conversion in the IL ----

    private static bool IsNullableValue(IlType? t) => t != null && t.IsNullableValue;

    internal static string? PlaceRule(IlType? place, IlExpr? value)
    {
        if (place == null || value == null || value.Ty == null) return null;
        // A closure and a method group take the delegate type of their place
        if (value is IlClosure || value is IlMethodGroup) return null;
        if (Same(place, value.Ty)) return null;
        // A place of double is outside the subset, and the backends report it. The value of a double expression is a float
        if (place.Kind == IlTypeKind.Named && place.Text == "double" && value.Ty.Kind == IlTypeKind.Float) return null;
        // `T` goes to a `T?` place through IlNullableWrap
        if (IsNullableValue(place) && !IsNullableValue(value.Ty)) return Show(value.Ty) + " goes to a place of " + Show(place) + " without a wrap";
        // IlUpcast converts to a wider type (a box for a value), IlAs to a narrower one
        var to = WithoutAnnotation(place);
        if (to.Kind == IlTypeKind.Object || to.Kind == IlTypeKind.Interface || to.Kind == IlTypeKind.Class || to.Kind == IlTypeKind.String)
            return Show(value.Ty) + " goes to a place of " + Show(place) + " without a conversion";
        return Show(value.Ty) + " goes to a place of " + Show(place);
    }

    // `T?` of a reference type is the same type as `T`
    private static IlType WithoutAnnotation(IlType t) => t.Kind == IlTypeKind.Nullable && !t.IsNullableValue ? t.Elem : t;

    /// <summary>2 つの型が同じ型か。参照型の `?` は型を変えない。</summary>
    public static bool Same(IlType a, IlType b)
    {
        a = WithoutAnnotation(a);
        b = WithoutAnnotation(b);
        if (a.Kind != b.Kind) return false;
        // A type with parts is the same when its parts are: the display name carries the annotations of the parts
        if (a.Args.Count == 0 && a.Ret == null && b.Args.Count == 0 && b.Ret == null) return a.Text == b.Text;
        if (a.Args.Count != b.Args.Count) return false;
        for (int i = 0; i < a.Args.Count; i++)
        {
            if (!Same(a.Args[i], b.Args[i])) return false;
        }
        if (a.Ret == null || b.Ret == null) return a.Ret == null && b.Ret == null;
        return Same(a.Ret, b.Ret);
    }

    internal static string? UnaryRule(IlUn u)
    {
        var t = u.E.Ty;
        switch (u.Op)
        {
            case IlUnOp.Neg: return IsNumber(t) ? null : "negation of " + Show(t);
            case IlUnOp.Not: return IsBool(t) ? null : "logical not of " + Show(t);
            case IlUnOp.BitNot: return IsInteger(t) ? null : "bitwise not of " + Show(t);
            case IlUnOp.ToFloat: return IsInteger(t) ? null : "conversion to float of " + Show(t);
        }
        return null;
    }

    internal static string? BinaryRule(IlBin b)
    {
        var l = b.L.Ty;
        var r = b.R.Ty;
        switch (b.Op)
        {
            case IlBinOp.AddNum:
            case IlBinOp.Sub:
            case IlBinOp.Mul:
            case IlBinOp.DivNum:
            case IlBinOp.RemNum:
            case IlBinOp.Lt:
            case IlBinOp.Le:
            case IlBinOp.Gt:
            case IlBinOp.Ge:
                return IsNumber(l) && IsNumber(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not numbers (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.And:
                return IsBool(l) && IsBool(r) ? null : "operands of And are not bool (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.BitAnd:
            case IlBinOp.BitOr:
            case IlBinOp.BitXor:
            case IlBinOp.Shl:
            case IlBinOp.Shr:
                return IsInteger(l) && IsInteger(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not integers (" + Show(l) + ", " + Show(r) + ")";
        }
        // Concat, Eq, Ne and Or (also the null-coalescing operator) take more kinds of operands
        return null;
    }

    // null has no type of its own: the place it goes to gives it one
    internal static bool TakesItsTypeFromItsPlace(IlExpr e)
    {
        if (e is IlParen p) return TakesItsTypeFromItsPlace(p.E);
        return IlLiterals.IsNull(e);
    }
}

/// <summary>IL を歩いて、型の無い式 (operands が false) か、決まりに合わない演算と場所 (true) を集める。
/// 場所は、値が入る所すべて: 代入先、local、field の初期値、return、引数、省略時の値、条件式の枝、容器の literal の要素。</summary>
internal sealed class IlPlaceWalk
{
    private readonly bool _operands;
    private readonly List<string> _found;
    private readonly Dictionary<string, ExClass> _classes = new Dictionary<string, ExClass>();
    private readonly Dictionary<string, ExStruct> _structs = new Dictionary<string, ExStruct>();
    private readonly Dictionary<string, ExForeignMethod> _foreign = new Dictionary<string, ExForeignMethod>();
    public string Where = "";
    // The type a return gives its value to: of the method, of the closure, or of the IlIife. null where a return has no value
    public IlType? Returns;

    public IlPlaceWalk(ExportResult program, bool operands, List<string> found)
    {
        _operands = operands;
        _found = found;
        foreach (var c in program.Classes) _classes[c.Name] = c;
        foreach (var s in program.Structs) _structs[s.Name] = s;
        foreach (var f in program.ForeignMethods) _foreign[f.Name] = f;
    }

    public void Place(IlType? place, IlExpr? value, object? shown)
    {
        if (!_operands) return;
        string? broken = IlTypeCheck.PlaceRule(place, value);
        if (broken != null) _found.Add(Where + ": " + broken + ": " + IlNodes.Dump(shown));
    }

    public void Walk(object? node)
    {
        if (node == null) return;
        if (_operands)
        {
            string? broken = null;
            if (node is IlUn u) broken = IlTypeCheck.UnaryRule(u);
            if (node is IlBin b) broken = IlTypeCheck.BinaryRule(b);
            if (broken != null) _found.Add(Where + ": " + broken + ": " + IlNodes.Dump(node));
            Places(node);
        }
        else
        {
            if (node is IlExpr e && e.Ty == null && !IlTypeCheck.TakesItsTypeFromItsPlace(e))
                _found.Add(Where + ": " + IlNodes.Name(e) + " has no type: " + IlNodes.Dump(e));
            // A local takes its type from its declaration or from its initial value. `_` with neither is a discard
            if (node is IlLocal local && local.Type == null && (local.Init == null ? local.Name != "_" : local.Init.Ty == null))
                _found.Add(Where + ": local " + local.Name + " has no type");
        }
        // A return inside a closure or an IlIife gives its value to that one, not to the method
        var outer = Returns;
        if (node is IlClosure closure) Returns = closure.Ty != null ? closure.Ty.Ret : null;
        if (node is IlIife iife) Returns = iife.Ty;
        foreach (var child in IlNodes.Children(node)) Walk(child);
        Returns = outer;
    }

    // The places of one node
    private void Places(object node)
    {
        if (node is IlAssign a) Place(a.Target.Ty, a.Value, node);
        if (node is IlLocal declared) Place(declared.Type, declared.Init, node);
        if (node is IlReturn ret) Place(Returns, ret.Value, node);
        if (node is IlClosure closure && closure.Ty != null) Place(closure.Ty.Ret, closure.ExprBody, node);
        if (node is IlTernary ternary)
        {
            Place(ternary.Ty, ternary.T, node);
            Place(ternary.Ty, ternary.F, node);
        }
        if (node is IlTable table)
        {
            foreach (var entry in table.Entries)
            {
                if (entry.NameKey != null) continue;
                Place(table.ElementType, entry.Value, node);
                Place(table.KeyType, entry.Key, node);
            }
        }
        if (node is IlNewArray array) Place(array.ElementType, array.Default, node);
        if (node is IlDynCall dyn && dyn.Callee.Ty != null && dyn.Callee.Ty.Kind == IlTypeKind.Func) Arguments(dyn.Callee.Ty.Args, dyn.Args, 0, node);
        if (node is IlNewObj creation && _classes.ContainsKey(creation.TypeName))
        {
            var ctor = CtorOf(_classes[creation.TypeName].Ctors, creation.Ctor);
            if (ctor != null) Arguments(ctor.ParameterTypes, creation.Args, 0, node);
        }
        if (node is IlStaticCall call) StaticCall(call);
        if (node is IlInvoke invoke && invoke.Recv.Ty != null)
        {
            var method = MethodOf(Unannotated(invoke.Recv.Ty).Name, invoke.Method);
            if (method != null) Arguments(method.ParameterTypes, invoke.Args, 0, node);
        }
        if (node is IlHostCall host && _foreign.ContainsKey(host.Name))
        {
            var method = _foreign[host.Name];
            var types = new List<IlType>();
            foreach (var p in method.Parameters) if (!p.IsOut) types.Add(p.Type);
            Arguments(types, host.Args, method.Receiver != null ? 1 : 0, node);
        }
    }

    private static IlType Unannotated(IlType t) => t.Kind == IlTypeKind.Nullable && !t.IsNullableValue ? t.Elem : t;

    // Arguments after the first `skip` (a receiver) go to the parameters in order. Fewer arguments than parameters leave the rest to the defaults
    private void Arguments(List<IlType> parameters, List<IlExpr> args, int skip, object shown)
    {
        for (int i = 0; i + skip < args.Count && i < parameters.Count; i++) Place(parameters[i], args[i + skip], shown);
    }

    private void StaticCall(IlStaticCall call)
    {
        if (_structs.ContainsKey(call.Owner))
        {
            var st = _structs[call.Owner];
            var ctor = CtorOf(st.Ctors, call.Method);
            if (ctor != null)
            {
                Arguments(ctor.ParameterTypes, call.Args, 0, call);
                return;
            }
            foreach (var m in st.Methods)
            {
                // A member of a struct takes the receiver first
                if (m.Name == call.Method) Arguments(m.ParameterTypes, call.Args, m.IsStatic ? 0 : 1, call);
            }
            return;
        }
        var method = MethodOf(call.Owner, call.Method);
        if (method != null) Arguments(method.ParameterTypes, call.Args, 0, call);
    }

    public void BaseArguments(string baseName, List<IlExpr> args)
    {
        if (!_classes.ContainsKey(baseName) || _classes[baseName].Ctors.Count == 0) return;
        for (int i = 0; i < args.Count; i++)
        {
            var types = _classes[baseName].Ctors[0].ParameterTypes;
            if (i < types.Count) Place(types[i], args[i], args[i]);
        }
    }

    private static ExCtor? CtorOf(List<ExCtor> ctors, string name)
    {
        foreach (var c in ctors) if (c.Name == name) return c;
        return null;
    }

    // The method of a class or of an interface, looked up through the base classes and the inherited interfaces
    private ExMethod? MethodOf(string owner, string name)
    {
        if (!_classes.ContainsKey(owner)) return null;
        var c = _classes[owner];
        foreach (var m in c.Methods) if (m.Name == name) return m;
        if (c.BaseName != null)
        {
            var found = MethodOf(c.BaseName, name);
            if (found != null) return found;
        }
        foreach (var i in c.Interfaces)
        {
            var found = MethodOf(i, name);
            if (found != null) return found;
        }
        return null;
    }
}
