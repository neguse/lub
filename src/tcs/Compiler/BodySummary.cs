using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>
/// body が generic な entity か type parameter を使う 1 か所。Pos は、その使い方について診断を出す位置: それを含む文の先頭 (body の先頭から。文の外なら node の位置)。
/// assemble は、木を読まずにこれだけを読んで、要る instance を作り、type argument ごとに形が無い使い方を断る。
/// </summary>
public interface GenericUse
{
    int Pos { get; }
}

/// <summary>body の node、local、宣言、pattern が持つ型で、type parameter か program が宣言した generic な型 (tuple は ValueTuple) を名指すもの。</summary>
public sealed record TypeUse(TypeSym Type, int Pos) : GenericUse;

/// <summary>
/// generic な型の member を型の上で名指すもの (OwnerArgs: その型の type argument)、または generic な method をその type argument (MethodArgs) で名指すもの。
/// On は、member を値の上で名指すときの値の型 (型の上で名指すときは null)。
/// </summary>
public sealed record EntityUse(Symbol Member, TypeSym? On, List<TypeSym>? OwnerArgs, List<TypeSym>? MethodArgs, int Pos) : GenericUse;

/// <summary>type parameter を名指す型どうしの変換 (null の literal の変換は除く)。</summary>
public sealed record ConvertUse(BoundConversionKind Kind, TypeSym From, TypeSym To, int Pos) : GenericUse;

/// <summary>`default(T)`。</summary>
public sealed record DefaultUse(TypeSym Type, int Pos) : GenericUse;

/// <summary>`new T()`。</summary>
public sealed record NewUse(TypeSym Type, int Pos) : GenericUse;

/// <summary>type parameter を名指す型の値の文字列。Called は `x.ToString()` と書いたもの。</summary>
public sealed record TextUse(TypeSym Type, bool Called, int Pos) : GenericUse;

/// <summary>type parameter の値の上で、制約の interface を通して呼ぶ member。</summary>
public sealed record ConstrainedCallUse(TypeSym On, Symbol Member, int Pos) : GenericUse;

/// <summary>type parameter を名指す型の値の `==` と `!=`。</summary>
public sealed record EqualityUse(TypeSym Type, int Pos) : GenericUse;

/// <summary>type parameter を名指す型の入力の pattern (`is`、switch)。</summary>
public sealed record PatternUse(TypeSym Input, int Pos) : GenericUse;

/// <summary>type parameter の入力の上の型の pattern の変数: 値を受け取れるかは type argument で決まる。</summary>
public sealed record PatternVariableUse(TypeSym Input, TypeSym Target, int Pos) : GenericUse;

/// <summary>要素の型が type parameter を名指す List か配列の `string.Join`。</summary>
public sealed record JoinUse(TypeSym Values, int Pos) : GenericUse;

/// <summary>
/// body の要約: assemble が木を読まずに要る instance を集め、type argument ごとの形を決めるための、body が使う generic な entity と type parameter、entry を名指すか、GC.Collect を呼ぶか。
/// 木から 1 度だけ求める (BoundBody.Summary)。
/// </summary>
public sealed class BodySummary
{
    // In the order the substitution of the body (Instantiator) meets them; a type the body has more than once is there once, where it is first
    public readonly List<GenericUse> Uses;
    // The binder's facts about the entry (BoundBody.EntryReferences, BoundBody.Collects), which assemble reads beside the uses
    public readonly List<EntryReference> EntryReferences;
    public readonly bool Collects;
    private bool _hashed;
    private Hash128 _hash;

    private BodySummary(List<GenericUse> uses, List<EntryReference> entryReferences, bool collects)
    {
        Uses = uses;
        EntryReferences = entryReferences;
        Collects = collects;
    }

    // The format of UsesHash: change it when what is hashed changes
    private const int Format = 3;

    /// <summary>H(Uses, EntryReferences, Collects): assemble が body から読むものの hash。必要なときに作る。</summary>
    public Hash128 UsesHash
    {
        get
        {
            if (!_hashed)
            {
                _hash = Hash();
                _hashed = true;
            }
            return _hash;
        }
    }

