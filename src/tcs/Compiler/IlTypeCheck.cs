using System.Collections.Generic;

namespace Tcs;

/// <summary>export した IL が IL の決まりに合うことの検査。backend は、これを通った IL だけを受け取る。
/// 値の式と local はすべて型を持つ (型を持たなくてよい式は、行き先が型を決める null の literal と、それを包む括弧だけ。local の型は宣言か初期値が持つ)。
/// 演算は、その演算が受ける型の operand を持つ。operand を評価する順に依らないことは IlOrderCheck が確かめる。</summary>
public static class IlTypeCheck
{
    /// <summary>決まりに合わない所の説明。全部が合えば空。型の無い式があるときは、それだけを返す (operand の決まりは型を読むため)。</summary>
    public static List<string> Violations(ExportResult program)
    {
        var found = Untyped(program);
        if (found.Count > 0) return found;
        WalkProgram(program, true, found);
        IlOrderCheck.Check(program, found);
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
        // The initial value is what the body of the field returns
        w.Where = owner + "." + f.Name;
        w.Returns = f.Type;
        w.Walk(f.Init);
        w.Returns = null;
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

    private static bool IsInteger(IlType? t) => t != null && t.IsInteger;

    private static bool IsNumber(IlType? t) => IsInteger(t) || t != null && t.Kind == IlTypeKind.Float;

    private static bool IsFloat(IlType? t) => t != null && t.Kind == IlTypeKind.Float;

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
        // `T` goes to a `T?` place through IlNullableWrap
        if (IsNullableValue(place) && !IsNullableValue(value.Ty)) return Show(value.Ty) + " goes to a place of " + Show(place) + " without a wrap";
        // IlUpcast converts to a wider type (a box for a value), IlAs to a narrower one
        var to = WithoutAnnotation(place);
        if (to.Kind == IlTypeKind.Object || to.Kind == IlTypeKind.Interface || to.Kind == IlTypeKind.HostInterface || to.Kind == IlTypeKind.Class || to.Kind == IlTypeKind.String)
            return Show(value.Ty) + " goes to a place of " + Show(place) + " without a conversion";
        return Show(value.Ty) + " goes to a place of " + Show(place);
    }

    // ---- Where a null is looked for ----
    // A place or a call that follows a reference takes its receiver through IlNonNull, where the order pass (Compiler/Order.cs) put it, unless the receiver cannot be null.
    // No backend looks for the null itself

    // Whether the receiver e of a field needs a check before it is followed: a reference (a class) that is not an expression known to be never null
    private static bool NeedsCheck(IlExpr e)
    {
        return FollowsReference(e.Ty) && !CannotBeNull(e);
    }

    /// <summary>呼び出しの受け手 (IlInvoke の Recv、IlDynCall の Callee) と、組み込みが呼ぶ関数の値 e に検査が要るか。どれも参照である。</summary>
    public static bool CallNeedsCheck(IlExpr e)
    {
        return !CannotBeNull(e);
    }

    // A value whose fields are behind a reference
    private static bool FollowsReference(IlType? t)
    {
        if (t == null) return false;
        if (t.Kind == IlTypeKind.Nullable && !t.IsNullableValue) t = t.Elem;
        return t.Kind == IlTypeKind.Class;
    }

    // An expression whose value is never null: a checked one, a new object, a function made here, and the receiver of the running method
    private static bool CannotBeNull(IlExpr e)
    {
        if (e is IlNonNull || e is IlNewObj || e is IlClosure || e is IlMethodGroup) return true;
        if (e is IlVar v) return v.Name == Names.This;
        return false;
    }

