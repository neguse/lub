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
        var l = program.Labels;
        foreach (var c in program.Classes)
        {
            var owner = l.Name(c.Id);
            foreach (var f in c.Fields) WalkField(w, f, owner, l, program.Checked);
            foreach (var m in c.Methods) WalkMethod(w, m, owner, l, program.Checked);
            foreach (var ctor in c.Ctors) WalkCtor(w, ctor, owner, c.Base, l, program.Checked);
        }
        foreach (var s in program.Structs)
        {
            var owner = l.Name(s.Id);
            foreach (var f in s.Fields) WalkField(w, f, owner, l, program.Checked);
            foreach (var f in s.StaticFields) WalkField(w, f, owner, l, program.Checked);
            foreach (var m in s.Methods) WalkMethod(w, m, owner, l, program.Checked);
            foreach (var ctor in s.Ctors) WalkCtor(w, ctor, owner, null, l, program.Checked);
        }
        // A return inside a lifted function gives its value to that one
        foreach (var f in program.Lambdas)
        {
            if (program.Checked.Contains(f.Id)) continue;
            w.Where = l.Owner(f.Id) + "." + l.Name(f.Id);
            w.Returns = f.Type.Ret;
            w.Walk(f.Body);
            w.Returns = null;
        }
    }

    // The IL of the entry id, unless a compile of the same symbol table checked it and found it right (ExportResult.Checked)
    public static IlBlock? Unchecked(HashSet<EntityId> done, EntityId id, IlBlock? body) => body != null && done.Contains(id) ? null : body;

    private static void WalkField(IlPlaceWalk w, ExField f, string owner, Labels l, HashSet<EntityId> done)
    {
        // The initial value is what the body of the field returns
        w.Where = owner + "." + l.Name(f.Id);
        w.Returns = f.Type;
        w.Walk(Unchecked(done, f.Id, f.Init));
        w.Returns = null;
    }

    private static void WalkMethod(IlPlaceWalk w, ExMethod m, string owner, Labels l, HashSet<EntityId> done)
    {
        w.Where = owner + "." + l.Name(m.Id);
        w.Returns = m.ReturnType;
        w.Walk(Unchecked(done, m.Id, m.Body));
        w.Returns = null;
        for (int i = 0; i < m.ParameterDefaults.Count; i++)
        {
            if (i < m.ParameterTypes.Count) w.Place(m.ParameterTypes[i], m.ParameterDefaults[i], m.ParameterDefaults[i]);
            w.Walk(m.ParameterDefaults[i]);
        }
    }

    private static void WalkCtor(IlPlaceWalk w, ExCtor ctor, string owner, EntityId? baseType, Labels l, HashSet<EntityId> done)
    {
        w.Where = owner + "." + l.Name(ctor.Id);
        w.Returns = null;
        w.Walk(Unchecked(done, ctor.Id, ctor.Body));
        if (baseType != null) w.BaseArguments(baseType, ctor.BaseArgs);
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

    private static string Show(IlType? t, Labels labels) => t == null ? "null" : IlType.Text(t, labels);

    // ---- Places. The value that goes to a place has the type of the place: the builder puts the conversion in the IL ----

    private static bool IsNullableValue(IlType? t) => t != null && t.IsNullableValue;

    // Whether value can go to a place of type place as it is
    private static bool Fits(IlType? place, IlExpr? value)
    {
        if (place == null || value == null || value.Ty == null) return true;
        // A closure and a method group take the delegate type of their place
        if (value is IlMakeClosure || value is IlMethodGroup) return true;
        return Same(place, value.Ty);
    }

    internal static string? PlaceRule(IlType? place, IlExpr? value, Labels labels)
    {
        if (Fits(place, value)) return null;
        var given = value!.Ty!;
        // `T` goes to a `T?` place through IlNullableWrap
        if (IsNullableValue(place) && !IsNullableValue(given)) return Show(given, labels) + " goes to a place of " + Show(place, labels) + " without a wrap";
        // IlUpcast converts to a wider type (a box for a value), IlAs to a narrower one
        var to = WithoutAnnotation(place!);
        if (to.Kind == IlTypeKind.Object || to.Kind == IlTypeKind.Interface || to.Kind == IlTypeKind.HostInterface || to.Kind == IlTypeKind.Class || to.Kind == IlTypeKind.String)
            return Show(given, labels) + " goes to a place of " + Show(place, labels) + " without a conversion";
        return Show(given, labels) + " goes to a place of " + Show(place, labels);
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
        if (e is IlNonNull || e is IlNewObj || e is IlMakeClosure || e is IlMethodGroup) return true;
        if (e is IlVar v) return v.Name == Names.This;
        if (e is IlCellVar cell) return cell.Name == Names.ThisCell;
        return false;
    }

    // The operands the other nodes take
    internal static string? NodeRule(object node, Labels labels)
    {
        switch (node)
        {
            case IlCall call: return BuiltinRule(call, labels);
            case IlField field: return NeedsCheck(field.Recv) ? "field " + labels.Name(field.Field) + " of " + Show(field.Recv.Ty, labels) + " that is not checked for null" : null;
            case IlNonNull check: return IsReference(check.E) ? null : "IlNonNull of " + Show(check.E.Ty, labels);
            case IlLiftedBin lifted: return NullableOperand(lifted.L) && NullableOperand(lifted.R) ? LiftedBinaryRule(lifted, labels) : "operands of a lifted operation are not T?";
            case IlLiftedUn lifted: return NullableOperand(lifted.E) ? LiftedUnaryRule(lifted, labels) : "operand of a lifted operation is not T?";
            case IlNullableHasValue has: return NullableOperand(has.E) ? null : "operand of IlNullableHasValue is not T?";
            case IlNullableValue value: return NullableOperand(value.E) ? null : "operand of IlNullableValue is not T?";
            case IlNullableGetOrDefault get: return NullableOperand(get.E) ? null : "operand of IlNullableGetOrDefault is not T?";
            case IlTernary ternary: return IsBool(ternary.Cond.Ty) ? null : "condition is " + Show(ternary.Cond.Ty, labels);
            case IlIf branch:
                foreach (var arm in branch.Arms)
                {
                    if (!IsBool(arm.Cond.Ty)) return "condition is " + Show(arm.Cond.Ty, labels);
                }
                return null;
            case IlIndex index: return IndexRule(index, labels);
            case IlLen len: return IsSequence(len.E.Ty) || IsKind(len.E.Ty, IlTypeKind.String) ? null : "length of " + Show(len.E.Ty, labels);
            case IlIsType test:
                if (!IsReference(test.E)) return "IlIsType of " + Show(test.E.Ty, labels);
                return IsKind(test.Target, IlTypeKind.Class) || IsKind(test.Target, IlTypeKind.Interface) || IsKind(test.Target, IlTypeKind.HostInterface) || test.Target.IsTypedCollection
                    ? null : "IlIsType as " + Show(test.Target, labels);
            case IlCast cast: return IsReference(cast.E) ? null : "IlCast of " + Show(cast.E.Ty, labels);
            case IlAs narrowed: return IsReference(narrowed.E) ? null : "IlAs of " + Show(narrowed.E.Ty, labels);
            case IlRefCast cast: return IsReference(cast.Value) ? null : "IlRefCast of " + Show(cast.Value.Ty, labels);
            case IlNumericConvert convert:
                var from = convert.Value.Ty;
                if (from != null && from.IsNullableValue) from = from.Elem;
                return IsNumber(from) || IsKind(from, IlTypeKind.Object) ? null : "IlNumericConvert of " + Show(convert.Value.Ty, labels);
            case IlDynCall dyn:
                if (!IsKind(dyn.Callee.Ty, IlTypeKind.Func)) return "call of " + Show(dyn.Callee.Ty, labels);
                return CallNeedsCheck(dyn.Callee) ? "call of a " + Show(dyn.Callee.Ty, labels) + " that is not checked for null" : null;
            case IlInvoke invoke: return CallNeedsCheck(invoke.Recv) ? "call of " + labels.Name(invoke.Method) + " on a " + Show(invoke.Recv.Ty, labels) + " that is not checked for null" : null;
            case IlClone clone:
                if (!IsKind(clone.E.Ty, IlTypeKind.Class)) return "clone of " + Show(clone.E.Ty, labels);
                return NeedsCheck(clone.E) ? "clone of a " + Show(clone.E.Ty, labels) + " that is not checked for null" : null;
            case IlNullableWrap wrap: return IsValue(wrap.Type) ? null : "IlNullableWrap of " + Show(wrap.Type, labels);
            case IlStructCopy copy:
                if (copy.E.Ty == null) return "copy of null";
                var copied = copy.Nullable && copy.E.Ty.IsNullableValue ? copy.E.Ty.Elem : copy.E.Ty;
                return copied.Kind == IlTypeKind.Struct || copied.Kind == IlTypeKind.KeyValuePair ? null : "copy of " + Show(copy.E.Ty, labels);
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

    private static string? LiftedUnaryRule(IlLiftedUn lifted, Labels labels)
    {
        var inner = Inner(lifted.E);
        bool fits = lifted.Op == IlUnOp.Not ? IsBool(inner) : lifted.Op == IlUnOp.BitNot ? IsInteger(inner) : IsNumber(inner);
        return fits ? null : "lifted " + IlNodes.IlUnOpName(lifted.Op) + " of " + Show(lifted.E.Ty, labels);
    }

    private static string? LiftedBinaryRule(IlLiftedBin lifted, Labels labels)
    {
        if (lifted.Op != IlLiftedOp.And && lifted.Op != IlLiftedOp.Or) return null;
        bool left = lifted.L.Ty == null || IsBool(Inner(lifted.L));
        bool right = lifted.R.Ty == null || IsBool(Inner(lifted.R));
        return left && right ? null : "operands of lifted " + IlNodes.IlLiftedOpName(lifted.Op) + " are not bool? (" + Show(lifted.L.Ty, labels) + ", " + Show(lifted.R.Ty, labels) + ")";
    }

    private static string? IndexRule(IlIndex index, Labels labels)
    {
        var recv = index.Recv.Ty;
        if (recv == null) return "index of null";
        recv = WithoutAnnotation(recv);
        if (recv.Kind == IlTypeKind.Array) return IsInteger(index.Idx.Ty) ? null : "index is " + Show(index.Idx.Ty, labels);
        return "index of " + Show(recv, labels);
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
        // A type with parts is the same when its parts are, and a type without parts when it is the same declaration (or the same built-in kind)
        if (a.Args.Count == 0 && a.Ret == null && b.Args.Count == 0 && b.Ret == null) return a.Def == b.Def;
        if (a.Args.Count != b.Args.Count) return false;
        for (int i = 0; i < a.Args.Count; i++)
        {
            if (!Same(a.Args[i], b.Args[i])) return false;
        }
        if (a.Ret == null || b.Ret == null) return a.Ret == null && b.Ret == null;
        return Same(a.Ret, b.Ret);
    }

    internal static string? UnaryRule(IlUn u, Labels labels)
    {
        var t = u.E.Ty;
        switch (u.Op)
        {
            case IlUnOp.Neg: return IsNumber(t) ? null : "negation of " + Show(t, labels);
            case IlUnOp.Not: return IsBool(t) ? null : "logical not of " + Show(t, labels);
            case IlUnOp.BitNot: return IsInteger(t) ? null : "bitwise not of " + Show(t, labels);
            case IlUnOp.ToFloat: return IsInteger(t) ? null : "conversion to float of " + Show(t, labels);
        }
        return null;
    }

    internal static string? BinaryRule(IlBin b, Labels labels)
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
                return IsInteger(l) && IsInteger(r) || IsFloat(l) && IsFloat(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not two integers or two floats (" + Show(l, labels) + ", " + Show(r, labels) + ")";
            case IlBinOp.And:
            case IlBinOp.Or:
                return IsBool(l) && IsBool(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not bool (" + Show(l, labels) + ", " + Show(r, labels) + ")";
            case IlBinOp.Concat:
                return IsKind(l, IlTypeKind.String) && IsKind(r, IlTypeKind.String) ? null : "operands of Concat are not strings (" + Show(l, labels) + ", " + Show(r, labels) + ")";
            case IlBinOp.Eq:
            case IlBinOp.Ne:
                // null takes the type of the other side. The integer types are one integer
                if (l == null || r == null) return TakesItsTypeFromItsPlace(l == null ? b.L : b.R) ? null : "operand of " + IlNodes.IlBinOpName(b.Op) + " has no type";
                // Two values of parts are compared by a function of the IL (Equality.cs), part by part
                if (OfParts(l)) return "operands of " + IlNodes.IlBinOpName(b.Op) + " are values of parts (" + Show(l, labels) + ")";
                return Same(l, r) || IsInteger(l) && IsInteger(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are of two types (" + Show(l, labels) + ", " + Show(r, labels) + ")";
            case IlBinOp.BitAnd:
            case IlBinOp.BitOr:
            case IlBinOp.BitXor:
            case IlBinOp.Shl:
            case IlBinOp.Shr:
                return IsInteger(l) && IsInteger(r) ? null : "operands of " + IlNodes.IlBinOpName(b.Op) + " are not integers (" + Show(l, labels) + ", " + Show(r, labels) + ")";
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
    public static string? BuiltinRule(IlCall call, Labels labels)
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
                return "argument " + i + " of " + row.Name + " is " + Show(given, labels) + ", not " + BuiltinTable.ParamName(kind);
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
            // A way of comparing (ElementEquality) elements of one part, or a function of two elements
            case BuiltinParam.Equality: return arg is IlLit way && way.Kind == IlLitKind.Int && !ElementOfParts(args[0]) || arg is IlMethodGroup || arg is IlMakeClosure;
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
        return part < owner.Args.Count && Fits(owner.Args[part], arg);
    }

    // A value of parts: a struct (a tuple is one), a KeyValuePair, a Utf8Bytes, or a `T?` of one of these
    private static bool OfParts(IlType t)
    {
        var u = Plain(t);
        if (u.IsNullableValue) u = Plain(u.Elem);
        return u.Kind == IlTypeKind.Struct || u.Kind == IlTypeKind.KeyValuePair || u.Kind == IlTypeKind.Utf8Bytes;
    }

    // Whether the elements of the collection are values of parts or `T?` values: a way of comparing does not compare them
    private static bool ElementOfParts(IlExpr collection)
    {
        if (collection.Ty == null) return false;
        var t = Plain(collection.Ty);
        var element = IsSeq(t) ? SeqElement(t) : t.Args.Count > 0 ? Plain(t.Args[0]) : null;
        return element != null && (OfParts(element) || element.IsNullableValue);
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
    // The entries the IL names, by identity: the constructors of the classes, of the structs, the methods (and whether each is of a struct), the functions of the host
    private readonly Dictionary<EntityId, ExCtor> _classCtors = new Dictionary<EntityId, ExCtor>();
    private readonly Dictionary<EntityId, ExCtor> _structCtors = new Dictionary<EntityId, ExCtor>();
    private readonly Dictionary<EntityId, ExMethod> _methods = new Dictionary<EntityId, ExMethod>();
    private readonly HashSet<EntityId> _structMethods = new HashSet<EntityId>();
    private readonly Dictionary<EntityId, ExClass> _classes = new Dictionary<EntityId, ExClass>();
    private readonly Dictionary<EntityId, ExForeignMethod> _foreign = new Dictionary<EntityId, ExForeignMethod>();
    // The labels of the program, for the text of what is found
    private readonly Labels _labels;
    public string Where = "";
    // The type a return gives its value to: of the method, of the lifted function, or of the field a body gives the initial value of. null where a return has no value
    public IlType? Returns;

    // The walk of one child, made once: IlNodes.Each gives it each child of a node
    private readonly System.Action<object> _walk;

    public IlPlaceWalk(ExportResult program, bool operands, List<string> found)
    {
        _walk = x => Walk(x);
        _operands = operands;
        _found = found;
        _labels = program.Labels;
        foreach (var c in program.Classes)
        {
            _classes[c.Id] = c;
            foreach (var k in c.Ctors) _classCtors[k.Id] = k;
            foreach (var m in c.Methods) _methods[m.Id] = m;
        }
        foreach (var s in program.Structs)
        {
            foreach (var k in s.Ctors) _structCtors[k.Id] = k;
            foreach (var m in s.Methods)
            {
                _methods[m.Id] = m;
                _structMethods.Add(m.Id);
            }
        }
        foreach (var f in program.ForeignMethods) _foreign[f.Id] = f;
    }

    public void Place(IlType? place, IlExpr? value, object? shown)
    {
        if (!_operands) return;
        string? broken = IlTypeCheck.PlaceRule(place, value, _labels);
        if (broken != null) _found.Add(Where + ": " + broken + ": " + IlNodes.Dump(shown, _labels));
    }

    public void Walk(object? node)
    {
        if (node == null) return;
        if (_operands)
        {
            string? broken = null;
            if (node is IlUn u) broken = IlTypeCheck.UnaryRule(u, _labels);
            if (node is IlBin b) broken = IlTypeCheck.BinaryRule(b, _labels);
            if (broken == null) broken = IlTypeCheck.NodeRule(node, _labels);
            if (broken != null) _found.Add(Where + ": " + broken + ": " + IlNodes.Dump(node, _labels));
            Places(node);
        }
        else
        {
            if (node is IlExpr e && e.Ty == null && !IlTypeCheck.TakesItsTypeFromItsPlace(e))
                _found.Add(Where + ": " + IlNodes.Name(e) + " has no type: " + IlNodes.Dump(e, _labels));
            // A local takes its type from its declaration or from its initial value. `_` with neither is a discard
            if (node is IlLocal local && local.Type == null && (local.Init == null ? local.Name != "_" : local.Init.Ty == null))
                _found.Add(Where + ": local " + local.Name + " has no type");
        }
        IlNodes.Each(node, _walk);
    }

    // The places of one node
    private void Places(object node)
    {
        if (node is IlAssign a) Place(a.Target.Ty, a.Value, node);
        if (node is IlLocal declared) Place(declared.Type, declared.Init, node);
        if (node is IlCellLocal cell) Place(cell.Type, cell.Init, node);
        if (node is IlTemp temp) Place(temp.Type, temp.Init, node);
        if (node is IlReturn ret) Place(Returns, ret.Value, node);
        if (node is IlTernary ternary)
        {
            Place(ternary.Ty, ternary.T, node);
            Place(ternary.Ty, ternary.F, node);
        }
        if (node is IlNullableWrap wrap) Place(wrap.Type, wrap.E, node);
        if (node is IlNullableGetOrDefault orDefault) Place(orDefault.Ty, orDefault.Default, node);
        if (node is IlDynCall dyn && dyn.Callee.Ty != null && dyn.Callee.Ty.Kind == IlTypeKind.Func) Arguments(dyn.Callee.Ty.Args, dyn.Args, 0, node);
        if (node is IlNewObj creation && _classCtors.ContainsKey(creation.Ctor))
        {
            Arguments(_classCtors[creation.Ctor].ParameterTypes, creation.Args, 0, node);
        }
        if (node is IlStaticCall call) StaticCall(call);
        if (node is IlInvoke invoke && invoke.Recv.Ty != null && _methods.ContainsKey(invoke.Method))
        {
            Arguments(_methods[invoke.Method].ParameterTypes, invoke.Args, 0, node);
        }
        if (node is IlHostCall host && _foreign.ContainsKey(host.Callee))
        {
            var method = _foreign[host.Callee];
            var types = new List<IlType>();
            foreach (var p in method.Parameters) if (!p.IsOut) types.Add(p.Type);
            Arguments(types, host.Args, method.Receiver != null ? 1 : 0, node);
        }
    }

    // Arguments after the first `skip` (a receiver) go to the parameters in order. Fewer arguments than parameters leave the rest to the defaults
    private void Arguments(List<IlType> parameters, List<IlExpr> args, int skip, object shown)
    {
        if (_operands && args.Count - skip > parameters.Count)
            _found.Add(Where + ": " + (args.Count - skip) + " arguments go to " + parameters.Count + " parameters: " + IlNodes.Dump(shown, _labels));
        for (int i = 0; i + skip < args.Count && i < parameters.Count; i++) Place(parameters[i], args[i + skip], shown);
    }

    private void StaticCall(IlStaticCall call)
    {
        if (_structCtors.ContainsKey(call.Callee))
        {
            Arguments(_structCtors[call.Callee].ParameterTypes, call.Args, 0, call);
            return;
        }
        ExMethod? method;
        if (!_methods.TryGetValue(call.Callee, out method)) return;
        // A member of a struct takes the receiver first
        Arguments(method.ParameterTypes, call.Args, _structMethods.Contains(call.Callee) && !method.IsStatic ? 1 : 0, call);
    }

    public void BaseArguments(EntityId baseType, List<IlExpr> args)
    {
        if (!_classes.ContainsKey(baseType) || _classes[baseType].Ctors.Count == 0) return;
        for (int i = 0; i < args.Count; i++)
        {
            var types = _classes[baseType].Ctors[0].ParameterTypes;
            if (i < types.Count) Place(types[i], args[i], args[i]);
        }
    }
}