    private Hash128 Hash()
    {
        var h = new Hasher(Format);
        h.Int(Uses.Count);
        foreach (var u in Uses)
        {
            if (u is TypeUse type)
            {
                h.Int(0);
                h.Hash(type.Type.Id);
            }
            else if (u is EntityUse entity)
            {
                h.Int(1);
                Member(h, entity.Member);
                Maybe(h, entity.On);
                Types(h, entity.OwnerArgs);
                Types(h, entity.MethodArgs);
            }
            else if (u is ConvertUse conv)
            {
                h.Int(2);
                h.Int((int)conv.Kind);
                h.Hash(conv.From.Id);
                h.Hash(conv.To.Id);
            }
            else if (u is DefaultUse zero)
            {
                h.Int(3);
                h.Hash(zero.Type.Id);
            }
            else if (u is NewUse made)
            {
                h.Int(4);
                h.Hash(made.Type.Id);
            }
            else if (u is TextUse text)
            {
                h.Int(text.Called ? 6 : 5);
                h.Hash(text.Type.Id);
            }
            else if (u is ConstrainedCallUse call)
            {
                h.Int(7);
                h.Hash(call.On.Id);
                Member(h, call.Member);
            }
            else if (u is EqualityUse eq)
            {
                h.Int(8);
                h.Hash(eq.Type.Id);
            }
            else if (u is PatternUse pattern)
            {
                h.Int(9);
                h.Hash(pattern.Input.Id);
            }
            else if (u is PatternVariableUse variable)
            {
                h.Int(10);
                h.Hash(variable.Input.Id);
                h.Hash(variable.Target.Id);
            }
            else if (u is JoinUse join)
            {
                h.Int(11);
                h.Hash(join.Values.Id);
            }
            h.Int(u.Pos);
        }
        h.Int(EntryReferences.Count);
        foreach (var r in EntryReferences)
        {
            Member(h, r.Main);
            h.Int(r.Pos);
        }
        h.Int(Collects ? 1 : 0);
        return h.Finish();
    }

    private static void Member(Hasher h, Symbol m)
    {
        if (m.Id != null)
        {
            h.Int(1);
            h.Hash(m.Id.Hash);
        }
        else h.Int(0);
    }

    private static void Maybe(Hasher h, TypeSym? t)
    {
        if (t != null)
        {
            h.Int(1);
            h.Hash(t.Id);
        }
        else h.Int(0);
    }

    private static void Types(Hasher h, List<TypeSym>? list)
    {
        if (list == null)
        {
            h.Int(-1);
            return;
        }
        h.Int(list.Count);
        foreach (var t in list) h.Hash(t.Id);
    }

    /// <summary>木 body (binder が作った段の木) の要約。entryReferences と collects は、binder がその body について書いたこと。</summary>
    public static BodySummary Of(BoundBlock body, List<EntryReference> entryReferences, bool collects)
    {
        var walk = new UseWalk();
        walk.Block(body);
        return new BodySummary(walk.Uses, entryReferences, collects);
    }

    // Whether a type names a type parameter, or a generic type the program declares (a tuple is one: a ValueTuple), anywhere in it
    public static bool Generic(TypeSym t)
    {
        if (t.ContainsTypeParam() || t.Kind == TypeKind.Tuple) return true;
        if (t.Decl != null && t.Decl.TypeParams.Count > 0) return true;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (Generic(a)) return true;
            }
        }
        return t.Ret != null && Generic(t.Ret);
    }
}

// The walk of one tree that BodySummary.Of makes. It meets the types, the members and the operations of the tree in the order the substitution of a body
// (Instantiator) does, and records what the substitution reads: then making the instances in the order of the uses makes them in the order the substitution would.
// Each statement sets where the uses in it are reported, as in the substitution
public sealed class UseWalk
{
    public readonly List<GenericUse> Uses = new List<GenericUse>();
    // The types recorded so far (a type is recorded where it is first met)
    private HashSet<TypeSym>? _types;
    // The start of the statement being walked
    private int _at = BoundPos.None;

    // Where a use at the node position pos is reported: the statement it is in, or the node itself outside any
    private int At(int pos) => _at != BoundPos.None ? _at : pos;

    private void Type(TypeSym t)
    {
        if (t.Args == null && t.Ret == null && t.Kind != TypeKind.TypeParam || !BodySummary.Generic(t)) return;
        if (_types == null) _types = new HashSet<TypeSym>();
        if (!_types.Add(t)) return;
        Uses.Add(new TypeUse(t, At(BoundPos.None)));
    }