    // The operands the other nodes take
    internal static string? NodeRule(object node)
    {
        switch (node)
        {
            case IlCall call: return BuiltinRule(call);
            case IlField field: return NeedsCheck(field.Recv) ? "field " + field.Field.Name + " of " + Show(field.Recv.Ty) + " that is not checked for null" : null;
            case IlNonNull check: return IsReference(check.E) ? null : "IlNonNull of " + Show(check.E.Ty);
            case IlLiftedBin lifted: return NullableOperand(lifted.L) && NullableOperand(lifted.R) ? LiftedBinaryRule(lifted) : "operands of a lifted operation are not T?";
            case IlLiftedUn lifted: return NullableOperand(lifted.E) ? LiftedUnaryRule(lifted) : "operand of a lifted operation is not T?";
            case IlNullableHasValue has: return NullableOperand(has.E) ? null : "operand of IlNullableHasValue is not T?";
            case IlNullableValue value: return NullableOperand(value.E) ? null : "operand of IlNullableValue is not T?";
            case IlNullableGetOrDefault get: return NullableOperand(get.E) ? null : "operand of IlNullableGetOrDefault is not T?";
            case IlTernary ternary: return IsBool(ternary.Cond.Ty) ? null : "condition is " + Show(ternary.Cond.Ty);
            case IlWhile loop: return IsBool(loop.Cond.Ty) ? null : "condition is " + Show(loop.Cond.Ty);
            case IlIf branch:
                foreach (var arm in branch.Arms)
                {
                    if (!IsBool(arm.Cond.Ty)) return "condition is " + Show(arm.Cond.Ty);
                }
                return null;
            case IlNumericFor counted: return IsInteger(counted.Start.Ty) && IsInteger(counted.Limit.Ty) ? null : "bounds of IlNumericFor are not integers (" + Show(counted.Start.Ty) + ", " + Show(counted.Limit.Ty) + ")";
            case IlIndex index: return IndexRule(index);
            case IlLen len: return IsSequence(len.E.Ty) || IsKind(len.E.Ty, IlTypeKind.String) ? null : "length of " + Show(len.E.Ty);
            case IlForeachList each: return IsSequence(each.Coll.Ty) || IsKind(each.Coll.Ty, IlTypeKind.HashSet) || IsKind(each.Coll.Ty, IlTypeKind.Queue) ? null : "IlForeachList over " + Show(each.Coll.Ty);
            case IlForeachDict each: return IsKind(each.Coll.Ty, IlTypeKind.Dict) ? null : "IlForeachDict over " + Show(each.Coll.Ty);
            case IlForeachRunes each: return IsKind(each.Str.Ty, IlTypeKind.String) ? null : "IlForeachRunes over " + Show(each.Str.Ty);
            case IlIsType test:
                if (!IsReference(test.E)) return "IlIsType of " + Show(test.E.Ty);
                return IsKind(test.Target, IlTypeKind.Class) || IsKind(test.Target, IlTypeKind.Interface) || IsKind(test.Target, IlTypeKind.HostInterface) || test.Target.IsTypedCollection
                    ? null : "IlIsType as " + Show(test.Target);
            case IlCast cast: return IsReference(cast.E) ? null : "IlCast of " + Show(cast.E.Ty);
            case IlAs narrowed: return IsReference(narrowed.E) ? null : "IlAs of " + Show(narrowed.E.Ty);
            case IlRefCast cast: return IsReference(cast.Value) ? null : "IlRefCast of " + Show(cast.Value.Ty);
            case IlNumericConvert convert:
                var from = convert.Value.Ty;
                if (from != null && from.IsNullableValue) from = from.Elem;
                return IsNumber(from) || IsKind(from, IlTypeKind.Object) ? null : "IlNumericConvert of " + Show(convert.Value.Ty);
            case IlDynCall dyn:
                if (!IsKind(dyn.Callee.Ty, IlTypeKind.Func)) return "call of " + Show(dyn.Callee.Ty);
                return CallNeedsCheck(dyn.Callee) ? "call of a " + Show(dyn.Callee.Ty) + " that is not checked for null" : null;
            case IlInvoke invoke: return CallNeedsCheck(invoke.Recv) ? "call of " + invoke.Method.Name + " on a " + Show(invoke.Recv.Ty) + " that is not checked for null" : null;
            case IlWith with:
                if (!IsKind(with.Src.Ty, IlTypeKind.Class) && !IsKind(with.Src.Ty, IlTypeKind.Struct)) return "with of " + Show(with.Src.Ty);
                return NeedsCheck(with.Src) ? "with of a " + Show(with.Src.Ty) + " that is not checked for null" : null;
            case IlNullableWrap wrap: return IsValue(wrap.Type) ? null : "IlNullableWrap of " + Show(wrap.Type);
            case IlStructCopy copy:
                if (copy.E.Ty == null) return "copy of null";
                var copied = copy.Nullable && copy.E.Ty.IsNullableValue ? copy.E.Ty.Elem : copy.E.Ty;
                return copied.Kind == IlTypeKind.Struct ? null : "copy of " + Show(copy.E.Ty);
        }
        return null;
    }

