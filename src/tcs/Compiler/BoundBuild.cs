using System.Collections.Generic;

namespace Tcs;

// Bound syntax tree → bound tree, for one body. This is the one place that reads what the Binder wrote on the syntax nodes.
// A body with a node this builder does not turn into a bound node yet gives null and the reason (Unsupported): that body is built by IlBuild.
public sealed class BoundBuilder
{
    // Why the body has no bound tree, or "" when it has one
    public string Unsupported = "";

    public BoundBlock? Body(List<Node>? statements)
    {
        Unsupported = "";
        var stats = new List<BoundStat>();
        if (statements != null)
        {
            foreach (var s in statements)
            {
                if (!Stat(s, stats)) return null;
            }
        }
        return new BoundBlock(stats);
    }

    private bool No(string what)
    {
        if (Unsupported == "") Unsupported = what;
        return false;
    }

    private BoundExpr? NoExpr(string what)
    {
        No(what);
        return null;
    }

    // ---- Statements ----

    private BoundBlock? Block(Node stmt)
    {
        var stats = new List<BoundStat>();
        if (stmt.Kind == NodeKind.Block)
        {
            if (stmt.List != null)
            {
                foreach (var s in stmt.List)
                {
                    if (!Stat(s, stats)) return null;
                }
            }
        }
        else if (!Stat(stmt, stats)) return null;
        return new BoundBlock(stats);
    }

    private bool Stat(Node stmt, List<BoundStat> acc)
    {
        var origin = IlBuild.Origin(stmt);
        switch (stmt.Kind)
        {
            case NodeKind.Empty:
                return true;
            // The scope of a block is in the names of its locals (LocalNames gives each local of a body its own name)
            case NodeKind.Block:
                if (stmt.List != null)
                {
                    foreach (var s in stmt.List)
                    {
                        if (!Stat(s, acc)) return false;
                    }
                }
                return true;
            case NodeKind.Break:
                acc.Add(new BoundBreak(origin));
                return true;
            case NodeKind.Continue:
                acc.Add(new BoundContinue(origin));
                return true;
            case NodeKind.Return:
                {
                    BoundExpr? value = null;
                    if (stmt.A != null)
                    {
                        value = Expr(stmt.A);
                        if (value == null) return false;
                    }
                    acc.Add(new BoundReturn(value, origin));
                    return true;
                }
            case NodeKind.LocalDecl:
                {
                    if (stmt.List == null) return true;
                    foreach (var v in stmt.List)
                    {
                        if (v.Local == null || v.Local.IsConst) return No("local declaration");
                        if (!IsPlain(v.Local.Type)) return No("local of type " + v.Local.Type.Name);
                        BoundExpr? init = null;
                        if (v.A != null)
                        {
                            init = Expr(v.A);
                            if (init == null) return false;
                        }
                        acc.Add(new BoundLocalDecl(v.Local, init, IlBuild.LocalDisplayType(stmt, v.Local.Type), origin));
                    }
                    return true;
                }
            case NodeKind.ExprStmt:
                {
                    var e = stmt.A!;
                    var at = IlBuild.Origin(e);
                    BoundExpr? built;
                    // An assignment in the position of a value is not built yet: its value is the value assigned, and the value of `x++` is the old one
                    if (e.Kind == NodeKind.Assign) built = Assign(e, at);
                    else if (e.Kind == NodeKind.PostIncDec || e.Kind == NodeKind.PreIncDec) built = Step(e, at);
                    else if (e.Kind == NodeKind.Call) built = Expr(e);
                    else return No("expression statement " + e.Kind);
                    if (built == null) return false;
                    acc.Add(new BoundExprStat(built, origin));
                    return true;
                }
            case NodeKind.If:
                {
                    var cond = Expr(stmt.A!);
                    if (cond == null) return false;
                    var then = Block(stmt.B!);
                    if (then == null) return false;
                    BoundBlock? otherwise = null;
                    if (stmt.C != null)
                    {
                        otherwise = Block(stmt.C);
                        if (otherwise == null) return false;
                    }
                    acc.Add(new BoundIf(cond, then, otherwise, origin));
                    return true;
                }
            case NodeKind.While:
                {
                    var cond = Expr(stmt.A!);
                    if (cond == null) return false;
                    var body = Block(stmt.B!);
                    if (body == null) return false;
                    acc.Add(new BoundWhile(cond, body, origin));
                    return true;
                }
        }
        return No("statement " + stmt.Kind);
    }

