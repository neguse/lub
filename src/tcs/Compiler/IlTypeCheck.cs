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
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) Walk(f.Init, c.Name + "." + f.Name, operands, found);
            foreach (var m in c.Methods) WalkMethod(m, c.Name, operands, found);
            foreach (var ctor in c.Ctors) WalkCtor(ctor, c.Name, operands, found);
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) Walk(f.Init, s.Name + "." + f.Name, operands, found);
            foreach (var f in s.StaticFields) Walk(f.Init, s.Name + "." + f.Name, operands, found);
            foreach (var m in s.Methods) WalkMethod(m, s.Name, operands, found);
            foreach (var ctor in s.Ctors) WalkCtor(ctor, s.Name, operands, found);
        }
    }

    private static void WalkMethod(ExMethod m, string owner, bool operands, List<string> found)
    {
        string where = owner + "." + m.Name;
        Walk(m.Body, where, operands, found);
        foreach (var d in m.ParameterDefaults) Walk(d, where, operands, found);
    }

    private static void WalkCtor(ExCtor ctor, string owner, bool operands, List<string> found)
    {
        string where = owner + "." + ctor.Name;
        Walk(ctor.Body, where, operands, found);
        foreach (var a in ctor.BaseArgs) Walk(a, where, operands, found);
        foreach (var d in ctor.ParameterDefaults) Walk(d, where, operands, found);
    }

    private static void Walk(object? node, string where, bool operands, List<string> found)
    {
        if (node == null) return;
        if (operands)
        {
            string? broken = null;
            if (node is IlUn u) broken = UnaryRule(u);
            if (node is IlBin b) broken = BinaryRule(b);
            if (node is IlAssign a) broken = PlaceRule(a.Target.Ty, a.Value);
            if (node is IlLocal declared) broken = PlaceRule(declared.Type, declared.Init);
            if (broken != null) found.Add(where + ": " + broken + ": " + IlNodes.Dump(node));
        }
        else
        {
            if (node is IlExpr e && e.Ty == null && !TakesItsTypeFromItsPlace(e))
                found.Add(where + ": " + IlNodes.Name(e) + " has no type: " + IlNodes.Dump(e));
            // A local takes its type from its declaration or from its initial value. `_` with neither is a discard
            if (node is IlLocal local && local.Type == null && (local.Init == null ? local.Name != "_" : local.Init.Ty == null))
                found.Add(where + ": local " + local.Name + " has no type");
        }
        foreach (var child in IlNodes.Children(node)) Walk(child, where, operands, found);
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

    private static string? PlaceRule(IlType? place, IlExpr? value)
    {
        if (place == null || value == null || value.Ty == null) return null;
        // `T` goes to a `T?` place through IlNullableWrap
        if (IsNullableValue(place) && !IsNullableValue(value.Ty)) return Show(value.Ty) + " goes to a place of " + Show(place) + " without a wrap";
        // The integer types run as one integer, but a place takes the value of its own type
        if (IsInteger(place) && IsInteger(value.Ty) && place.Text != value.Ty.Text) return Show(value.Ty) + " goes to a place of " + Show(place);
        // A value goes to a place of object, of an interface or of a class as a value of that type: IlUpcast converts to a wider type (a box for a value), IlAs to a narrower one
        var to = WithoutAnnotation(place);
        var from = WithoutAnnotation(value.Ty);
        if (value is IlClosure || value is IlMethodGroup) return null;
        if (to.Kind == IlTypeKind.Object && from.Kind != IlTypeKind.Object
            || (to.Kind == IlTypeKind.Interface || to.Kind == IlTypeKind.Class) && (from.Kind != to.Kind || from.Text != to.Text)
            || to.Kind == IlTypeKind.String && from.Kind != IlTypeKind.String)
            return Show(value.Ty) + " goes to a place of " + Show(place) + " without a conversion";
        return null;
    }

    // `T?` of a reference type is the same type as `T`
    private static IlType WithoutAnnotation(IlType t) => t.Kind == IlTypeKind.Nullable && !t.IsNullableValue ? t.Elem : t;

    private static string? UnaryRule(IlUn u)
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

    private static string? BinaryRule(IlBin b)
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
    private static bool TakesItsTypeFromItsPlace(IlExpr e)
    {
        if (e is IlParen p) return TakesItsTypeFromItsPlace(p.E);
        return IlLiterals.IsNull(e);
    }
}