    // A value type: what a `T?` holds with a flag, and what is not a reference
    internal static bool IsValue(IlType t)
    {
        return IsNumber(t) || t.Kind == IlTypeKind.Bool || t.Kind == IlTypeKind.Struct || t.Kind == IlTypeKind.Utf8Bytes
            || t.Kind == IlTypeKind.KeyValuePair || t.IsNullableValue;
    }

    // A reference, or the null literal
    private static bool IsReference(IlExpr e) => e.Ty == null ? TakesItsTypeFromItsPlace(e) : !IsValue(e.Ty) && e.Ty.Kind != IlTypeKind.Void;

    private static bool IsKind(IlType? t, IlTypeKind kind) => t != null && WithoutAnnotation(t).Kind == kind;

    // What an element is read from by position
    private static bool IsSequence(IlType? t)
    {
        return IsKind(t, IlTypeKind.List) || IsKind(t, IlTypeKind.Array) || IsKind(t, IlTypeKind.DictKeys) || IsKind(t, IlTypeKind.DictValues);
    }

    private static IlType? Inner(IlExpr e) => e.Ty != null && e.Ty.IsNullableValue ? e.Ty.Elem : null;

    private static string? LiftedUnaryRule(IlLiftedUn lifted)
    {
        var inner = Inner(lifted.E);
        bool fits = lifted.Op == IlUnOp.Not ? IsBool(inner) : lifted.Op == IlUnOp.BitNot ? IsInteger(inner) : IsNumber(inner);
        return fits ? null : "lifted " + IlNodes.IlUnOpName(lifted.Op) + " of " + Show(lifted.E.Ty);
    }

    private static string? LiftedBinaryRule(IlLiftedBin lifted)
    {
        if (lifted.Op != IlLiftedOp.And && lifted.Op != IlLiftedOp.Or) return null;
        bool left = lifted.L.Ty == null || IsBool(Inner(lifted.L));
        bool right = lifted.R.Ty == null || IsBool(Inner(lifted.R));
        return left && right ? null : "operands of lifted " + IlNodes.IlLiftedOpName(lifted.Op) + " are not bool? (" + Show(lifted.L.Ty) + ", " + Show(lifted.R.Ty) + ")";
    }

    private static string? IndexRule(IlIndex index)
    {
        var recv = index.Recv.Ty;
        if (recv == null) return "index of null";
        recv = WithoutAnnotation(recv);
        if (recv.Kind == IlTypeKind.Dict) return PlaceRule(recv.Args[0], index.Idx);
        if (IsSequence(recv) || recv.Kind == IlTypeKind.String || recv.Kind == IlTypeKind.Utf8Bytes) return IsInteger(index.Idx.Ty) ? null : "index is " + Show(index.Idx.Ty);
        return "index of " + Show(recv);
    }

