using System.Collections.Generic;

namespace Tcs;

/// <summary>export した IL が operand を評価する順に依らないことの検査 (il-spec §4)。
/// 何かをする node (program の code を走らせる、何かを書く、identity のある object を作る、fault しうる) を operation と呼ぶ。
/// 文は operation を高々 1 つ行う。operation が現れるのは、文の値の全体 (local の初期値、local への代入の値、return の値、式文) としてだけで、operation の operand と、ほかのすべての式 (条件、loop の範囲、object や要素への代入の値) は何もしない。
/// object の field と要素への代入、out を持つ呼び出しは、文そのものが operation である。受け手の null の検査 (IlNonNull) は、それを受ける operation 自身のものである。
/// backend は文を 1 つずつ写し、式の中で順を決めることが無い。body を作る段 (Compiler/Order.cs) の出口の形を IL の上で確かめるので、bound tree を通らずに作った IL も同じ決まりに従う。</summary>
public sealed class IlOrderCheck
{
    private string _where = "";
    private List<string> _found = new List<string>();

    /// <summary>決まりに合わない所の説明を found に足す。</summary>
    public static void Check(ExportResult program, List<string> found)
    {
        var check = new IlOrderCheck();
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

    // A body is a block of statements, or one expression that is the whole value of what it initializes
    private void Body(object? body, string where, List<string> found)
    {
        if (body == null) return;
        _where = where;
        _found = found;
        if (body is IlBlock block) Block(block);
        else if (body is IlExpr value) Whole(value, body);
    }

    private void Block(IlBlock block)
    {
        foreach (var s in block.Stats) Stat(s);
    }

    private void Stat(IlStat s)
    {
        switch (s)
        {
            case IlLocal local:
                if (local.Init != null) Whole(local.Init, s);
                return;
            case IlTemp temp:
                Whole(temp.Init, s);
                return;
            case IlAssign assign:
                // A local takes the value of an operation as it is made. A write to any other place is the operation of the statement
                if (IsLocal(assign.Target)) Whole(assign.Value, s);
                else
                {
                    PlaceOperands(assign.Target, s);
                    Operand(assign.Value, s);
                }
                return;
            case IlCallStat call:
                Whole(call.Call, s);
                return;
            case IlCallOut call:
                foreach (var target in call.Targets)
                {
                    if (!(target is IlVar)) _found.Add(_where + ": a call writes a place that is not a local: " + IlNodes.Dump(s));
                }
                Whole(call.Call, s);
                return;
            case IlReturn ret:
                if (ret.Value != null) Whole(ret.Value, s);
                return;
            case IlIf branch:
                foreach (var arm in branch.Arms)
                {
                    Operand(arm.Cond, s);
                    Block(arm.Body);
                }
                if (branch.Else != null) Block(branch.Else);
                return;
            case IlWhile loop:
                Operand(loop.Cond, s);
                Block(loop.Body);
                if (loop.Trailer != null) Block(loop.Trailer);
                return;
            case IlNumericFor loop:
                Operand(loop.Start, s);
                Operand(loop.Limit, s);
                Block(loop.Body);
                return;
            case IlForeachList each:
                Operand(each.Coll, s);
                Block(each.Body);
                return;
            case IlForeachDict each:
                Operand(each.Coll, s);
                Block(each.Body);
                return;
            case IlForeachRunes each:
                Operand(each.Str, s);
                Block(each.Body);
                return;
            case IlDo scope:
                Block(scope.Body);
                return;
            case IlLabeled labeled:
                Block(labeled.Body);
                return;
        }
    }

    // The whole value of a statement: one operation whose operands do nothing, or an expression that does nothing. The copy of a struct is of the value the operation gives
    private void Whole(IlExpr e, object at)
    {
        while (true)
        {
            if (e is IlParen p) e = p.E;
            else if (e is IlStructCopy copy) e = copy.E;
            else break;
        }
        if (!IsOperation(e))
        {
            Operand(e, at);
            return;
        }
        switch (e)
        {
            // The read of a field: the operands are the values that find the place it is in
            case IlField field:
                PlaceOperands(field, at);
                return;
            case IlInvoke invoke:
                Receiver(invoke.Recv, at);
                foreach (var a in invoke.Args) Checked(a, at);
                return;
            case IlWith with:
                Receiver(with.Src, at);
                foreach (var o in with.Overrides) Checked(o.Value, at);
                return;
            // A check that is the whole value checks an expression that does nothing
            case IlNonNull check:
                Operand(check.E, at);
                return;
            // A method of a struct is called on the variable the struct is in: the operands are the values that find the variable
            case IlStaticCall call:
                for (int i = 0; i < call.Args.Count; i++)
                {
                    if (i == 0 && IsVariable(call.Args[0])) PlaceOperands(call.Args[0], at);
                    else Checked(call.Args[i], at);
                }
                return;
            case IlCall builtin:
                for (int i = 0; i < builtin.Args.Count; i++)
                {
                    if (i == 0 && IsVariable(builtin.Args[0])) PlaceOperands(builtin.Args[0], at);
                    else Checked(builtin.Args[i], at);
                }
                return;
        }
        foreach (var x in IlTyped.Children(e)) Checked(x, at);
    }

    // An operand of an operation: an expression that does nothing, or the check of one for null, which is the operation's own
    private void Checked(IlExpr e, object at)
    {
        Operand(Unchecked(e), at);
    }

    // The receiver of a read or of a call: an operand, or the new object itself (it is made, and then the operation runs on it)
    private void Receiver(IlExpr e, object at)
    {
        var recv = Unchecked(e);
        if (recv is IlNewObj made && !IsStruct(made.Ty))
        {
            foreach (var a in made.Args) Operand(a, at);
            return;
        }
        Operand(recv, at);
    }

    // An expression that is not the whole value of a statement does nothing, and neither does anything inside it. The body of a function value is a body of its own
    private void Operand(IlExpr e, object at)
    {
        if (e is IlVar || e is IlLit) return;
        if (e is IlClosure closure)
        {
            if (closure.Body != null) Block(closure.Body);
            if (closure.ExprBody != null) Whole(closure.ExprBody, closure);
            return;
        }
        if (IsOperation(e))
        {
            _found.Add(_where + ": an operation is not the whole value of a statement: " + IlNodes.Dump(e) + " in " + IlNodes.Dump(at));
            return;
        }
        foreach (var x in IlTyped.Children(e)) Operand(x, at);
    }

    // The values that find a place: the object a field is in (its check is the place's own), the collection and the index of an element
    private void PlaceOperands(IlExpr place, object at)
    {
        if (place is IlParen p) PlaceOperands(p.E, at);
        else if (place is IlIndex index)
        {
            Operand(index.Recv, at);
            Operand(index.Idx, at);
        }
        else if (place is IlField field)
        {
            if (IsStruct(field.Recv.Ty) && IsVariable(field.Recv)) PlaceOperands(field.Recv, at);
            else Receiver(field.Recv, at);
        }
        else if (!(place is IlVar || place is IlStaticField)) Operand(place, at);
    }

    private static IlExpr Unchecked(IlExpr recv)
    {
        return recv is IlNonNull check ? check.E : recv;
    }

    // A local, or a part of a struct that is in one
    private static bool IsLocal(IlExpr place)
    {
        if (place is IlParen p) return IsLocal(p.E);
        if (place is IlVar) return true;
        return place is IlField field && IsStruct(field.Recv.Ty) && IsLocal(field.Recv);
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

    private static IlType Plain(IlType t) => t.IsAnnotation ? t.Elem : t;

    private static bool IsStruct(IlType? t)
    {
        return t != null && (t.Kind == IlTypeKind.Struct || t.Kind == IlTypeKind.KeyValuePair);
    }

    /// <summary>e が operation か: e 自身が program の code を走らせる、何かを書く、identity のある object を作る、fault しうる。operand がすることは数えない。</summary>
    public static bool IsOperation(IlExpr e)
    {
        switch (e)
        {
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
            case IlNewList:
            case IlArrayOf:
            case IlNewDict:
            case IlNewRecord:
                return true;
            // A field read does nothing itself: what can fault is the check of its receiver, and the read of the place a struct it is a field of is in.
            // A field of a new object is read after the object is made
            case IlField field: return field.Recv is IlNonNull || field.Recv is IlNewObj && !IsStruct(field.Recv.Ty) || IsStruct(field.Recv.Ty) && (field.Recv is IlIndex || field.Recv is IlStaticField || field.Recv is IlField inner && IsOperation(inner));
            // A number taken out of an object, and a reference as a narrower type, fault on another type
            case IlNumericConvert convert: return convert.Unbox;
            case IlRefCast: return true;
            // The zero value of a struct is a value
            case IlNewObj made:
                return !(made.Ctor.Name == "new" && IsStruct(made.Ty));
            // The equality of two structs compares their fields
            case IlStaticCall stat: return stat.Callee.Name != "op_Equality";
            case IlCall call: return !IsQuiet(call.Callee);
            case IlLiftedBin lifted: return lifted.Op == IlLiftedOp.DivInt || lifted.Op == IlLiftedOp.RemInt;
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
            case "__tcs_fmod":
            case "__tcs_refeq":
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
}
