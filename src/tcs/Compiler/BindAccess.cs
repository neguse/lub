using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// Names, member accesses and element accesses as values: what Lookup finds, read. A local is a LocalPlace, a field a FieldPlace on its receiver (`this` for a simple name),
// a property with accessors a PropertyPlace, a constant its value; a type, a namespace and methods are operands that are not values (BinderState).
// `a?.b` starts a chain (BoundChain), and a member, an element or a call on a chain goes on with it.
public sealed class AccessBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    public AccessBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // What the name or the member access bound last found, and for a member what it was found on (the receiver as a value: inside a chain, what the chain holds).
    // The target of an assignment is checked against these (Lvalues)
    public Found Last;
    public Operand LastRecv;

    private Operand No(string what, TypeSym type, int origin, ConstValue? c)
    {
        _b.Refuse(what, type);
        return new Operand(new BoundBad(type, origin), type, c);
    }

    // ---- Names ----

    public Operand Name(NameSyntax e, int origin)
    {
        var f = _b.Lookup.Name(e);
        Last = f;
        return NameValue(e, f, origin);
    }

    private Operand NameValue(NameSyntax id, Found f, int origin)
    {
        var type = f.Type;
        switch (f.Kind)
        {
            case RefKind.Type:
                _b.UseOfHost(id, null, type, 0);
                return new Operand(new BoundTypeName(type, origin), type, null);
            case RefKind.Namespace: return new Operand(new BoundNamespace(id.Name, type, origin), type, null);
            case RefKind.MethodGroup: return new Operand(new BoundMethods(id, null, null, f.Cands!, f.Extension, type, origin), type, null);
            case RefKind.Error:
            case RefKind.None:
                return _b.Bad(type, origin);
        }
        var s = f.Sym;
        if (IsConstant(s)) return new Operand(Constant(s!, type, origin), type, f.Const);
        if (RefusedWhereDeclared(f, type)) return _b.Bad(type, origin);
        if (!IsPlain(type)) _b.Refuse("name of type " + type.Name, type);
        // A const local is a local the program never writes. An out parameter is a local the body writes before it returns
        if (f.Kind == RefKind.Local) return new Operand(_b.Lvalues.Local(f.Local!, type, origin), type, f.Const);
        if (f.Kind == RefKind.EnumMember && s != null && _b.Consts.Constant(s) != null) return new Operand(new BoundConst(ConstValue.OfInt(_b.Consts.Constant(s)!.I), type, origin), type, f.Const);
        if (f.Kind == RefKind.Field || f.Kind == RefKind.Property)
        {
            if (f.Kind == RefKind.Property && IsAccessed(s))
            {
                if (s!.IsStatic) return new Operand(_b.Lvalues.Property(null, s, Conversions.OwnerArgs(s, null), type, origin), type, f.Const);
                if (s.Owner!.IsInterface) return No(NotStorage(s), type, origin, f.Const);
                return new Operand(_b.Lvalues.Property(_b.Lvalues.This(s.Owner.SelfType(), origin), s, null, type, origin), type, f.Const);
            }
            if (IsEventOfInterface(s!)) return EventOfInterface(origin);
            if (!IsStorage(s)) return No(NotStorage(s), type, origin, f.Const);
            if (s!.IsStatic) return new Operand(_b.Lvalues.Static(s, Conversions.OwnerArgs(s, null), type, origin), type, f.Const);
            return new Operand(_b.Lvalues.Field(_b.Lvalues.This(s.Owner!.SelfType(), origin), s, type, origin), type, f.Const);
        }
        return No("name", type, origin, f.Const);
    }

    // A const field (not an enum member) whose value is known: a name of it is its value
    private bool IsConstant(Symbol? s)
    {
        return s != null && s.IsConst && s.Kind != SymKind.EnumMember && _b.Consts.Constant(s) != null;
    }

    // What a name or a member found was refused where it is declared, so the name has no node and refuses nothing more: a const field of the program
    // whose value the constants pass did not find (it reported why: the error or the refusal in the initializer, CS0133, CS0110), and a variable or a member
    // of type long, which the type table refuses where a long comes into the program (the type written, the literal, the arithmetic that gives one).
    // What a --ref declaration or a library declares was not refused there, and is refused where the program names it
    private bool RefusedWhereDeclared(Found f, TypeSym type)
    {
        var s = f.Sym;
        if (f.Kind == RefKind.Local) return type.Kind == TypeKind.Long;
        if (s == null || s.Decl == null || s.Builtin != "") return false;
        var file = _c.File(s.Decl.Value);
        if (file.IsRef || file.IsLibrary) return false;
        if (s.IsConst && s.Kind == SymKind.Field) return _b.Consts.Constant(s) == null;
        return type.Kind == TypeKind.Long;
    }

    // A const field is its value: an int, a float, a bool or a string
    private BoundExpr Constant(Symbol s, TypeSym type, int origin)
    {
        var c = _b.Consts.Constant(s)!;
        if (s.Type.Kind == type.Kind)
        {
            if ((type.Kind == TypeKind.Int || type.Kind == TypeKind.Char || type.Kind == TypeKind.Byte) && c.Kind == ConstKind.Int) return new BoundConst(c, type, origin);
            if (IsFloat(type) && c.Kind == ConstKind.Float) return new BoundConst(c, type, origin);
            // A float const written as an integer
            if (IsFloat(type) && c.Kind == ConstKind.Int) return new BoundConst(Constants.Fold(Constants.Implicit, c, TypeSym.IntType, TypeSym.FloatType, _b, null)!, type, origin);
            if ((type.Kind == TypeKind.UInt || type.Kind == TypeKind.Short) && c.Kind == ConstKind.Int) return new BoundConst(c, type, origin);
            if (type.Kind == TypeKind.Bool && c.Kind == ConstKind.Bool) return new BoundConst(c, type, origin);
            if (type.Kind == TypeKind.String && c.Kind == ConstKind.String) return new BoundConst(c, type, origin);
        }
        _b.Refuse("const of type " + s.Type.Name);
        return new BoundBad(type, origin);
    }

    // ---- Members ----

    public Operand Member(MemberAccessSyntax e, int origin)
    {
        // The receiver is bound in a trial: when it is read as its type (ColorColor), what binding it as a value reported (CS0120 for an instance member in a static context) is not
        var outer = _b.BeginTrial();
        var recv = _b.Exprs.Synthesize(e.Receiver, true);
        _b.EndTrial(outer, !ColorColor(e, recv));
        return MemberOn(e, recv, origin);
    }

    // The Color Color rule (C# §12.8.7.2): a name whose value has a type of the same name, which has a static member of the name accessed, is that type
    private static bool ColorColor(MemberAccessSyntax e, Operand recv)
    {
        var rt = recv.Type;
        return !e.Conditional && e.Receiver is NameSyntax recvName && !(recv.E is BoundTypeName) && !(recv.E is BoundNamespace) && rt.Decl != null && rt.Decl.Name == recvName.Name
            && Lookup.IsStaticMemberOf(rt.Decl, e.Name);
    }

    // The member access e on its receiver, which is bound
    public Operand MemberOn(MemberAccessSyntax e, Operand recv, int origin)
    {
        var recvNode = e.Receiver;
        string name = e.Name;
        if (e.Conditional) return ConditionalMember(e, recv, origin);
        var rt = recv.Type;
        // A name that is missing (`System.`, which the parser reported) names nothing in a namespace, as in a type (Lookup.Member)
        if (name == "" && recv.E is BoundNamespace)
        {
            Last = new Found(RefKind.Error, TypeSym.ErrorType);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        if (recv.E is BoundNamespace && (recvNode is NameSyntax || recvNode is MemberAccessSyntax))
        {
            string ns = Lookup.NamespaceText(recvNode);
            var inside = _b.Lookup.InNamespace(e, ns, name);
            Last = inside;
            _b.UseOfHost(e, null, inside.Kind == RefKind.Type ? inside.Type : null, 0);
            if (inside.Kind == RefKind.Type) return new Operand(new BoundTypeName(inside.Type, origin), inside.Type, null);
            return new Operand(new BoundNamespace(ns + "." + name, inside.Type, origin), inside.Type, null);
        }
        if (rt.IsError)
        {
            var none = _b.Lookup.OfBclType(e, rt, name);
            Last = none;
            return _b.Bad(none.Type, origin);
        }
        if (ColorColor(e, recv))
        {
            // For a value whose type has the same name as the value, static members of the type are looked up from the type
            recv = new Operand(new BoundTypeName(rt, recv.E.Pos), rt, null);
        }
        bool isStatic = recv.E is BoundTypeName;
        var chain = BinderState.Chain(recv.E);
        // Inside a chain the member is looked up on what the chain holds (the type before it is lifted)
        var on = chain != null ? new Operand(chain.Inner, chain.InnerType, null) : recv;
        var found = _b.Lookup.Member(e, recv.Type, on.Type, name, isStatic);
        Last = found;
        LastRecv = on;
        var value = MemberValue(e, found, on, isStatic, chain, origin);
        return chain != null ? Continue(chain, value) : value;
    }

    // a?.b: null if the receiver is null. A value-type member becomes T?
    private Operand ConditionalMember(MemberAccessSyntax e, Operand recv, int origin)
    {
        var rt = recv.Type;
        if (rt.IsError)
        {
            Last = new Found(RefKind.None, TypeSym.ErrorType);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        if (!rt.IsNullable) Error("CS0023", "Operator '?' cannot be applied to operand of type '" + rt.Display() + "'", e);
        var inner = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
        var found = _b.Lookup.Member(e, recv.Type, inner, e.Name, false);
        var chain = BinderState.Chain(recv.E);
        var receiver = chain != null ? chain.Inner : _b.Val(recv, e.Receiver);
        if (chain == null) chain = new BoundChain(receiver, receiver.Type, _b.ChainPos);
        var held = Hold(chain, receiver);
        var on = new Operand(held, held.Type, null);
        Last = found;
        LastRecv = on;
        return Continue(chain, MemberValue(e, found, on, false, chain, origin));
    }

    // A `?.` of the chain: its receiver is evaluated once into a hole, which what follows reads. Gives the receiver for what follows (of a `T?`: the value it has)
    public BoundExpr Hold(BoundChain chain, BoundExpr receiver)
    {
        var rt = receiver.Type;
        if (!IsReference(rt) && !IsNullable(rt)) _b.Refuse("conditional access on " + rt.Name);
        var hole = _b.TempLocal(rt);
        BoundExpr on = _b.Lvalues.Local(hole, rt, receiver.Pos);
        if (IsNullable(rt)) on = Conversions.FromNullable(on, rt.Elem, chain.At);
        chain.Recvs.Add(receiver);
        chain.Holes.Add(hole);
        chain.Inner = on;
        chain.InnerType = on.Type;
        return on;
    }

    // What follows a `?.` is part of its chain: the chain now gives value (its type is lifted: a value type becomes `T?`). Methods stay methods, named on the chain
    public Operand Continue(BoundChain chain, Operand value)
    {
        if (value.E is BoundMethods) return value;
        chain.Inner = value.E;
        chain.InnerType = value.Type;
        return new Operand(chain, ExprBinder.Lift(_c.Interner, value.Type), value.Const);
    }

    // The member found, read on the receiver on. chain: the chain the receiver is in (the methods found are named on it)
    private Operand MemberValue(MemberAccessSyntax ma, Found f, Operand on, bool isStatic, BoundChain? chain, int origin)
    {
        var type = f.Type;
        switch (f.Kind)
        {
            case RefKind.Type:
                _b.UseOfHost(ma, null, type, 0);
                return new Operand(new BoundTypeName(type, origin), type, null);
            case RefKind.MethodGroup: return new Operand(new BoundMethods(ma, chain != null ? chain : on.E, on.Type, f.Cands!, f.Extension, type, origin), type, null);
            case RefKind.Namespace:
            case RefKind.Error:
            case RefKind.None:
                return _b.Bad(type, origin);
        }
        var s = f.Sym;
        var recvNode = ma.Receiver;
        if (IsConstant(s)) return new Operand(Constant(s!, type, origin), type, f.Const);
        if (RefusedWhereDeclared(f, type)) return _b.Bad(type, origin);
        if (!IsPlain(type)) _b.Refuse("member of type " + type.Name, type);
        if (s != null && s.Kind == SymKind.EnumMember && _b.Consts.Constant(s) != null) return new Operand(new BoundConst(ConstValue.OfInt(_b.Consts.Constant(s)!.I), type, origin), type, f.Const);
        if (s != null && s.Builtin != "") return new Operand(BuiltinMember(ma, f, s, on, isStatic, origin), type, f.Const);
        if (f.Kind != RefKind.Field && f.Kind != RefKind.Property || s == null) return No("member", type, origin, f.Const);
        if (f.Kind == RefKind.Property && IsAccessed(s))
        {
            if (s.IsStatic) return new Operand(_b.Lvalues.Property(null, s, Conversions.OwnerArgs(s, on.Type), type, origin), type, f.Const);
            if (!IsReceiver(on.Type)) _b.Refuse("member receiver");
            return new Operand(_b.Lvalues.Property(_b.Val(on, recvNode), s, null, type, origin), type, f.Const);
        }
        // An element of a tuple is its field ItemN, whatever name the tuple type gives it
        bool element = s.Kind == SymKind.Field && s.Owner == null && !s.IsStatic && on.Type.Kind == TypeKind.Tuple;
        if (IsEventOfInterface(s)) return EventOfInterface(origin);
        if (!element && !IsStorage(s)) return No(NotStorage(s), type, origin, f.Const);
        if (s.IsStatic) return new Operand(_b.Lvalues.Static(s, Conversions.OwnerArgs(s, on.Type), type, origin), type, f.Const);
        if (!(IsObject(on.Type) && on.Type.Kind == TypeKind.Class || IsStruct(on.Type))) _b.Refuse("member receiver");
        var recv = _b.Val(on, recvNode);
        if (recv.Type.Canon != on.Type.Canon) _b.Refuse("member receiver of " + recv.Type.Name);
        return new Operand(_b.Lvalues.Field(recv, s, type, origin), type, f.Const);
    }

    // An event of an interface, which the declaration table refused: what a use of it gives is an error that is not reported
    private static bool IsEventOfInterface(Symbol s) => s.IsEvent && s.Owner != null && s.Owner.IsInterface;

    private Operand EventOfInterface(int origin)
    {
        _b.Fail("event of an interface");
        return new Operand(new BoundBad(TypeSym.ErrorType, origin), TypeSym.ErrorType, null);
    }

    private BoundExpr NoMember(Symbol s, TypeSym type, int origin)
    {
        _b.Refuse("builtin member " + s.Builtin);
        return new BoundBad(type, origin);
    }

    // The Count of a collection, the Length of an array and of a Utf8Bytes, and the other values a built-in type gives for one of its values
    private BoundExpr BuiltinMember(MemberAccessSyntax ma, Found f, Symbol s, Operand on, bool isStatic, int origin)
    {
        var type = f.Type;
        var recvNode = ma.Receiver;
        // `Random.Shared`: the one Random of the runtime
        if (s.Builtin == "Random.Shared" && type.Kind == TypeKind.Random) return new BoundBuiltinCall(null, s, new List<BoundExpr>(), null, type, origin);
        if (f.Kind != RefKind.Property || s.Kind != SymKind.Property || s.IsStatic || isStatic) return NoMember(s, type, origin);
        var rt = on.Type;
        // The Value of a Rune is the number of its character: the number the Rune is
        if (s.Builtin == "Rune.Value")
        {
            if (rt.Kind != TypeKind.Rune || type.Kind != TypeKind.Int) return NoMember(s, type, origin);
            return Conversions.Integer(_b.Val(on, recvNode), type, origin);
        }
        // `x.HasValue` and `x.Value` of a `T?`
        if (s.Builtin == "Nullable.HasValue" || s.Builtin == "Nullable.Value")
        {
            if (!IsNullable(rt)) return NoMember(s, type, origin);
            var held = _b.Val(on, recvNode);
            if (held.Type.Canon != rt.Canon)
            {
                _b.Refuse("builtin member " + s.Builtin + " on " + held.Type.Name);
                return new BoundBad(type, origin);
            }
            if (s.Builtin == "Nullable.HasValue") return type.Kind == TypeKind.Bool ? new BoundUnary(BoundUnaryOp.HasValue, held, type, origin) : NoMember(s, type, origin);
            if (type.Canon != rt.Elem.Canon) return NoMember(s, type, origin);
            return Conversions.FromNullable(held, type, origin);
        }
        // `d.Keys` and `d.Values`: a copy of the keys or of the values of a Dictionary, taken where it is evaluated
        if (s.Builtin == "Dict.Keys" || s.Builtin == "Dict.Values")
        {
            if (!(s.Builtin == "Dict.Keys" && type.Kind == TypeKind.KeyCollection) && !(s.Builtin == "Dict.Values" && type.Kind == TypeKind.ValueCollection))
            {
                _b.Refuse("keys or values of a Dictionary");
                return new BoundBad(type, origin);
            }
            if (rt.Kind != TypeKind.Dict || !IsCollection(rt) || type.Args == null || type.Args.Count != 2 || type.Arg(0).Canon != rt.Arg(0).Canon || type.Arg(1).Canon != rt.Arg(1).Canon)
            {
                _b.Refuse("keys or values of " + rt.Name);
                return new BoundBad(type, origin);
            }
            var dict = _b.Val(on, recvNode);
            if (dict.Type.Canon != rt.Canon)
            {
                _b.Refuse("keys or values of " + dict.Type.Name);
                return new BoundBad(type, origin);
            }
            return new BoundBuiltinMember(dict, s, type, origin);
        }
        // The number of keys or of values in a copy of them
        if (s.Builtin == "Array.Length" && TypeFacts.IsDictCollection(rt))
        {
            if (!IsPlain(rt) || type.Kind != TypeKind.Int) return NoMember(s, type, origin);
            var part = _b.Val(on, recvNode);
            if (part.Type.Canon != rt.Canon)
            {
                _b.Refuse("builtin member " + s.Builtin + " on " + part.Type.Name);
                return new BoundBad(type, origin);
            }
            return new BoundBuiltinMember(part, s, type, origin);
        }
        // The Key and the Value of a pair of a Dictionary
        if (s.Builtin == "KVP.Key" || s.Builtin == "KVP.Value")
        {
            if (rt.Kind != TypeKind.KeyValuePair || !IsPlain(rt) || type.Canon != (s.Builtin == "KVP.Key" ? rt.Arg(0) : rt.Arg(1)).Canon) return NoMember(s, type, origin);
            var pair = _b.Val(on, recvNode);
            if (pair.Type.Canon != rt.Canon)
            {
                _b.Refuse("builtin member " + s.Builtin + " on " + pair.Type.Name);
                return new BoundBad(type, origin);
            }
            return new BoundBuiltinMember(pair, s, type, origin);
        }
        if (!IsCollection(rt) && !TypeFacts.IsUtf8Bytes(rt) || s.BuiltinOwner != BuiltinOwner(rt) || type.Kind != TypeKind.Int) return NoMember(s, type, origin);
        switch (s.Builtin)
        {
            case "Utf8.Length":
            case "Array.Length":
            case "List.Count":
            case "Dict.Count":
            case "HashSet.Count":
            case "Queue.Count":
                break;
            default:
                return NoMember(s, type, origin);
        }
        return new BoundBuiltinMember(_b.Val(on, recvNode), s, type, origin);
    }

    // ---- Indexers ----

    // Whether an index is an expression the parser kept nothing of, as the missing one of `a[1,]` (CallBinder.HasErrorArg)
    private static bool HasErrorIndex(IndexSyntax e)
    {
        foreach (var i in e.Indices)
        {
            if (i is MissingSyntax) return true;
        }
        return false;
    }

    // `recv[index]` of an array, a List, a Dictionary or a Utf8Bytes
    public Operand Index(IndexSyntax e, int origin)
    {
        var recv = _b.Exprs.Synthesize(e.Receiver, true);
        var chain = BinderState.Chain(recv.E);
        var rt = chain != null ? chain.InnerType : recv.Type;
        if (e.Conditional)
        {
            if (!rt.IsNullable && !rt.IsError) Error("CS0023", "Operator '?' cannot be applied to operand of type '" + rt.Display() + "'", e);
            if (rt.Kind == TypeKind.Nullable) rt = rt.Elem;
        }
        // An index the parser kept nothing of leaves the indices no count to check (CallBinder.HasErrorArg)
        if (e.Indices.Count != 1 && !rt.IsError && !HasErrorIndex(e))
        {
            Error("CS0022", "Wrong number of indices inside []", e);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        var idx = e.Indices[0];
        // Semantic: no Index. An index from the end is refused as one
        if (idx is UnarySyntax hat && hat.Op == "^")
        {
            _b.Exprs.Synthesize(hat.Operand);
            return _b.RefusedValue(hat, "IndexExpression", Reason.Semantic);
        }
        TypeSym key;
        TypeSym type;
        switch (rt.Kind)
        {
            case TypeKind.List:
            case TypeKind.Array:
                key = TypeSym.IntType;
                type = rt.Elem;
                break;
            case TypeKind.Dict:
                key = rt.Arg(0);
                type = rt.Arg(1);
                break;
            case TypeKind.Utf8Bytes:
                key = TypeSym.IntType;
                type = TypeSym.ByteType;
                break;
            case TypeKind.String:
                _b.RefuseRow(Refusal.Api("string.this[]" + Lookup.StringApiHint("this[]"), Reason.Runtime), e);
                _b.Exprs.Synthesize(idx);
                return _b.Bad(TypeSym.ErrorType, origin);
            case TypeKind.Error:
                _b.Exprs.Synthesize(idx);
                return _b.Bad(TypeSym.ErrorType, origin);
            default:
                // An indexer the type declares, which the subset refuses, or one that a refused base of the type can have: the element is an error, which is not reported
                if (!TypeFacts.HasRefusedBase(rt) && !TypeFacts.DeclaresIndexer(rt)) Error("CS0021", "Cannot apply indexing with [] to an expression of type '" + rt.Display() + "'", e);
                _b.Exprs.Synthesize(idx);
                return _b.Bad(TypeSym.ErrorType, origin);
        }
        // The receiver is evaluated, and for `?[` held, before the index
        Operand on;
        if (e.Conditional)
        {
            var receiver = chain != null ? chain.Inner : _b.Val(recv, e.Receiver);
            if (chain == null) chain = new BoundChain(receiver, receiver.Type, _b.ChainPos);
            var held = Hold(chain, receiver);
            on = new Operand(held, held.Type, null);
        }
        else on = chain != null ? new Operand(chain.Inner, chain.InnerType, null) : recv;
        var index = _b.Exprs.Check(idx, key);
        var value = Element(e, on, index, type, origin);
        return chain != null ? Continue(chain, value) : value;
    }

    private Operand Element(IndexSyntax ea, Operand on, Operand index, TypeSym type, int origin)
    {
        var rt = on.Type;
        bool bytes = TypeFacts.IsUtf8Bytes(rt);
        if (!bytes && (!IsCollection(rt) || rt.Kind != TypeKind.Array && rt.Kind != TypeKind.List && rt.Kind != TypeKind.Dict)) return No("index of " + rt.Name, type, origin, null);
        // A byte of a Utf8Bytes is read by its index; it is not a place
        var elem = bytes ? type : rt.Kind == TypeKind.Dict ? rt.Arg(1) : rt.Elem;
        if (bytes && type.Kind != TypeKind.Byte) return No("index of " + rt.Name, type, origin, null);
        var key = rt.Kind == TypeKind.Dict ? rt.Arg(0) : TypeSym.IntType;
        if (type.Canon != elem.Canon) return No("index of " + rt.Name, type, origin, null);
        var recv = _b.Val(on, ea.Receiver);
        var at = _b.Val(index, ea.Indices[0]);
        if (at.Type.Canon != key.Canon) return No("index of type " + at.Type.Name, type, origin, null);
        return new Operand(_b.Lvalues.Element(recv, at, type, origin), type, null);
    }
}