    // An operand of a nullable operation is a `T?` of a value type, or the null literal
    internal static bool NullableOperand(IlExpr e) => e.Ty == null ? TakesItsTypeFromItsPlace(e) : e.Ty.IsNullableValue;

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
                // Both are integers or both are floats: an int that meets a float is converted in the IL
                return IsInteger(l) && IsInteger(r) || IsFloat(l) && IsFloat(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not two integers or two floats (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.And:
            case IlBinOp.Or:
                return IsBool(l) && IsBool(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not bool (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.Concat:
                return IsKind(l, IlTypeKind.String) && IsKind(r, IlTypeKind.String) ? null : "operands of Concat are not strings (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.Eq:
            case IlBinOp.Ne:
            case IlBinOp.Coalesce:
                // null takes the type of the other side. The integer types are one integer
                if (l == null || r == null) return TakesItsTypeFromItsPlace(l == null ? b.L : b.R) ? null : "operand of " + IlNodes.IlBinOpName(b.Op) + " has no type";
                if (b.Op == IlBinOp.Coalesce && (l.IsNullableValue || IsNumber(l) || IsBool(l))) return "left of Coalesce is " + Show(l);
                return Same(l, r) || b.Op != IlBinOp.Coalesce && IsInteger(l) && IsInteger(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are of two types (" + Show(l) + ", " + Show(r) + ")";
            case IlBinOp.BitAnd:
            case IlBinOp.BitOr:
            case IlBinOp.BitXor:
            case IlBinOp.Shl:
            case IlBinOp.Shr:
                return IsInteger(l) && IsInteger(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not integers (" + Show(l) + ", " + Show(r) + ")";
        }
        return null;
    }

    // null has no type of its own: the place it goes to gives it one
    internal static bool TakesItsTypeFromItsPlace(IlExpr e)
    {
        return IlLiterals.IsNull(e);
    }

    // ---- Built-in operations: the arguments of a call are the ones its row of BuiltinTable takes ----

    /// <summary>組み込みの操作の呼び出しが、その行の引数の種類に合わない所の説明。合えば null。</summary>
    public static string? BuiltinRule(IlCall call)
    {
        var row = BuiltinTable.Row(call.Op);
        int n = row.Params.Length;
        if (row.Rest ? call.Args.Count < n - 1 : call.Args.Count != n) return row.Name + " takes (" + Shape(row) + "), given " + call.Args.Count + " arguments";
        for (int i = 0; i < call.Args.Count; i++)
        {
            var kind = row.Params[i < n ? i : n - 1];
            if (!Takes(kind, call.Args, i))
            {
                var given = call.Args[i].Ty;
                return "argument " + i + " of " + row.Name + " is " + (given == null ? "null" : given.Text) + ", not " + BuiltinTable.ParamName(kind);
            }
        }
        return null;
    }

    // The kinds of the arguments of a row, as written in the table
    private static string Shape(BuiltinRow row)
    {
        var words = new List<string>();
        for (int i = 0; i < row.Params.Length; i++)
        {
            if (row.Rest && i == row.Params.Length - 1) words.Add("...");
            words.Add(BuiltinTable.ParamName(row.Params[i]));
        }
        return string.Join(" ", words);
    }

    private static bool Takes(BuiltinParam kind, List<IlExpr> args, int at)
    {
        var arg = args[at];
        switch (kind)
        {
            case BuiltinParam.Any: return true;
            case BuiltinParam.IntLit: return arg is IlLit number && number.Kind == IlLitKind.Int;
            case BuiltinParam.StringLit: return arg is IlLit text && text.Kind == IlLitKind.String;
            // A function or a Random a built-in calls is checked for null where it is given
            case BuiltinParam.Fn: return !CallNeedsCheck(arg) && (arg.Ty == null || Plain(arg.Ty).Kind == IlTypeKind.Func);
            case BuiltinParam.Random: return !CallNeedsCheck(arg) && arg.Ty != null && Plain(arg.Ty).Kind == IlTypeKind.Random;
            case BuiltinParam.Elem: return Part(args, 0, arg);
            case BuiltinParam.Key: return Part(args, 0, arg);
            case BuiltinParam.Value: return Part(args, 1, arg);
            case BuiltinParam.IntOrString: return TakesOne(BuiltinParam.Int, arg) || TakesOne(BuiltinParam.String, arg);
            case BuiltinParam.IntOrNullable: return TakesOne(BuiltinParam.Int, arg) || NullableArgument(arg);
            case BuiltinParam.FloatOrNullable: return TakesOne(BuiltinParam.Float, arg) || NullableArgument(arg);
            // An enum of the host (a --ref type) is looked up by name
            case BuiltinParam.EnumOrNullable: return arg.Ty != null && Plain(arg.Ty).Kind == IlTypeKind.Enum || NullableArgument(arg);
        }
        return TakesOne(kind, arg);
    }

    private static bool TakesOne(BuiltinParam kind, IlExpr arg)
    {
        // null goes where a reference goes
        if (arg.Ty == null) return kind != BuiltinParam.Int && kind != BuiltinParam.Float && kind != BuiltinParam.Bool && kind != BuiltinParam.Char && kind != BuiltinParam.Text;
        var t = Plain(arg.Ty);
        switch (kind)
        {
            case BuiltinParam.Int: return t.IsInteger;
            case BuiltinParam.Float: return t.Kind == IlTypeKind.Float;
            case BuiltinParam.Bool: return t.Kind == IlTypeKind.Bool;
            case BuiltinParam.Char: return t.Kind == IlTypeKind.Char;
            case BuiltinParam.String: return t.Kind == IlTypeKind.String;
            case BuiltinParam.Text: return t.IsInteger || t.Kind == IlTypeKind.Float || t.Kind == IlTypeKind.Bool || t.Kind == IlTypeKind.String;
            case BuiltinParam.List: return t.Kind == IlTypeKind.List;
            case BuiltinParam.Seq: return IsSeq(t);
            case BuiltinParam.Strings: return IsSeq(t) && SeqElement(t).Kind == IlTypeKind.String;
            case BuiltinParam.Dict: return t.Kind == IlTypeKind.Dict;
            case BuiltinParam.Set: return t.Kind == IlTypeKind.HashSet;
            case BuiltinParam.Queue: return t.Kind == IlTypeKind.Queue;
            case BuiltinParam.Utf8: return t.Kind == IlTypeKind.Utf8Bytes;
        }
        return false;
    }

    // A `T?` of a value type, or null
    private static bool NullableArgument(IlExpr arg) => arg.Ty == null || Plain(arg.Ty).IsNullableValue;

    // A place of the part-th type argument of the type of the first argument (the element of a List, the key or the value of a Dictionary)
    private static bool Part(List<IlExpr> args, int part, IlExpr arg)
    {
        var owner = args[0].Ty;
        if (owner == null) return false;
        owner = Plain(owner);
        return part < owner.Args.Count && PlaceRule(owner.Args[part], arg) == null;
    }

    private static bool IsSeq(IlType t) => t.Kind == IlTypeKind.List || t.Kind == IlTypeKind.Array || t.Kind == IlTypeKind.DictKeys || t.Kind == IlTypeKind.DictValues;

    // The element type of a List, an array, or the Keys or the Values of a Dictionary (whose type argument is the Dictionary)
    private static IlType SeqElement(IlType t)
    {
        if (t.Kind == IlTypeKind.DictKeys) return Plain(Plain(t.Args[0]).Args[0]);
        if (t.Kind == IlTypeKind.DictValues) return Plain(Plain(t.Args[0]).Args[1]);
        return Plain(t.Args[0]);
    }

    // `T?` of a reference type is the same type as `T`
    private static IlType Plain(IlType t) => t.IsAnnotation ? t.Elem : t;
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
    // The type a return gives its value to: of the method, of the closure, or of the field a body gives the initial value of. null where a return has no value
    public IlType? Returns;

    // The walk of one child, made once: IlNodes.Each gives it each child of a node
    private readonly System.Action<object> _walk;

    public IlPlaceWalk(ExportResult program, bool operands, List<string> found)
    {
        _walk = x => Walk(x);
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
            if (broken == null) broken = IlTypeCheck.NodeRule(node);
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
        // A return inside a closure gives its value to that one, not to the method
        var outer = Returns;
        if (node is IlClosure closure) Returns = closure.Ty != null ? closure.Ty.Ret : null;
        IlNodes.Each(node, _walk);
        Returns = outer;
    }

    // The places of one node
    private void Places(object node)
    {
        if (node is IlAssign a) Place(a.Target.Ty, a.Value, node);
        if (node is IlLocal declared) Place(declared.Type, declared.Init, node);
        if (node is IlTemp temp) Place(temp.Type, temp.Init, node);
        if (node is IlReturn ret) Place(Returns, ret.Value, node);
        if (node is IlClosure closure && closure.Ty != null) Place(closure.Ty.Ret, closure.ExprBody, node);
        if (node is IlTernary ternary)
        {
            Place(ternary.Ty, ternary.T, node);
            Place(ternary.Ty, ternary.F, node);
        }
        if (node is IlNewList list)
        {
            foreach (var item in list.Items) Place(list.ElementType, item, node);
        }
        if (node is IlArrayOf elements)
        {
            foreach (var item in elements.Items) Place(elements.ElementType, item, node);
        }
        if (node is IlNewDict dict)
        {
            foreach (var pair in dict.Pairs)
            {
                Place(dict.KeyType, pair.Key, node);
                Place(dict.ValueType, pair.Value, node);
            }
        }
        if (node is IlNullableWrap wrap) Place(wrap.Type, wrap.E, node);
        if (node is IlNullableGetOrDefault orDefault) Place(orDefault.Ty, orDefault.Default, node);
        if (node is IlWith with && with.Src.Ty != null)
        {
            foreach (var o in with.Overrides) Place(FieldType(Unannotated(with.Src.Ty).Name, o.Member.Name), o.Value, node);
        }
        if (node is IlNewRecord made)
        {
            foreach (var member in made.Members) Place(FieldType(Unannotated(made.ObjectType).Name, member.Member.Name), member.Value, node);
        }
        if (node is IlDynCall dyn && dyn.Callee.Ty != null && dyn.Callee.Ty.Kind == IlTypeKind.Func) Arguments(dyn.Callee.Ty.Args, dyn.Args, 0, node);
        if (node is IlNewObj creation && _classes.ContainsKey(creation.Ctor.Owner))
        {
            var ctor = CtorOf(_classes[creation.Ctor.Owner].Ctors, creation.Ctor.Name);
            if (ctor != null) Arguments(ctor.ParameterTypes, creation.Args, 0, node);
        }
        if (node is IlStaticCall call) StaticCall(call);
        if (node is IlInvoke invoke && invoke.Recv.Ty != null)
        {
            var method = MethodOf(Unannotated(invoke.Recv.Ty).Name, invoke.Method.Name);
            if (method != null) Arguments(method.ParameterTypes, invoke.Args, 0, node);
        }
        if (node is IlHostCall host && _foreign.ContainsKey(host.Callee.Full))
        {
            var method = _foreign[host.Callee.Full];
            var types = new List<IlType>();
            foreach (var p in method.Parameters) if (!p.IsOut) types.Add(p.Type);
            Arguments(types, host.Args, method.Receiver != null ? 1 : 0, node);
        }
    }

    private static IlType Unannotated(IlType t) => t.Kind == IlTypeKind.Nullable && !t.IsNullableValue ? t.Elem : t;

    // Arguments after the first `skip` (a receiver) go to the parameters in order. Fewer arguments than parameters leave the rest to the defaults
    private void Arguments(List<IlType> parameters, List<IlExpr> args, int skip, object shown)
    {
        if (_operands && args.Count - skip > parameters.Count)
            _found.Add(Where + ": " + (args.Count - skip) + " arguments go to " + parameters.Count + " parameters: " + IlNodes.Dump(shown));
        for (int i = 0; i + skip < args.Count && i < parameters.Count; i++) Place(parameters[i], args[i + skip], shown);
    }

    private void StaticCall(IlStaticCall call)
    {
        if (_structs.ContainsKey(call.Callee.Owner))
        {
            var st = _structs[call.Callee.Owner];
            var ctor = CtorOf(st.Ctors, call.Callee.Name);
            if (ctor != null)
            {
                Arguments(ctor.ParameterTypes, call.Args, 0, call);
                return;
            }
            foreach (var m in st.Methods)
            {
                // A member of a struct takes the receiver first
                if (m.Name == call.Callee.Name) Arguments(m.ParameterTypes, call.Args, m.IsStatic ? 0 : 1, call);
            }
            return;
        }
        var method = MethodOf(call.Callee.Owner, call.Callee.Name);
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

    // The type of an instance field of a struct or of a class (looked up through the base classes). null when the program does not declare it
    private IlType? FieldType(string owner, string name)
    {
        if (_structs.ContainsKey(owner))
        {
            foreach (var f in _structs[owner].Fields) if (f.Name == name) return f.Type;
            return null;
        }
        if (!_classes.ContainsKey(owner)) return null;
        var c = _classes[owner];
        foreach (var f in c.Fields) if (f.Name == name && !f.IsStatic) return f.Type;
        return c.BaseName != null ? FieldType(c.BaseName, name) : null;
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
