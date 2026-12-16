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
    // The labels of the program, for the text of what is found
    private readonly Labels _labels;

    private IlOrderCheck(Labels labels)
    {
        _labels = labels;
    }

    /// <summary>決まりに合わない所の説明を found に足す。</summary>
    public static void Check(ExportResult program, List<string> found)
    {
        var l = program.Labels;
        var done = program.Checked;
        var check = new IlOrderCheck(l);
        foreach (var c in program.Classes)
        {
            var owner = l.Name(c.Id) + ".";
            foreach (var f in c.Fields) check.Body(IlTypeCheck.Unchecked(done, f.Id, f.Init), owner + l.Name(f.Id), found);
            foreach (var m in c.Methods) check.Method(IlTypeCheck.Unchecked(done, m.Id, m.Body), m.ParameterDefaults, owner + l.Name(m.Id), found);
            foreach (var k in c.Ctors)
            {
                check.Method(IlTypeCheck.Unchecked(done, k.Id, k.Body), k.ParameterDefaults, owner + l.Name(k.Id), found);
                foreach (var a in k.BaseArgs) check.Body(a, owner + l.Name(k.Id), found);
            }
        }
        foreach (var s in program.Structs)
        {
            var owner = l.Name(s.Id) + ".";
            foreach (var f in s.Fields) check.Body(IlTypeCheck.Unchecked(done, f.Id, f.Init), owner + l.Name(f.Id), found);
            foreach (var f in s.StaticFields) check.Body(IlTypeCheck.Unchecked(done, f.Id, f.Init), owner + l.Name(f.Id), found);
            foreach (var m in s.Methods) check.Method(IlTypeCheck.Unchecked(done, m.Id, m.Body), m.ParameterDefaults, owner + l.Name(m.Id), found);
            foreach (var k in s.Ctors) check.Method(IlTypeCheck.Unchecked(done, k.Id, k.Body), k.ParameterDefaults, owner + l.Name(k.Id), found);
        }
        foreach (var f in program.Lambdas) check.Body(IlTypeCheck.Unchecked(done, f.Id, f.Body), l.Owner(f.Id) + "." + l.Name(f.Id), found);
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
            case IlCellLocal cell:
                if (cell.Init != null) Whole(cell.Init, s);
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
                    if (!(target is IlVar || target is IlCellVar)) _found.Add(_where + ": a call writes a place that is not a local: " + IlNodes.Dump(s, _labels));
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
            case IlLoop loop:
                Block(loop.Body);
                return;
            case IlScope scope:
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
        while (e is IlStructCopy copy) e = copy.E;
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
            case IlClone clone:
                Receiver(clone.E, at);
                return;
            // A check that is the whole value checks an expression that does nothing
            case IlNonNull check:
                Operand(check.E, at);
                return;
            case IlStaticCall call:
                foreach (var a in call.Args) Argument(a, at);
                return;
            // A method of a Random is called on the object, as a method of the program is
            case IlCall builtin:
                {
                    var takes = BuiltinTable.Row(builtin.Op).Params;
                    for (int i = 0; i < builtin.Args.Count; i++)
                    {
                        if (i == 0 && takes.Length > 0 && takes[0] == BuiltinParam.Random) Receiver(builtin.Args[0], at);
                        else Argument(builtin.Args[i], at);
                    }
                    return;
                }
        }
        foreach (var x in IlTyped.Children(e)) Argument(x, at);
    }

    // An argument of an operation: the variable the operation runs on (IlByRef), which the operation finds by the values that find it, or an operand
    private void Argument(IlExpr e, object at)
    {
        if (e is IlByRef variable) PlaceOperands(variable.Place, at);
        else Checked(e, at);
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

    // An expression that is not the whole value of a statement does nothing, and neither does anything inside it. A closure names a function of its own
    private void Operand(IlExpr e, object at)
    {
        if (e is IlVar || e is IlCellVar || e is IlLit || e is IlMakeClosure) return;
        if (IsOperation(e))
        {
            _found.Add(_where + ": an operation is not the whole value of a statement: " + IlNodes.Dump(e, _labels) + " in " + IlNodes.Dump(at, _labels));
            return;
        }
        foreach (var x in IlTyped.Children(e)) Operand(x, at);
    }

    // The values that find a place: the object a field is in (its check is the place's own), the collection and the index of an element.
    // A field of a struct is found where the struct is
    private void PlaceOperands(IlExpr place, object at)
    {
        if (place is IlIndex index)
        {
            Operand(index.Recv, at);
            Operand(index.Idx, at);
        }
        else if (place is IlField field)
        {
            if (IsStruct(field.Recv.Ty)) PlaceOperands(field.Recv, at);
            else Receiver(field.Recv, at);
        }
        else if (!(place is IlVar || place is IlCellVar || place is IlStaticField)) Operand(place, at);
    }

    private static IlExpr Unchecked(IlExpr recv)
    {
        return recv is IlNonNull check ? check.E : recv;
    }

    // A local (a captured one too), or a part of a struct that is in one
    private static bool IsLocal(IlExpr place)
    {
        if (place is IlVar || place is IlCellVar) return true;
        return place is IlField field && IsStruct(field.Recv.Ty) && IsLocal(field.Recv);
    }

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
            case IlClone:
            case IlNewList:
            case IlNewDict:
                return true;
            // A field read does nothing itself: what can fault is the check of its receiver, and the read of the place a struct it is a field of is in.
            // A field of a new object is read after the object is made
            case IlField field: return field.Recv is IlNonNull || field.Recv is IlNewObj && !IsStruct(field.Recv.Ty) || IsStruct(field.Recv.Ty) && (field.Recv is IlIndex || field.Recv is IlStaticField || field.Recv is IlField inner && IsOperation(inner));
            // A number taken out of an object, and a reference as a narrower type, fault on another type
            case IlNumericConvert convert: return convert.Unbox;
            case IlRefCast: return true;
            // The zero value of a struct is a value. A new struct is only its zero value: the constructors of a struct are functions (IlStaticCall)
            case IlNewObj made:
                return !IsStruct(made.Ty);
            case IlStaticCall:
                return true;
            // A built-in operation is one when its row says so (BuiltinTable)
            case IlCall call: return BuiltinTable.Row(call.Op).Effect == Effect.Operation;
            case IlLiftedBin lifted: return lifted.Op == IlLiftedOp.DivInt || lifted.Op == IlLiftedOp.RemInt;
        }
        return false;
    }
}