    private void Local(LocalSym l)
    {
        Type(l.Type);
    }

    // A member named on its type: of the closed type when its type is generic (ownerArgs are its type arguments as the body names them),
    // and closed with methodArgs when it is a generic method. Its type arguments are substituted where the use is made (they are not uses of their own)
    private void Static(Symbol s, List<TypeSym>? ownerArgs, List<TypeSym>? methodArgs, int pos)
    {
        bool closesOwner = s.Owner != null && s.Owner.TypeParams.Count > 0 && ownerArgs != null;
        bool closesMethod = methodArgs != null && s.TypeParams != null;
        if (closesOwner || closesMethod) Uses.Add(new EntityUse(s, null, closesOwner ? ownerArgs : null, closesMethod ? methodArgs : null, At(pos)));
    }

    // A generic method named on a value of the type on, with its type arguments
    private void OnValue(Symbol s, TypeSym on, List<TypeSym>? methodArgs, int pos)
    {
        if (methodArgs != null && s.TypeParams != null) Uses.Add(new EntityUse(s, on, null, methodArgs, At(pos)));
    }

    // ---- Statements ----

    public void Block(BoundBlock? block)
    {
        if (block == null) return;
        foreach (var s in block.Stats) Stat(s);
    }

    private void Stats(List<BoundStat> list)
    {
        foreach (var s in list) Stat(s);
    }

    private void Stat(BoundStat s)
    {
        var outer = _at;
        if (s.Pos != BoundPos.None) _at = s.Pos;
        StatAt(s);
        _at = outer;
    }

    private void StatAt(BoundStat s)
    {
        if (s is BoundExprStat stat) Expr(stat.E);
        else if (s is BoundLocalDecl decl)
        {
            Local(decl.Local);
            if (decl.Init != null) Expr(decl.Init);
            Type(decl.DeclaredType);
        }
        else if (s is BoundIf branch)
        {
            Expr(branch.Cond);
            Block(branch.Then);
            Block(branch.Else);
        }
        else if (s is BoundReturn ret)
        {
            if (ret.Value != null) Expr(ret.Value);
        }
        else if (s is BoundWhile loop)
        {
            Expr(loop.Cond);
            Block(loop.Body);
            Block(loop.Step);
        }
        else if (s is BoundDoWhile repeat)
        {
            Block(repeat.Body);
            Expr(repeat.Cond);
        }
        else if (s is BoundScope scope) Block(scope.Body);
        else if (s is BoundForeach each)
        {
            Local(each.Local);
            Expr(each.Collection);
            Block(each.Body);
        }
        else if (s is BoundDeconstruct multi)
        {
            foreach (var p in multi.Targets) Place(p);
            Block(multi.Before);
            foreach (var v in multi.Values) Expr(v);
        }
        else if (s is BoundSwitch sw)
        {
            Expr(sw.Input);
            if (sw.Input.Type.ContainsTypeParam()) Uses.Add(new PatternUse(sw.Input.Type, At(sw.Pos)));
            foreach (var section in sw.Sections)
            {
                foreach (var c in section.Cases) Case(c, sw.Input.Type);
                Block(section.Body);
            }
        }
    }

    private void Case(BoundCase c, TypeSym on)
    {
        Pattern(c.Pattern);
        if (c.Local != null) Local(c.Local);
        Variable(c.Pattern, c.Local, on);
        if (c.When != null) Expr(c.When);
    }

    // The variable of a type pattern on an input of a type parameter
    private void Variable(BoundPattern pattern, LocalSym? local, TypeSym on)
    {
        if (local == null || on.Kind != TypeKind.TypeParam || !(pattern is BoundTypePattern typed)) return;
        Uses.Add(new PatternVariableUse(on, typed.Target, At(typed.Pos)));
    }

