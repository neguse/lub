using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// What can be written: the target of an assignment, of `++` and `--`, of an out argument and of a deconstruction.
// Target binds the expression and reports what C# reports of a target that cannot be written (a constant, a readonly field outside its constructor,
// a property without a setter, a member of a struct that is not in a variable); Place gives the node the write goes to.
// It is also the one judge of which places are variables at run time (Receiver): a method called on a variable of a struct runs on the variable.
public sealed class Lvalues
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    public Lvalues(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // ---- The places of a bound tree ----
    // The binder makes every place through these: the kind of the node says what the variable is

    public LocalPlace Local(LocalSym local, TypeSym type, int pos) => new LocalPlace(local, type, pos);

    // `this`: of a struct, the variable the struct is in; of a class, the object, which is a value
    public BoundExpr This(TypeSym type, int pos)
    {
        if (type.IsValueType) return new ThisPlace(type, pos);
        return new ThisValue(type, pos);
    }

    // An instance field: of an object, or a part of a struct
    public Place Field(BoundExpr recv, Symbol field, TypeSym type, int pos)
    {
        if (recv.Type.IsValueType) return new StructFieldPlace(recv, field, type, pos);
        return new FieldPlace(recv, field, type, pos);
    }

    public StaticPlace Static(Symbol field, List<TypeSym>? typeArgs, TypeSym type, int pos) => new StaticPlace(field, typeArgs, type, pos);

    public PropertyPlace Property(BoundExpr? recv, Symbol property, List<TypeSym>? typeArgs, TypeSym type, int pos) => new PropertyPlace(recv != null ? Receiver(recv) : null, property, typeArgs, type, pos);

    /// <summary>method、accessor、組み込みの method の受け手 recv。値の型 (か、struct が閉じうる type parameter) の変数なら、呼び出しは変数そのものの上で走る (PlaceArg)。
    /// ほかの受け手は値で、呼び出しはその写しの上で走る。</summary>
    public BoundExpr Receiver(BoundExpr recv)
    {
        if (!(recv.Type.IsValueType || recv.Type.Kind == TypeKind.TypeParam) || !(recv is Place place) || !IsVariable(place)) return recv;
        return new PlaceArg(place, recv.Type, recv.Pos);
    }

    // Whether a place is a variable at run time, where a struct is changed in place: a local, a parameter, `this` of a struct, an element of an array, a field of an object,
    // a static field, and a field of a struct that is in a variable. A readonly field is a variable only in a constructor of its type (the static one for a static field).
    // An auto property is read through its accessor, and a property and an element of a collection give a value
    private bool IsVariable(Place p)
    {
        if (p is LocalPlace || p is ThisPlace || p is ElementPlace) return true;
        if (p is StaticPlace stat) return IsWritable(stat.Field);
        if (p is FieldPlace field) return IsWritable(field.Field);
        if (p is StructFieldPlace part) return IsWritable(part.Field) && part.Recv is Place inner && IsVariable(inner);
        return false;
    }

    private bool IsWritable(Symbol field)
    {
        if (field.Kind != SymKind.Field) return false;
        if (!field.IsReadonly) return true;
        var m = _b.Member;
        return m != null && m.Kind == SymKind.Ctor && m.Owner == field.Owner && m.IsStatic == field.IsStatic;
    }

    // An element: of an array, a variable; of a List, a Dictionary or a Utf8Bytes, what the runtime reads and writes
    public Place Element(BoundExpr recv, BoundExpr index, TypeSym type, int pos)
    {
        if (recv.Type.Kind == TypeKind.Array) return new ElementPlace(recv, index, type, pos);
        return new IndexerPlace(recv, index, type, pos);
    }

    public DiscardPlace Discard(TypeSym type, int pos) => new DiscardPlace(type, pos);

    /// <summary>代入先の式 left を bind し、書けない代入先なら診断を出す。</summary>
    public Operand Target(ExprSyntax left)
    {
        var op = _b.Exprs.Synthesize(left);
        CheckAssignable(left, op);
        return op;
    }

    /// <summary>bind した代入先 target が書き込む先の place: local、field、static field、property、配列と collection の要素。</summary>
    public Place Place(Operand target, ExprSyntax left)
    {
        var x = left;
        while (x is ParenSyntax paren) x = paren.Inner;
        if (!(x is NameSyntax || x is MemberAccessSyntax || x is IndexSyntax))
        {
            _b.Refuse("assignment target " + ExprBinder.FormName(x), x);
            return new BoundBad(target.Type, target.E.Pos);
        }
        var value = _b.Val(target, x);
        Place? place = null;
        if (value is LocalPlace local) place = local;
        else if (value is FieldPlace field) place = field;
        else if (value is StructFieldPlace part) place = part;
        else if (value is StaticPlace stat) place = stat;
        else if (value is ElementPlace element) place = element;
        else if (value is PropertyPlace property) place = property;
        else if (value is IndexerPlace indexed && !TypeFacts.IsUtf8Bytes(indexed.Recv.Type)) place = indexed;
        if (place == null)
        {
            _b.Refuse("assignment target", x);
            return new BoundBad(target.Type, target.E.Pos);
        }
        return place;
    }

    // e is the syntax of the target and op what it was bound to. For a name or a member access, what the name found is what AccessBinder found last
    private void CheckAssignable(ExprSyntax e, Operand op)
    {
        switch (e)
        {
            case NameSyntax:
            case MemberAccessSyntax:
                {
                    var found = _b.Access.Last;
                    if (found.Kind == RefKind.Local)
                    {
                        if (found.Local!.IsConst) Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
                        return;
                    }
                    if (found.Kind == RefKind.Field)
                    {
                        var f = found.Sym!;
                        if (f.IsConst || f.Builtin != "") Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
                        else if (f.IsReadonly && !CanAssignReadonly(f))
                            Error("CS0191", "A readonly field cannot be assigned to (except in a constructor or init-only setter of the type in which the field is defined or a variable initializer)", e);
                        else CheckStructMemberReceiver(e, found);
                        return;
                    }
                    if (found.Kind == RefKind.Property)
                    {
                        var p = found.Sym!;
                        bool initContext = _b.Member != null && (_b.Member.Kind == SymKind.Ctor || _b.InInitAccessor) && p.Owner == _b.Type;
                        if (!p.HasSetter && !((p.IsAuto || p.IsInit) && initContext))
                            Error("CS0200", "Property or indexer '" + p.Name + "' cannot be assigned to -- it is read only", e);
                        else CheckStructMemberReceiver(e, found);
                        return;
                    }
                    if (found.Kind == RefKind.Error) return;
                    break;
                }
            case IndexSyntax:
                if (op.E is ElementPlace element && element.Recv.Type.Kind == TypeKind.Utf8Bytes) break;
                return;
            case ParenSyntax paren:
                CheckAssignable(paren.Inner, op);
                return;
        }
        if (op.Type.IsError) return;
        Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", e);
    }

    // A readonly field can be written in a constructor or init accessor of its type, and in its own initializer
    private bool CanAssignReadonly(Symbol f)
    {
        return _b.Member != null && (_b.Member.Kind == SymKind.Ctor || _b.Member == f || _b.InInitAccessor) && f.Owner == _b.Type;
    }

    // Writing an instance member of a struct writes the struct that holds it (unless it goes through a readonly setter), so that struct has to be a writable variable.
    // Checked after the member itself, as C# reports the member's own error first
    private void CheckStructMemberReceiver(ExprSyntax e, Found found)
    {
        var sym = found.Sym!;
        if (sym.IsStatic || sym.Owner == null || !sym.Owner.IsStruct) return;
        if (found.Kind == RefKind.Property && HasReadonlySetter(sym)) return;
        // A member named without a receiver is a member of `this`
        if (e is NameSyntax)
        {
            if (ThisIsReadonly()) Error("CS1604", "Cannot assign to '" + sym.Name + "' because it is read-only", e);
            return;
        }
        var receiver = ((MemberAccessSyntax)e).Receiver;
        var recv = _b.Access.LastRecv.E;
        _source = null;
        _sourceBound = null;
        if (!NonWritableStructSource(receiver, recv)) return;
        var source = _source!;
        var bound = _sourceBound!;
        var field = FieldOf(source, bound);
        if (field != null && field.IsReadonly)
        {
            if (field.IsStatic) Error("CS1650", "Fields of static readonly field '" + ValueSourceName(source, bound) + "' cannot be assigned to (except in a static constructor or a variable initializer)", e);
            else Error("CS1648", "Members of readonly field '" + ValueSourceName(source, bound) + "' cannot be modified (except in a constructor or a variable initializer)", e);
            return;
        }
        // The readonly `this`, or a field read through it without a receiver
        if (source is ThisSyntax || source is NameSyntax && field != null)
        {
            Error("CS1604", "Cannot assign to '" + MemberAccessText(receiver) + "." + sym.Name + "' because it is read-only", e);
            return;
        }
        // Members of a struct value returned by a property or method cannot be modified
        Error("CS1612", "Cannot modify the return value of '" + ValueSourceName(receiver, recv) + "' because it is not a variable", e);
    }

    // The field a name or a member access reads as storage (not a property, which is read through its accessor), or null
    private static Symbol? FieldOf(ExprSyntax r, BoundExpr bound)
    {
        if (!(r is NameSyntax || r is MemberAccessSyntax)) return null;
        if (bound is FieldPlace f && f.Field.Kind == SymKind.Field) return f.Field;
        if (bound is StructFieldPlace part && part.Field.Kind == SymKind.Field) return part.Field;
        if (bound is StaticPlace s && s.Field.Kind == SymKind.Field) return s.Field;
        return null;
    }

    // The part of an expression holding a struct value that keeps it from being a writable variable: a value (property, call), a readonly field that cannot be written here,
    // or the `this` of a readonly member (the `this` node, or the field that is read through an implicit `this`). It is left in _source (its syntax) and _sourceBound.
    // False when there is none: local, parameter, writable this, field of a struct variable, class field, array element.
    // r is the syntax of the expression and bound what it was bound to
    private ExprSyntax? _source;
    private BoundExpr? _sourceBound;

    private bool NonWritableStructSource(ExprSyntax r, BoundExpr bound)
    {
        switch (r)
        {
            case ThisSyntax:
                return ThisIsReadonly() ? Source(r, bound) : false;
            case ParenSyntax paren:
                return NonWritableStructSource(paren.Inner, bound);
            case NameSyntax:
            case MemberAccessSyntax:
                {
                    if (bound is LocalPlace) return false;
                    var f = FieldOf(r, bound);
                    if (f != null)
                    {
                        // A struct in a readonly field is part of the field, so its members are as readonly as the field
                        if (f.IsReadonly && !CanAssignReadonly(f)) return Source(r, bound);
                        if (f.IsStatic || f.Owner == null || !f.Owner.IsStruct) return false;
                        if (r is NameSyntax) return ThisIsReadonly() ? Source(r, bound) : false;
                        return bound is StructFieldPlace held ? NonWritableStructSource(((MemberAccessSyntax)r).Receiver, held.Recv) : Source(r, bound);
                    }
                    // A type, a namespace, a constant and a name that has an error are no value to write to; anything else a name gives is a value (a property, methods)
                    if (bound is BoundTypeName || bound is BoundNamespace || bound is BoundBad || bound is BoundConst) return false;
                    return Source(r, bound);
                }
            case IndexSyntax:
                if (bound is ElementPlace element && element.Recv.Type.Kind == TypeKind.Array) return false;
                return Source(r, bound);
            // `with` is a call too
            case CallSyntax:
            case WithSyntax:
                return Source(r, bound);
        }
        return false;
    }

    private bool Source(ExprSyntax r, BoundExpr bound)
    {
        _source = r;
        _sourceBound = bound;
        return true;
    }

    // The name C# shows for a value that is not a variable: the member it reads, or the method it calls
    private static string ValueSourceName(ExprSyntax r, BoundExpr bound)
    {
        if (r is MemberAccessSyntax || r is NameSyntax)
        {
            Symbol? s = null;
            if (bound is FieldPlace f) s = f.Field;
            else if (bound is StructFieldPlace part) s = part.Field;
            else if (bound is StaticPlace sf) s = sf.Field;
            else if (bound is PropertyPlace p) s = p.Property;
            else if (bound is BoundBuiltinMember bm) s = bm.Member;
            else if (bound is BoundMethodGroup mg) s = mg.Method;
            if (s != null) return (s.Owner != null ? s.Owner.Name + "." : "") + s.Name;
            // A member of a built-in type has no owner: its name is the one written
            if (!(bound is BoundBad) && !(bound is BoundNonValue)) return r is NameSyntax name ? name.Name : ((MemberAccessSyntax)r).Name;
        }
        if (r is CallSyntax || r is WithSyntax)
        {
            if (bound is BoundOutCall o) bound = o.Call;
            if (bound is BoundCall c) return c.Method.Name + "()";
            if (bound is BoundBuiltinCall b) return b.Method.Name + "()";
        }
        return "expression";
    }

    // Whether `this` is a readonly variable in the member being bound: an instance method, property or accessor that is readonly itself or belongs to a readonly struct.
    // A constructor and an init accessor write `this`
    private bool ThisIsReadonly()
    {
        if (_b.Type == null || !_b.Type.IsStruct || _b.Static || _b.Member == null || _b.InInitAccessor) return false;
        if (_b.Member.Kind != SymKind.Method && _b.Member.Kind != SymKind.Property) return false;
        return (_b.Type.Modifiers & Mods.Readonly) != 0 || (ModsOf(_c.DeclOf(_b.Member)) & Mods.Readonly) != 0 || _b.InReadonlyAccessor;
    }

    // The modifiers written on the declaration of a method or a property (a method, an operator, a property, the parameter of a positional property)
    private static int ModsOf(Syntax? decl)
    {
        if (decl is MethodSyntax method) return method.Mods;
        if (decl is OperatorSyntax op) return op.Mods;
        if (decl is PropertySyntax property) return property.Mods;
        if (decl is ParamSyntax param) return param.Mods;
        return 0;
    }

    // The text of a chain of member accesses as C# names it in a diagnostic, like this.N.X
    private static string MemberAccessText(ExprSyntax e)
    {
        switch (e)
        {
            case ThisSyntax:
                return "this";
            case ParenSyntax paren:
                return MemberAccessText(paren.Inner);
            case MemberAccessSyntax member:
                return MemberAccessText(member.Receiver) + "." + member.Name;
            case NameSyntax name:
                return name.Name;
        }
        return "";
    }

    // A setter that C# does not let change `this`, so calling it does not write the struct: a property of a readonly struct, a readonly property, or a readonly set accessor
    private bool HasReadonlySetter(Symbol p)
    {
        if (p.Owner != null && (p.Owner.Modifiers & Mods.Readonly) != 0) return true;
        return _c.DeclOf(p) is PropertySyntax d && ((d.Mods & Mods.Readonly) != 0 || d.Set != null && (d.Set.Mods & Mods.Readonly) != 0);
    }
}