    // ---- Types ----

    // The types whose values this builder handles so far: int, float, bool, string, the enums, and the classes and interfaces the program declares
    private static bool IsPlain(TypeSym? t)
    {
        if (t == null || t.ContainsTypeParam()) return false;
        switch (t.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
            case TypeKind.String:
                return true;
            case TypeKind.Class:
            case TypeKind.Interface:
                return t.Decl != null && !t.Decl.IsRef;
            case TypeKind.Enum:
                return t.Decl != null && !IlTypes.IsUIntEnum(t);
        }
        return false;
    }

    // A type whose values are references that == compares by identity (a record class compares its fields, and a string its text)
    private static bool IsIdentity(TypeSym t)
    {
        return IsObject(t) && !(t.Decl != null && t.Decl.IsRecord);
    }

    private static bool IsObject(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface) && IsPlain(t);
    }

    // ---- Expressions ----

    private BoundExpr? Expr(Node e)
    {
        var origin = IlBuild.Origin(e);
        if (e.CondChain) return NoExpr("conditional access");
        switch (e.Kind)
        {
            case NodeKind.Paren:
                return Expr(e.A!);
            case NodeKind.IntLit:
                if (e.Const == null || e.Type == null || e.Type.Kind != TypeKind.Int) return NoExpr("literal");
                return new BoundLiteral(e.Const, e.Type, origin);
            case NodeKind.FloatLit:
                if (e.Const == null || e.Type == null || e.Type.Kind != TypeKind.Float) return NoExpr("literal");
                return new BoundLiteral(e.Const, e.Type, origin);
            case NodeKind.BoolLit:
                return new BoundLiteral(ConstValue.OfBool(e.Value != 0), e.Type!, origin);
            case NodeKind.StringLit:
                return new BoundLiteral(ConstValue.OfString(e.Text), e.Type!, origin);
            case NodeKind.This:
                if (!IsObject(e.Type)) return NoExpr("this of type " + (e.Type != null ? e.Type.Name : "?"));
                return new BoundThis(e.Type!, origin);
            case NodeKind.Name:
                return Name(e, origin);
            case NodeKind.Member:
                return Member(e, origin);
            case NodeKind.Call:
                return Call(e, origin);
            case NodeKind.Binary:
                return Binary(e, origin);
            case NodeKind.Unary:
                return Unary(e, origin);
            case NodeKind.Conv:
                return Conversion(e, origin);
            case NodeKind.Conditional:
                {
                    if (!IsPlain(e.Type)) return NoExpr("conditional of type " + (e.Type != null ? e.Type.Name : "?"));
                    var cond = Expr(e.A!);
                    if (cond == null) return null;
                    var whenTrue = Expr(e.B!);
                    if (whenTrue == null) return null;
                    var whenFalse = Expr(e.C!);
                    if (whenFalse == null) return null;
                    if (!SameType(whenTrue.Type, e.Type!) || !SameType(whenFalse.Type, e.Type!)) return NoExpr("conditional arms");
                    return new BoundConditional(cond, whenTrue, whenFalse, e.Type!, origin);
                }
        }
        return NoExpr("expression " + e.Kind);
    }

    // A field as storage: a field, or an auto property (which is its field)
    private static bool IsStorage(Symbol? s)
    {
        if (s == null || s.IsConst || s.Owner == null || s.Owner.IsRef || s.Owner.IsStruct || s.Owner.IsInterface) return false;
        if (s.Owner.TypeParams.Count > 0) return false;
        if (s.Kind == SymKind.Field) return true;
        return s.Kind == SymKind.Property && !IlBuild.IsCustomProperty(s);
    }

    private BoundExpr? Name(Node id, IlPos origin)
    {
        if (!IsPlain(id.Type)) return NoExpr("name of type " + (id.Type != null ? id.Type.Name : "?"));
        if (id.Info == RefKind.Local)
        {
            var local = id.Local;
            if (local == null || local.IsConst || local.IsOut) return NoExpr("local");
            return new BoundLocal(local, id.Type!, origin);
        }
        if (id.Info == RefKind.EnumMember && id.Sym != null && id.Sym.ConstVal != null) return new BoundLiteral(ConstValue.OfInt(id.Sym.ConstVal.I), id.Type!, origin);
        if (id.Info == RefKind.Field || id.Info == RefKind.Property)
        {
            var s = id.Sym;
            if (!IsStorage(s)) return NoExpr("member name");
            if (s!.IsStatic) return new BoundStaticField(s, id.Type!, origin);
            return new BoundField(new BoundThis(s.Owner!.SelfType(), origin), s, id.Type!, origin);
        }
        return NoExpr("name");
    }

    private BoundExpr? Member(Node ma, IlPos origin)
    {
        if (ma.Value == 1) return NoExpr("conditional access");
        if (!IsPlain(ma.Type)) return NoExpr("member of type " + (ma.Type != null ? ma.Type.Name : "?"));
        var s = ma.Sym;
        if (s != null && s.Kind == SymKind.EnumMember && s.ConstVal != null) return new BoundLiteral(ConstValue.OfInt(s.ConstVal.I), ma.Type!, origin);
        if (ma.Info != RefKind.Field && ma.Info != RefKind.Property) return NoExpr("member");
        if (!IsStorage(s) || s!.Builtin != "") return NoExpr("member");
        if (s.IsStatic) return new BoundStaticField(s, ma.Type!, origin);
        if (ma.A == null || !IsObject(ma.A.Type) || ma.A.Type!.Kind != TypeKind.Class) return NoExpr("member receiver");
        var recv = Expr(ma.A);
        if (recv == null) return null;
        return new BoundField(recv, s, ma.Type!, origin);
    }

    private BoundExpr? Call(Node call, IlPos origin)
    {
        var m = call.Sym;
        if (call.Info != CallKind.Method || m == null || m.Kind != SymKind.Method || m.Builtin != "" || call.Text == "with") return NoExpr("call");
        if (call.Value == 1) return NoExpr("conditional call");
        var owner = m.Owner;
        if (owner == null || owner.IsRef || owner.IsStruct || owner.TypeParams.Count > 0 || m.TypeParams != null || m.IsExtension) return NoExpr("callee");
        if (call.Type == null || (call.Type.Kind != TypeKind.Void && !IsPlain(call.Type))) return NoExpr("call of type " + (call.Type != null ? call.Type.Name : "?"));
        int count = call.List != null ? call.List.Count : 0;
        if (m.Params == null || m.Params.Count != count) return NoExpr("call arguments");
        var args = new List<BoundExpr>();
        for (int i = 0; i < count; i++)
        {
            var a = call.List![i];
            var p = m.Params[i];
            if (a.Flags != 0 || p.IsByRef || p.IsOut || p.IsThis || a.A == null || !IsPlain(p.Type)) return NoExpr("call argument");
            var arg = Expr(a.A);
            if (arg == null) return null;
            // The binder converts an argument to the type of its parameter: another type here is a form of call not built yet (a params array)
            if (!SameType(arg.Type, p.Type)) return NoExpr("call argument of " + arg.Type.Name + " for " + p.Type.Name);
            args.Add(arg);
        }
        var callee = call.A!;
        BoundExpr? recv = null;
        if (!m.IsStatic)
        {
            if (callee.Kind == NodeKind.Name) recv = new BoundThis(owner.SelfType(), origin);
            else if (callee.Kind == NodeKind.Member && callee.Value != 1 && callee.A != null && IsObject(callee.A.Type))
            {
                recv = Expr(callee.A);
                if (recv == null) return null;
            }
            else return NoExpr("call receiver");
        }
        else if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && callee.A.Info == RefKind.Type)) return NoExpr("static callee");
        return new BoundCall(recv, m, args, call.Type, origin);
    }

    private BoundExpr? Binary(Node bin, IlPos origin)
    {
        if (bin.Sym != null && bin.Sym.Builtin == "") return NoExpr("user operator");
        var lt = bin.A!.Type;
        var rt = bin.B!.Type;
        if (lt == null || rt == null || bin.Type == null) return NoExpr("binary operands");
        bool equality = bin.Text == "==" || bin.Text == "!=";
        // `x == null`: the literal has the type of the other operand
        if (equality && (lt.Kind == TypeKind.Null) != (rt.Kind == TypeKind.Null))
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            if (other.Kind != TypeKind.String && !IsObject(other)) return NoExpr("operator " + bin.Text + " on " + other.Name + " and null");
            var value = Expr(lt.Kind == TypeKind.Null ? bin.B : bin.A);
            if (value == null) return null;
            BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), other, origin);
            var nullOp = other.Kind == TypeKind.String ? (bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe) : (bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe);
            return lt.Kind == TypeKind.Null ? new BoundBinary(nullOp, none, value, bin.Type, origin) : new BoundBinary(nullOp, value, none, bin.Type, origin);
        }
        if (lt.Kind != rt.Kind || !IsPlain(bin.Type) || !IsPlain(lt) || !IsPlain(rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
        BoundBinaryOp op;
        if (equality && IsObject(lt))
        {
            if (!IsIdentity(lt) || !IsIdentity(rt) || !SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        else if (equality && lt.Kind == TypeKind.Enum)
        {
            if (!SameType(lt, rt)) return NoExpr("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name);
            op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
        }
        else if (equality && lt.Kind == TypeKind.String) op = bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe;
        else if (!OperatorOf(bin.Text, lt.Kind, out op)) return NoExpr("operator " + bin.Text + " on " + lt.Name);
        var l = Expr(bin.A);
        if (l == null) return null;
        var r = Expr(bin.B);
        if (r == null) return null;
        return new BoundBinary(op, l, r, bin.Type, origin);
    }

    private static bool SameType(TypeSym a, TypeSym b)
    {
        return TypeSym.Same(a.WithoutAnnotation(), b.WithoutAnnotation());
    }

    // The table of built-in binary operators
    private static bool OperatorOf(string text, TypeKind operand, out BoundBinaryOp op)
    {
        op = BoundBinaryOp.IntAdd;
        if (operand == TypeKind.Int)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.IntAdd; return true;
                case "-": op = BoundBinaryOp.IntSub; return true;
                case "*": op = BoundBinaryOp.IntMul; return true;
                case "/": op = BoundBinaryOp.IntDiv; return true;
                case "%": op = BoundBinaryOp.IntRem; return true;
                case "==": op = BoundBinaryOp.IntEq; return true;
                case "!=": op = BoundBinaryOp.IntNe; return true;
                case "<": op = BoundBinaryOp.IntLt; return true;
                case "<=": op = BoundBinaryOp.IntLe; return true;
                case ">": op = BoundBinaryOp.IntGt; return true;
                case ">=": op = BoundBinaryOp.IntGe; return true;
            }
        }
        if (operand == TypeKind.Float)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.FloatAdd; return true;
                case "-": op = BoundBinaryOp.FloatSub; return true;
                case "*": op = BoundBinaryOp.FloatMul; return true;
                case "/": op = BoundBinaryOp.FloatDiv; return true;
                case "==": op = BoundBinaryOp.FloatEq; return true;
                case "!=": op = BoundBinaryOp.FloatNe; return true;
                case "<": op = BoundBinaryOp.FloatLt; return true;
                case "<=": op = BoundBinaryOp.FloatLe; return true;
                case ">": op = BoundBinaryOp.FloatGt; return true;
                case ">=": op = BoundBinaryOp.FloatGe; return true;
            }
        }
        if (operand == TypeKind.Bool)
        {
            switch (text)
            {
                case "==": op = BoundBinaryOp.BoolEq; return true;
                case "!=": op = BoundBinaryOp.BoolNe; return true;
                case "&&": op = BoundBinaryOp.BoolAnd; return true;
                case "||": op = BoundBinaryOp.BoolOr; return true;
            }
        }
        return false;
    }

    private BoundExpr? Unary(Node u, IlPos origin)
    {
        if (u.Sym != null && u.Sym.Builtin == "") return NoExpr("user operator");
        var t = u.A!.Type;
        if (t == null || u.Type == null || u.Type.Kind != t.Kind) return NoExpr("unary operand");
        BoundUnaryOp op;
        if (u.Text == "-" && t.Kind == TypeKind.Int) op = BoundUnaryOp.IntNeg;
        else if (u.Text == "-" && t.Kind == TypeKind.Float) op = BoundUnaryOp.FloatNeg;
        else if (u.Text == "!" && t.Kind == TypeKind.Bool) op = BoundUnaryOp.BoolNot;
        else return NoExpr("operator " + u.Text + " on " + t.Name);
        var e = Expr(u.A);
        if (e == null) return null;
        return new BoundUnary(op, e, u.Type, origin);
    }

    private BoundExpr? Conversion(Node conv, IlPos origin)
    {
        var from = conv.A!.Type;
        var to = conv.Type;
        if (from == null || to == null) return NoExpr("conversion");
        if (conv.Info == ConvKind.Identity)
        {
            // null to a reference type: the literal has the type of the place it goes to
            if (conv.A.Kind == NodeKind.NullLit && (to.Kind == TypeKind.String || IsObject(to))) return new BoundLiteral(new ConstValue(ConstKind.Null), to, origin);
            if (!IsPlain(to) || !SameType(from, to)) return NoExpr("conversion from " + from.Name + " to " + to.Name);
            return Expr(conv.A);
        }
        if (conv.Info == ConvKind.IntToFloat && from.Kind == TypeKind.Int && to.Kind == TypeKind.Float)
        {
            var inner = Expr(conv.A);
            if (inner == null) return null;
            // The conversion of a constant is the constant the binder folded
            if (inner is BoundLiteral lit) return new BoundLiteral(ConstValue.OfFloat((float)lit.Value.I), to, origin);
            return new BoundConversion(BoundConversionKind.IntToFloat, inner, to, origin);
        }
        return NoExpr("conversion " + conv.Info);
    }

    // The target of an assignment: a local, a field, or a static field
    private BoundExpr? Target(Node left)
    {
        var x = left;
        while (x.Kind == NodeKind.Paren && x.A != null) x = x.A;
        if (x.Kind != NodeKind.Name && x.Kind != NodeKind.Member) return NoExpr("assignment target " + x.Kind);
        var target = Expr(x);
        if (target == null) return null;
        if (target is BoundLocal local && local.Local.IsParam && local.Local.IsOut) return NoExpr("out parameter");
        return target;
    }

    private BoundExpr? Assign(Node assign, IlPos origin)
    {
        if (assign.Sym != null) return NoExpr("user operator");
        var target = Target(assign.A!);
        if (target == null) return null;
        var t = target.Type;
        if (assign.Text == "=")
        {
            var value = Expr(assign.B!);
            if (value == null) return null;
            if (!SameType(value.Type, t)) return NoExpr("assignment of " + value.Type.Name + " to " + t.Name);
            return new BoundAssign(target, value, t, origin);
        }
        string text = "";
        switch (assign.Text)
        {
            case "+=": text = "+"; break;
            case "-=": text = "-"; break;
            case "*=": text = "*"; break;
            case "/=": text = "/"; break;
            case "%=": text = "%"; break;
        }
        BoundBinaryOp op;
        if (text == "" || !OperatorOf(text, t.Kind, out op)) return NoExpr("assignment " + assign.Text + " on " + t.Name);
        var right = Expr(assign.B!);
        if (right == null) return null;
        if (right.Type.Kind != t.Kind) return NoExpr("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name);
        return new BoundCompoundAssign(op, target, right, t, origin);
    }

    // `x++` and `--x` as a statement: x = x + 1
    private BoundExpr? Step(Node step, IlPos origin)
    {
        var target = Target(step.A!);
        if (target == null) return null;
        var t = target.Type;
        bool up = step.Text == "++";
        if (t.Kind == TypeKind.Int) return new BoundCompoundAssign(up ? BoundBinaryOp.IntAdd : BoundBinaryOp.IntSub, target, new BoundLiteral(ConstValue.OfInt(1), t, origin), t, origin);
        if (t.Kind == TypeKind.Float) return new BoundCompoundAssign(up ? BoundBinaryOp.FloatAdd : BoundBinaryOp.FloatSub, target, new BoundLiteral(ConstValue.OfFloat(1f), t, origin), t, origin);
        return NoExpr("step on " + t.Name);
    }
}