    private void Pattern(BoundPattern p)
    {
        if (p is BoundConstPattern constant) Expr(constant.Value);
        else if (p is BoundRelationalPattern relational) Expr(relational.Value);
        else if (p is BoundTypePattern typed) Type(typed.Target);
        else if (p is BoundPropertyPattern property)
        {
            if (property.Target != null) Type(property.Target);
            foreach (var m in property.Members)
            {
                Type(m.Type);
                Pattern(m.Pattern);
            }
        }
        else if (p is BoundNotPattern negated) Pattern(negated.Pattern);
        else if (p is BoundAndPattern both)
        {
            Pattern(both.Left);
            if (both.Narrowed != null) Type(both.Narrowed);
            Pattern(both.Right);
        }
        else if (p is BoundOrPattern either)
        {
            Pattern(either.Left);
            Pattern(either.Right);
        }
    }

    // ---- Places ----

    private void Place(Place p)
    {
        if (p is LocalPlace read)
        {
            Local(read.Local);
            Type(read.Type);
        }
        else if (p is FieldPlace field)
        {
            Expr(field.Recv);
            Type(field.Type);
        }
        else if (p is StructFieldPlace part)
        {
            Expr(part.Recv);
            Type(part.Type);
        }
        else if (p is PropertyPlace property)
        {
            Type(property.Type);
            if (property.Recv == null) Static(property.Property, property.TypeArgs, null, property.Pos);
            else
            {
                Expr(property.Recv);
                if (property.Recv.Type.Kind == TypeKind.TypeParam) Uses.Add(new ConstrainedCallUse(property.Recv.Type, property.Property, At(property.Pos)));
            }
        }
        else if (p is StaticPlace stat)
        {
            Static(stat.Field, stat.TypeArgs, null, stat.Pos);
            Type(stat.Type);
        }
        else if (p is ElementPlace element)
        {
            Expr(element.Recv);
            Expr(element.Index);
            Type(element.Type);
        }
        else if (p is IndexerPlace indexed)
        {
            Expr(indexed.Recv);
            Expr(indexed.Index);
            Type(indexed.Type);
        }
        else if (p is DiscardPlace dropped) Type(dropped.Type);
        else if (p is ThisPlace structThis) Type(structThis.Type);
    }

    // ---- Expressions ----

    private void Exprs(List<BoundExpr> list)
    {
        foreach (var e in list) Expr(e);
    }

    private void Expr(BoundExpr e)
    {
        if (e is Place p)
        {
            Place(p);
            return;
        }
        if (e is BoundConst || e is ThisValue || e is BoundNewCollection) Type(e.Type);
        else if (e is BoundCall call)
        {
            if (call.Recv != null) Expr(call.Recv);
            Exprs(call.Args);
            Type(call.Type);
            if (call.Recv != null)
            {
                OnValue(call.Method, call.Recv.Type, call.TypeArgs, call.Pos);
                if (call.Recv.Type.Kind == TypeKind.TypeParam) Uses.Add(new ConstrainedCallUse(call.Recv.Type, call.Method, At(call.Pos)));
            }
            else Static(call.Method, call.OwnerArgs, call.TypeArgs, call.Pos);
        }
        else if (e is BoundBinary binary)
        {
            if (binary.Op == BoundBinaryOp.StringConcat)
            {
                ConcatOperand(binary.L);
                ConcatOperand(binary.R);
            }
            else
            {
                Expr(binary.L);
                Expr(binary.R);
            }
            Type(binary.Type);
            if (binary.L.Type.ContainsTypeParam() && IsEquality(binary.Op)) Uses.Add(new EqualityUse(binary.L.Type, At(binary.Pos)));
        }
        else if (e is BoundConversion conv) Conversion(conv);
        else if (e is BoundCoalesce either)
        {
            Expr(either.L);
            Expr(either.R);
            Type(either.Type);
        }
        else if (e is BoundAssign assign)
        {
            Place(assign.Target);
            Expr(assign.Value);
            Type(assign.Type);
        }
        else if (e is BoundNonNull check)
        {
            Expr(check.E);
            Type(check.Type);
        }
        else if (e is BoundConditional choice)
        {
            Expr(choice.Cond);
            Expr(choice.WhenTrue);
            Expr(choice.WhenFalse);
            Type(choice.Type);
        }
        else if (e is BoundBuiltinMember member)
        {
            Expr(member.Recv);
            Type(member.Type);
        }
        else if (e is BoundBuiltinCall builtin)
        {
            if (builtin.Recv != null) Expr(builtin.Recv);
            Exprs(builtin.Args);
            Type(builtin.Type);
            if (builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.TypeParam) Uses.Add(new ConstrainedCallUse(builtin.Recv.Type, builtin.Method, At(builtin.Pos)));
            if ((builtin.Method.Builtin == "String.Join" || builtin.Method.Builtin == "String.JoinAny") && builtin.Args.Count == 2 && builtin.Args[1].Type.ContainsTypeParam())
                Uses.Add(new JoinUse(builtin.Args[1].Type, At(builtin.Pos)));
        }
        else if (e is BoundUnary unary)
        {
            Expr(unary.E);
            Type(unary.Type);
        }
        else if (e is BoundNew made)
        {
            Exprs(made.Args);
            Type(made.Type);
            if (made.Type.Kind == TypeKind.TypeParam) Uses.Add(new NewUse(made.Type, At(made.Pos)));
        }
        else if (e is BoundOutCall outs)
        {
            Expr(outs.Call);
            foreach (var o in outs.Outs) Place(o);
            Type(outs.Type);
        }
        else if (e is BoundRecord record) Exprs(record.Values);
        else if (e is BoundHostOperator computed) Exprs(computed.Operands);
        else if (e is BoundWith copied)
        {
            Expr(copied.Src);
            Exprs(copied.Values);
            Type(copied.Type);
        }
        else if (e is BoundItems items)
        {
            Exprs(items.Items);
            Type(items.Type);
        }
        else if (e is BoundEntries pairs)
        {
            Exprs(pairs.Pairs);
            Type(pairs.Type);
        }
        else if (e is BoundListCopy copy)
        {
            Expr(copy.Source);
            Type(copy.Type);
        }
        else if (e is BoundNewArray array)
        {
            Expr(array.Length);
            Type(array.Type);
        }
        else if (e is BoundLifted lifted)
        {
            Expr(lifted.L);
            Expr(lifted.R);
            Type(lifted.Type);
        }
        else if (e is BoundLiftedUnary lone)
        {
            Expr(lone.E);
            Type(lone.Type);
        }
        else if (e is BoundFormat format) Expr(format.E);
        else if (e is BoundInterpolation text) Exprs(text.Parts);
        else if (e is BoundInterpHole hole) InterpHole(hole);
        else if (e is BoundCompoundAssign compound)
        {
            Place(compound.Target);
            if (compound.Op == BoundBinaryOp.StringConcat) ConcatOperand(compound.Value);
            else Expr(compound.Value);
            Type(compound.Type);
            if (compound.Operator != null)
            {
                var target = compound.Target.Type.Kind == TypeKind.Nullable ? compound.Target.Type.Elem : compound.Target.Type;
                Static(compound.Operator, target.Args, null, compound.Pos);
            }
        }
        else if (e is BoundTypeTest test)
        {
            Expr(test.E);
            Type(test.Target);
        }
        else if (e is BoundLambda function)
        {
            foreach (var param in function.Params) Local(param);
            Block(function.Body);
            Type(function.Type);
        }
        else if (e is BoundMethodGroup group)
        {
            Static(group.Method, group.OwnerArgs, group.TypeArgs, group.Pos);
            Type(group.Type);
        }
        else if (e is BoundTuple tuple)
        {
            Exprs(tuple.Items);
            Type(tuple.Type);
        }
        else if (e is BoundDefault zero)
        {
            Type(zero.Type);
            if (zero.Type.ContainsTypeParam()) Uses.Add(new DefaultUse(zero.Type, At(zero.Pos)));
        }
        else if (e is BoundCopy own)
        {
            Expr(own.E);
            Type(own.Type);
        }
        else if (e is PlaceArg arg) Place(arg.Place);
        else if (e is BoundInvoke invoke)
        {
            Expr(invoke.Callee);
            Exprs(invoke.Args);
            Type(invoke.Type);
        }
        else if (e is BoundSequence seq)
        {
            Stats(seq.Before);
            Expr(seq.Value);
            Type(seq.Type);
        }
        else if (e is BoundIsPattern matched)
        {
            Expr(matched.Input);
            if (matched.Input.Type.ContainsTypeParam()) Uses.Add(new PatternUse(matched.Input.Type, At(matched.Pos)));
            Pattern(matched.Pattern);
            if (matched.Local != null) Local(matched.Local);
            Variable(matched.Pattern, matched.Local, matched.Input.Type);
        }
        else if (e is BoundSwitchExpr sx)
        {
            Expr(sx.Input);
            if (sx.Input.Type.ContainsTypeParam()) Uses.Add(new PatternUse(sx.Input.Type, At(sx.Pos)));
            foreach (var arm in sx.Arms)
            {
                Case(arm.Case, sx.Input.Type);
                Expr(arm.Value);
            }
            Type(sx.Type);
        }
        else if (e is BoundConditionalAccess access) ConditionalAccess(access);
        else if (e is BoundObjectInit created) ObjectInit(created);
    }

    // `r?.rest`: the hole and r are a statement of their own, at the position of r (desugar declares the hole there), and rest is in the statement around
    private void ConditionalAccess(BoundConditionalAccess access)
    {
        var outer = _at;
        if (access.Recv.Pos != BoundPos.None) _at = access.Recv.Pos;
        Local(access.Hole);
        Expr(access.Recv);
        _at = outer;
        Expr(access.WhenNotNull);
        Type(access.Type);
    }

    // An object with an initializer: the hole and the new object are a statement of their own, at the position of the object (desugar declares the hole there),
    // then the statements that write its members
    private void ObjectInit(BoundObjectInit created)
    {
        var outer = _at;
        if (created.Source.Pos != BoundPos.None) _at = created.Source.Pos;
        Local(created.Hole);
        Expr(created.Source);
        _at = outer;
        Stats(created.Inits);
        Type(created.Type);
    }

    // A hole of an interpolated string, with the text desugar makes of its value (Conversions.TextFor). An object whose type declares ToString() is held in a temporary,
    // a statement at the position of the value; the text of a value whose type names a type parameter is decided by its argument
    private void InterpHole(BoundInterpHole hole)
    {
        var value = hole.Value;
        var t = value.Type;
        bool declared = hole.Format == "" && BoundTypes.ToStringOf(t) != null;
        if (declared && !t.IsValueType)
        {
            var outer = _at;
            if (value.Pos != BoundPos.None) _at = value.Pos;
            Type(t);
            Expr(value);
            _at = outer;
            return;
        }
        Expr(value);
        if (declared) Type(t);
        else if (hole.Format == "" && t.ContainsTypeParam()) Uses.Add(new TextUse(t, false, At(hole.Pos)));
    }

    // An operand of a concatenation: the text of a value of a type parameter is decided by its argument (Instantiator.ConcatOperand)
    private void ConcatOperand(BoundExpr operand)
    {
        if (operand is BoundConversion conv && conv.Kind == BoundConversionKind.HeldToText && conv.E.Type.Kind == TypeKind.TypeParam)
        {
            Expr(conv.E);
            Uses.Add(new TextUse(conv.E.Type, false, At(conv.Pos)));
            return;
        }
        Expr(operand);
    }

    // A conversion from or to a type that names a type parameter is decided by the argument (Instantiator.Conversion)
    private void Conversion(BoundConversion conv)
    {
        // `x.ToString()` on a value of a type parameter
        if (conv.Kind == BoundConversionKind.HeldToText && conv.E is BoundNonNull marked && marked.E.Type.Kind == TypeKind.TypeParam)
        {
            Expr(marked.E);
            Uses.Add(new TextUse(marked.E.Type, true, At(conv.Pos)));
            return;
        }
        Expr(conv.E);
        Type(conv.Type);
        if (!conv.E.Type.ContainsTypeParam() && !conv.Type.ContainsTypeParam()) return;
        // null is a value of the type of a cast, whatever the argument
        if (conv.E is BoundConst none && none.Value.Kind == ConstKind.Null) return;
        if (conv.Kind == BoundConversionKind.HeldToText || conv.Kind == BoundConversionKind.EnumToText) Uses.Add(new TextUse(conv.E.Type, false, At(conv.Pos)));
        else Uses.Add(new ConvertUse(conv.Kind, conv.E.Type, conv.Type, At(conv.Pos)));
    }


    private static bool IsEquality(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.RefEq || op == BoundBinaryOp.RefNe || op == BoundBinaryOp.RecordEq || op == BoundBinaryOp.RecordNe
            || op == BoundBinaryOp.ValueEq || op == BoundBinaryOp.ValueNe;
    }
}
