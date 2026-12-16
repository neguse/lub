using System.Collections.Generic;

namespace Tcs;

// Assemble: which closed instances of the generics the program has, decided once per compile before any body is lowered, from the summaries of the bodies
// (BodySummary) and never from their trees.
//
// What an instance is. A closed type (`Box<int>`, a tuple `(int, string)`, which is the library's `System.ValueTuple<int, string>`) is a TypeDeclSym of its own
// with no type parameter: its name is the generic's with its type arguments (Names.ClosedType: `N.Box<int>`), its members are the members of the generic type
// at the same position (Symbol.Slot) with their types substituted, and TypeDeclSym.Open / OpenArgs say what it closes. A closed generic method is a Symbol of the type
// that declares it (`Id<int>`, Symbol.Open is the generic method). The backends see only these: the IL has no type parameter and no generic type.
//
// Identity. An instance is (the generic, its type arguments), and its EntityId says so (Identity.Instance): Instances keeps one TypeDeclSym for each identity of a closed type
// and one Symbol for each identity of a closed method, so every path to `Box<int>` gives the same symbols. A type argument is in the identity as the type it is (TypeSym.Id):
// the `?` of a reference type and tuple element names do not make another type. A type that names a closed type is the one TypeSym the instance has (TypeDeclSym.Closed),
// or that type with the `?`.
//
// Which instances exist. The roots are the signatures of the types that are not generic and the bodies that are not of a generic. The uses of a body (its summary),
// with the type arguments of the instance it is the body of substituted, name instances; a new closed type brings every member it has (the bodies of its methods,
// accessors, constructors, initializers and parameter defaults), and a new closed generic method its body. That goes on until no instance is new.
// A generic method of an interface, closed, is also made in every type that implements the interface, under the same name, since a call through the interface
// finds it by that name. The bodies are taken in the order the export turns them into IL, so the instances are made in the order the export lists them.
//
// Why it ends. Every instance nests its type arguments at most DepthLimit deep (Depth): a finite program has finitely many types that are not deeper, so naming
// new instances stops. An instance deeper than that is not made, and is an error at the reference that names it (`class A<T> { A<List<T>> next; }` names
// A<List<List<...>>> without end).
//
// What has no form for a type argument. The binder decides on the open body what C# decides there. What C# leaves to the type argument (BodySummary's uses:
// a default value, `new T()`, a conversion, a text, the variable of a pattern, a key of a Dictionary, string.Join) is decided here for each instance with the
// binder's tables, and what has no form is an error at the use in the generic body, for that instance. The instantiate pass (Instantiator) then only substitutes.
public sealed class ProgramSet
{
    // Every closed type and closed generic method the program has; no other is made after assemble
    public readonly Instances Instances;
    // What cannot be closed: each at the reference in the body or the declaration that has it (at the anchors of what assemble read, which the session resolves).
    // The program has no output when there is one
    public readonly List<Remark> Diagnostics;
    // The files whose declarations are output, in the order they are: the libraries the program uses, then the sources of the program
    public readonly List<SourceFile> Emitted;

    public ProgramSet(Instances instances, List<Remark> diagnostics, List<SourceFile> emitted)
    {
        Instances = instances;
        Diagnostics = diagnostics;
        Emitted = emitted;
    }
}

public sealed class Assemble
{
    /// <summary>closed な instance の type argument の入れ子の深さ (Depth) の上限。これより深い instance は作らず、名指した所の error にする。</summary>
    public const int DepthLimit = 8;

    private readonly Instances _instances;
    private readonly Bodies _bodies;
    // Where the anchors of the bodies are in the parse of the compile
    private readonly DeclPlaces _places;
    private readonly List<Remark> _diagnostics = new List<Remark>();
    // The types the files declare (a library or a source of the program), in the order they are exported
    private readonly List<TypeDeclSym> _exported = new List<TypeDeclSym>();
    // How many of the closed types and methods have had their members taken
    private int _doneTypes;
    private int _doneMethods;

    private Assemble(Instances instances, Bodies bodies, DeclPlaces places)
    {
        _instances = instances;
        _bodies = bodies;
        _places = places;
    }

    /// <summary>
    /// program の closed な instance の全部と、type argument ごとに形の無い使い方の診断。files は compile の file の順、usedLibraries は program が使う library の file、
    /// types は宣言した型の全部 (宣言の順)。body は summary だけを読む。places は宣言がどの file のどこにあるか (診断の位置) を答える。
    /// </summary>
    public static ProgramSet Program(List<SourceFile> files, HashSet<SourceFile> usedLibraries, List<TypeDeclSym> types, Bodies bodies, TypeTable interner, Identity ids, DeclPlaces places)
    {
        // A library the program does not use is declared but is not part of the program: its signatures make no instance (they may name the program's types)
        var program = new List<TypeDeclSym>();
        foreach (var t in types)
        {
            var f = places.File(t.Decl);
            if (!f.IsLibrary || usedLibraries.Contains(f)) program.Add(t);
        }
        var instances = new Instances(program, interner, ids, places);
        var a = new Assemble(instances, bodies, places);
        instances.Report = a._diagnostics;
        var emitted = Emitted(files, usedLibraries);
        if (instances.Any) a.Run(emitted, program, places);
        a.CollectingEntries();
        instances.Freeze();
        return new ProgramSet(instances, a._diagnostics, emitted);
    }

    // A Main whose body collects (GC.Collect in the frame of the entry, which the C output can collect in) runs with nothing below it:
    // a caller's references would not be roots of that collection. So no body of the program names it (E14: Runtime, C output only).
    // These are the binder's facts of each body (BoundBody.EntryReferences, Collects), which a body without a tree has too
    private void CollectingEntries()
    {
        var collecting = new HashSet<Symbol>();
        foreach (var kv in _bodies.Of)
        {
            var m = kv.Key;
            if (m.Kind == SymKind.Method && m.IsStatic && m.Name == "Main" && kv.Value.Collects) collecting.Add(m);
        }
        if (collecting.Count == 0) return;
        foreach (var body in _bodies.Of.Values) NamesCollectingEntry(body, collecting);
        foreach (var body in _bodies.Getters.Values) NamesCollectingEntry(body, collecting);
        foreach (var body in _bodies.Setters.Values) NamesCollectingEntry(body, collecting);
        foreach (var body in _bodies.Initials.Values) NamesCollectingEntry(body, collecting);
        foreach (var body in _bodies.Defaults.Values) NamesCollectingEntry(body, collecting);
        if (_bodies.TopLevel != null) NamesCollectingEntry(_bodies.TopLevel, collecting);
    }

    private void NamesCollectingEntry(BoundBody body, HashSet<Symbol> collecting)
    {
        var file = _places.File(body.Where);
        if (file == null || file.IsRef || file.IsLibrary) return;
        foreach (var r in body.EntryReferences)
        {
            if (collecting.Contains(r.Main)) _diagnostics.Add(Instances.Refused(Refusal.Syntax("CallToCollectingMain", Reason.Runtime, Outputs.C), body.Where, body.Start + r.Pos));
        }
    }

    /// <summary>宣言を IL に出す file: program が使う library、次に program の source (--ref の宣言と、使わない library は出さない)。</summary>
    private static List<SourceFile> Emitted(List<SourceFile> files, HashSet<SourceFile> usedLibraries)
    {
        var r = new List<SourceFile>();
        foreach (var f in files)
        {
            if (f.IsLibrary && usedLibraries.Contains(f)) r.Add(f);
        }
        foreach (var f in files)
        {
            if (!f.IsLibrary && !f.IsRef) r.Add(f);
        }
        return r;
    }

    // The bodies in the order the export turns them into IL (IlExporter.Export): the types the files declare, then the closed types and methods in the order
    // they are made (the types first), then the interfaces, until nothing is new; then the top-level statements and the defaults of host methods
    private void Run(List<SourceFile> emitted, List<TypeDeclSym> types, DeclPlaces places)
    {
        _instances.SignatureInstances();
        foreach (var f in emitted)
        {
            foreach (var t in types)
            {
                if (places.File(t.Decl) == f && (t.IsStruct || t.IsClass || t.IsInterface)) _exported.Add(t);
            }
        }
        foreach (var t in _exported)
        {
            if (t.TypeParams.Count == 0 && !t.IsInterface) Members(t);
        }
        Settle();
        if (_bodies.TopLevel != null && emitted.Contains(_bodies.TopLevelFile!))
        {
            Unit(_bodies.TopLevel, null, null);
            Settle();
        }
        foreach (var t in types)
        {
            if (!t.IsRef) continue;
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Method) Defaults(m, null, null);
            }
        }
        Settle();
    }

    // Takes the members of each instance made since the last time, and the defaults of the interfaces, until nothing is new
    private void Settle()
    {
        var made = _instances.Types;
        var methods = _instances.Methods;
        while (true)
        {
            while (_doneTypes < made.Count || _doneMethods < methods.Count)
            {
                if (_doneTypes < made.Count)
                {
                    var t = made[_doneTypes];
                    _doneTypes++;
                    if (!t.IsInterface) Members(t);
                    continue;
                }
                ClosedMethod(methods[_doneMethods]);
                _doneMethods++;
            }
            foreach (var t in _exported)
            {
                if (t.IsInterface && t.TypeParams.Count == 0) InterfaceMembers(t);
            }
            int known = made.Count;
            for (int i = 0; i < known; i++)
            {
                if (made[i].IsInterface) InterfaceMembers(made[i]);
            }
            if (_doneTypes == made.Count && _doneMethods == methods.Count) return;
        }
    }

    // ---- The bodies of a type ----

    // The members of a class or a struct the program declares, or of a closed one: the initial values of fields, the accessors, the operators,
    // the methods that are not generic and their defaults, and the constructors and their defaults (IlExporter.ExportClass and ExportStruct)
    private void Members(TypeDeclSym t)
    {
        var open = t.Open != null ? t.Open : t;
        var args = t.OpenArgs;
        var members = open.Members;
        foreach (var declared in members)
        {
            bool field = declared.Kind == SymKind.Field;
            if (field || declared.Kind == SymKind.Property && !declared.IsPositional && declared.IsBodiless) Unit(_bodies.Initial(declared), args, null);
        }
        foreach (var declared in members)
        {
            if (declared.Kind != SymKind.Property || declared.IsPositional || declared.IsBodiless || declared.IsExpressionBodied) continue;
            bool hasSet = declared.HasSetter || declared.IsInit;
            for (int k = 0; k < 2; k++)
            {
                bool isGet = declared.SetterFirst ? k == 1 : k == 0;
                if (isGet ? !declared.HasGetter : !hasSet) continue;
                Unit(isGet ? _bodies.Getter(declared) : _bodies.Setter(declared), args, null);
            }
        }
        foreach (var declared in members)
        {
            if (declared.Kind == SymKind.Property && declared.IsExpressionBodied) Unit(_bodies.Getter(declared), args, null);
        }
        foreach (var declared in members)
        {
            if (declared.Kind == SymKind.Method && declared.Operator != "" && Names.Operator(In(t, declared)) != null) Unit(_bodies.Body(declared), args, null);
        }
        foreach (var declared in members)
        {
            if (declared.Kind != SymKind.Method || declared.Operator != "" || In(t, declared).TypeParams != null) continue;
            Unit(_bodies.Body(declared), args, null);
            Defaults(declared, args, null);
        }
        if (t.IsRecord && open.RecordParams != null && open.RecordParams.Count > 0)
        {
            foreach (var p in open.RecordParams) Unit(_bodies.Default(p), args, null);
            return;
        }
        foreach (var declared in open.Ctors)
        {
            if (declared.IsPositional) continue;
            Unit(_bodies.Body(declared), args, null);
            Defaults(declared, args, null);
        }
    }

    // A closed generic method of a class or a struct: its body and defaults with the type arguments of its type and its own
    private void ClosedMethod(Symbol closed)
    {
        var owner = closed.Owner!;
        if (owner.IsInterface) return;
        var declared = Bodies.Declared(closed);
        Unit(_bodies.Body(declared), owner.OpenArgs, closed.MethodArgs);
        Defaults(declared, owner.OpenArgs, closed.MethodArgs);
    }

    // The defaults of the methods of an interface and of the interfaces it inherits (IlExporter.ExportInterface)
    private void InterfaceMembers(TypeDeclSym t)
    {
        var owners = new List<TypeDeclSym>();
        owners.Add(t);
        foreach (var i in _instances.AllInterfaces(t))
        {
            if (i.Decl != null) owners.Add(i.Decl);
        }
        foreach (var owner in owners)
        {
            bool inherited = owner != t;
            foreach (var member in _instances.Members(owner))
            {
                if (member.Kind != SymKind.Method || member.TypeParams != null || inherited && member.IsStatic || member.Operator != "") continue;
                Defaults(member, member.Owner!.OpenArgs, member.MethodArgs);
            }
        }
    }

    private void Defaults(Symbol fn, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        var declared = Bodies.Declared(fn);
        if (declared.Params == null) return;
        foreach (var p in declared.Params) Unit(_bodies.Default(p), typeArgs, methodArgs);
    }

    // A member of the declaration as a member of the type t (the member of the closed type at the same position)
    private static Symbol In(TypeDeclSym t, Symbol declared)
    {
        if (t.Open == null || declared.Owner == t) return declared;
        return declared.Kind == SymKind.Ctor ? t.Ctors[declared.Slot] : t.Members[declared.Slot];
    }

    // ---- The uses of one body ----

    // The body with the type arguments of the type it is a member of (typeArgs) and of the generic method it is the body of (methodArgs)
    private void Unit(BoundBody? body, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        if (body == null || body.Block == null) return;
        var summary = body.Summary()!;
        if (summary.Uses.Count == 0) return;
        new UnitUses(this, body, typeArgs, methodArgs).Read(summary.Uses);
    }

    // The uses of one body with its type arguments: what each closes to, made as the substitution of the body will look it up (Instantiator), and the forms
    // that have none for these type arguments
    private sealed class UnitUses
    {
        private readonly Assemble _a;
        private readonly Instances _instances;
        private readonly BoundBody _body;
        private readonly List<TypeSym>? _typeArgs;
        private readonly List<TypeSym>? _methodArgs;
        private readonly bool _substitutes;
        // The types substituted so far (Instantiator.Type)
        private Dictionary<TypeSym, TypeSym>? _substituted;
        // Where the use being read is (relative to the anchor of the body)
        private int _at;

        public UnitUses(Assemble a, BoundBody body, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
        {
            _a = a;
            _instances = a._instances;
            _body = body;
            _typeArgs = typeArgs;
            _methodArgs = methodArgs;
            _substitutes = typeArgs != null || methodArgs != null;
        }

        public void Read(List<GenericUse> uses)
        {
            foreach (var u in uses)
            {
                _at = u.Pos != BoundPos.None ? u.Pos : 0;
                _instances.At(_body.Where, _body.Start + _at);
                Use(u);
            }
        }

        private void Refuse(Refusal r)
        {
            _a._diagnostics.Add(Instances.Refused(r, _body.Where, _body.Start + _at));
        }

        private TypeSym Type(TypeSym t)
        {
            if (t.Args == null && t.Ret == null && t.Kind != TypeKind.TypeParam) return t;
            if (!_substitutes) return _instances.Close(t);
            if (_substituted == null) _substituted = new Dictionary<TypeSym, TypeSym>();
            TypeSym? r;
            if (_substituted.TryGetValue(t, out r)) return r;
            r = _instances.Apply(t, _typeArgs, _methodArgs);
            // A Dictionary or a HashSet of a type parameter: the key of this instance (the type as written was checked where it is written).
            // Runtime: no output has keys of value equality, float or delegate types
            if (t.ContainsTypeParam())
            {
                var key = Subset.KeyRefusalIn(r);
                if (key != null) Refuse(Refusal.Syntax(key, Reason.Runtime));
            }
            _substituted[t] = r;
            return r;
        }

        private List<TypeSym> Types(List<TypeSym> list)
        {
            var r = new List<TypeSym>();
            foreach (var t in list) r.Add(Type(t));
            return r;
        }

        // A value of the type t, to read the conversion table with: whether a conversion has a row does not depend on the value
        private static BoundExpr ValueOf(TypeSym t) => new BoundDefault(t, BoundPos.None);

        private void Use(GenericUse u)
        {
            if (u is TypeUse type) Type(type.Type);
            else if (u is EntityUse entity)
            {
                var m = entity.On != null ? _instances.MemberOn(entity.Member, entity.On, Type(entity.On))
                    : entity.OwnerArgs != null ? _instances.Static(entity.Member, Types(entity.OwnerArgs)) : entity.Member;
                if (entity.MethodArgs != null && m.TypeParams != null) _instances.Method(m, Types(entity.MethodArgs));
            }
            else if (u is DefaultUse zero)
            {
                var t = Type(zero.Type);
                if (t != zero.Type && BoundTypes.DefaultFor(t, BoundPos.None) == null) Refuse(Refusal.Syntax("default of " + t.Name, Reason.Semantic));
            }
            else if (u is NewUse made)
            {
                // `new T()`: the default value of a struct, or a new object by the constructor with no parameter
                var t = Type(made.Type);
                bool formed = t.IsValueType ? BoundTypes.DefaultFor(t, BoundPos.None) != null : t.Kind == TypeKind.Class && t.Decl != null;
                if (!formed) Refuse(Refusal.Syntax("new of " + t.Name, Reason.Semantic));
            }
            else if (u is TextUse text)
            {
                var t = Type(text.Type);
                if (!Conversions.HasText(t)) Refuse(Refusal.Syntax((text.Called ? "ToString() of " : "text of ") + t.Name, Reason.Semantic));
            }
            else if (u is ConvertUse conv)
            {
                var from = Type(conv.From);
                var to = Type(conv.To);
                bool formed = true;
                if (conv.Kind == BoundConversionKind.Reference || conv.Kind == BoundConversionKind.Box) formed = Conversions.WidenedFor(ValueOf(from), to, BoundPos.None) != null;
                else if (conv.Kind == BoundConversionKind.Cast || conv.Kind == BoundConversionKind.Unbox) formed = Conversions.CastFor(ValueOf(from), to, to, BoundPos.None) != null;
                // Runtime: no output boxes a struct
                if (!formed) Refuse(Refusal.Syntax("conversion from " + from.Name + " to " + to.Name, Reason.Runtime));
            }
            else if (u is PatternVariableUse variable)
            {
                // A variable of a reference type takes an object: a value of a value type is not one in the IL
                var input = Type(variable.Input);
                var target = Type(variable.Target);
                if (!BoundTypes.TakesValue(input, target) || !target.IsValueType && input.IsValueType)
                    Refuse(Refusal.Syntax("pattern variable of " + target.Name + " on " + input.Name, Reason.Semantic));
            }
            else if (u is JoinUse join)
            {
                // The elements of this instance must be of a type that has a text (the check of the generic body could not tell)
                var elem = Builtins.JoinElementWithoutText(Type(join.Values));
                if (elem != null) Refuse(Refusal.Syntax("UnsupportedToString(" + elem.FullDisplay() + ")", Reason.Semantic));
            }
        }
    }
}

/// <summary>
/// program の closed な instance (型と generic な method) の集まり。assemble だけが作り、assemble の後 (Freeze) は引くだけ: 無いものを引くのは compiler の不具合で、Missed に残る。
/// </summary>
public sealed class Instances
{
    private readonly List<TypeDeclSym> _declared;
    private readonly Identity _ids;
    private readonly DeclPlaces _places;
    // The identity of a closed type → the closed type; the identity of a closed method → the closed method
    private readonly Dictionary<EntityId, TypeDeclSym> _types = new Dictionary<EntityId, TypeDeclSym>();
    private readonly Dictionary<EntityId, Symbol> _methods = new Dictionary<EntityId, Symbol>();
    // The closed generic methods of interfaces: each is made in every type that implements the interface
    private readonly List<Symbol> _interfaceMethods = new List<Symbol>();
    // The closed form of each type that has parts (Close), by TypeSym.Serial
    private readonly List<TypeSym?> _closed = new List<TypeSym?>();
    // The closed generic methods made in each type, in the order they were made: members of the type that its declaration does not list
    private readonly Dictionary<TypeDeclSym, List<Symbol>> _madeIn = new Dictionary<TypeDeclSym, List<Symbol>>();
    private bool _frozen;
    // The reference being read: an instance too deep is reported there (_offset bytes from _at)
    private Anchor _at;
    private int _offset;

    // Whether the program declares a generic type or method (a tuple is one of the library). When it does not, no body has anything to close
    public readonly bool Any;
    // The closed types and the closed methods, in the order they were made
    public readonly List<TypeDeclSym> Types = new List<TypeDeclSym>();
    public readonly List<Symbol> Methods = new List<Symbol>();
    // The table the closed types are made in
    public readonly TypeTable Interner;
    // Where an instance too deep is reported (assemble's diagnostics)
    public List<Remark> Report = new List<Remark>();
    // What was looked up after assemble and not found: a bug of the compiler (assemble did not make what a body names)
    public readonly List<string> Missed = new List<string>();

    public Instances(List<TypeDeclSym> declared, TypeTable interner, Identity ids, DeclPlaces places)
    {
        _declared = declared;
        Interner = interner;
        _ids = ids;
        _places = places;
        bool any = false;
        foreach (var t in declared)
        {
            if (t.TypeParams.Count > 0) any = true;
            foreach (var m in t.Members)
            {
                if (m.TypeParams != null) any = true;
            }
        }
        Any = any;
    }

    /// <summary>以後は instance を作らず、引くだけにする。</summary>
    public void Freeze()
    {
        _frozen = true;
    }

    /// <summary>以後に作る instance が深すぎるときに error を出す位置 (読んでいる参照の位置: anchor at から offset)。</summary>
    public void At(Anchor at, int offset)
    {
        _at = at;
        _offset = offset;
    }

    private void At(DeclRef d) => At(d.Where(), 0);

    /// <summary>行 r が anchor at から offset の所で断る remark。</summary>
    public static Remark Refused(Refusal r, Anchor at, int offset) => new Remark(r.Code, r.Message, true, r, at, offset);

    /// <summary>
    /// 型の入れ子の深さ: type argument を持たない型は 0、持つ型 (closed な instance、generic な型、List、配列、`T?`、delegate) は 1 + type argument の深さの最大。
    /// </summary>
    public static int Depth(TypeSym t)
    {
        var args = t.Decl != null && t.Decl.OpenArgs != null ? t.Decl.OpenArgs : t.Args;
        if (args == null && t.Ret == null) return 0;
        int d = 0;
        if (args != null)
        {
            foreach (var a in args)
            {
                int x = Depth(a);
                if (x > d) d = x;
            }
        }
        if (t.Ret != null)
        {
            int x = Depth(t.Ret);
            if (x > d) d = x;
        }
        return d + 1;
    }

    // Whether an instance with the type arguments args is within the limit. One that is not (named is how it is written) is reported where the reference being read is
    private bool Within(List<TypeSym> args, string named)
    {
        int d = 0;
        foreach (var a in args)
        {
            int x = Depth(a);
            if (x > d) d = x;
        }
        if (d + 1 <= Assemble.DepthLimit) return true;
        // Runtime: every instance is compiled, so the instances of a program must be finitely many
        Report.Add(Refused(Refusal.Syntax("type arguments nested deeper than " + Assemble.DepthLimit + ": " + named, Reason.Runtime), _at, _offset));
        return false;
    }

    /// <summary>
    /// program が宣言する generic でない型の signature (member の型、parameter の型、実装する interface) が名指す closed な instance を作る。signature は宣言のまま変えない:
    /// 後の段は、signature の型の closed な形を Close で引く。
    /// </summary>
    public void SignatureInstances()
    {
        foreach (var t in _declared)
        {
            if (t.TypeParams.Count > 0 || t.IsRef) continue;
            At(t.Decl);
            foreach (var i in t.Interfaces) Close(i);
            if (t.RecordParams != null)
            {
                foreach (var p in t.RecordParams) Close(p.Type);
            }
            foreach (var m in t.Members) SignatureInstances(m);
            foreach (var ctor in t.Ctors) SignatureInstances(ctor);
        }
    }

    private void SignatureInstances(Symbol s)
    {
        At(s.Decl!.Value);
        Close(s.Type);
        if (s.Params == null) return;
        foreach (var p in s.Params) Close(p.Type);
    }

    /// <summary>型 t の member: 宣言した member (closed な型なら、それを閉じた member) と、t の中に作った closed な generic method (作った順)。</summary>
    public List<Symbol> Members(TypeDeclSym t)
    {
        var r = new List<Symbol>();
        foreach (var m in t.Members) r.Add(m);
        List<Symbol>? made;
        if (_madeIn.TryGetValue(t, out made))
        {
            foreach (var m in made) r.Add(m);
        }
        return r;
    }

    /// <summary>
    /// 型 t が実装する interface の全部を、TypeDeclSym.AllInterfaces と同じ順で、closed な形で並べたもの。宣言した signature は generic な interface を宣言のまま名指すので、
    /// ここで閉じる (closed な instance の interface は作ったときに閉じてある)。
    /// </summary>
    public List<TypeSym> AllInterfaces(TypeDeclSym t)
    {
        var result = new List<TypeSym>();
        var visited = new List<TypeDeclSym>();
        TypeDeclSym? cur = t;
        while (cur != null)
        {
            for (int i = cur.Interfaces.Count - 1; i >= 0; i--) AddInterface(Close(cur.Interfaces[i]), visited, result);
            cur = cur.BaseClass;
        }
        var reversed = new List<TypeSym>();
        for (int i = result.Count - 1; i >= 0; i--) reversed.Add(result[i]);
        return reversed;
    }

    private void AddInterface(TypeSym iface, List<TypeDeclSym> visited, List<TypeSym> result)
    {
        if (iface.Decl == null || visited.Contains(iface.Decl)) return;
        visited.Add(iface.Decl);
        var bases = iface.Decl.Interfaces;
        for (int i = bases.Count - 1; i >= 0; i--) AddInterface(Close(bases[i]), visited, result);
        result.Add(iface);
    }

    // ---- Types ----

    /// <summary>type parameter を持たない型 t の中の generic な型を、closed な型に置き換えた型。何も変わらなければ t 自身。</summary>
    public TypeSym Close(TypeSym t)
    {
        if (t.Args == null && t.Ret == null) return t;
        int i = t.Serial;
        while (_closed.Count <= i) _closed.Add(null);
        var r = _closed[i];
        if (r != null) return r;
        r = CloseCore(t);
        _closed[i] = r;
        return r;
    }

    private TypeSym CloseCore(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
            case TypeKind.Tuple:
                {
                    var open = DeclOf(t);
                    if (open == null || open.TypeParams.Count == 0 || t.Args == null || t.Args.Count == 0) return t;
                    // A type that still has a type parameter in it is the type of a generic method that is not closed: it is closed with the method
                    if (t.ContainsTypeParam()) return t;
                    var closed = Decl(open, t.Args);
                    if (closed == null) return t;
                    return t.Annotated ? closed.Closed!.WithAnnotation() : closed.Closed!;
                }
        }
        List<TypeSym>? args = null;
        if (t.Args != null)
        {
            for (int i = 0; i < t.Args.Count; i++)
            {
                var a = Close(t.Args[i]);
                if (args == null)
                {
                    if (a == t.Args[i]) continue;
                    args = new List<TypeSym>();
                    for (int j = 0; j < i; j++) args.Add(t.Args[j]);
                }
                args.Add(a);
            }
        }
        var ret = t.Ret != null ? Close(t.Ret) : null;
        if (args == null && ret == t.Ret) return t;
        return Rebuilt(t, args != null ? args : t.Args, ret);
    }

    // t with other parts, and the `?` annotation t has
    private static TypeSym Rebuilt(TypeSym t, List<TypeSym>? args, TypeSym? ret)
    {
        var r = t.Table!.With(t, args, ret);
        return t.Annotated ? r.WithAnnotation() : r;
    }

    /// <summary>t の type parameter に type argument を入れ、closed にした型。typeArgs は型の、methodArgs は method の type argument (無ければ null)。</summary>
    public TypeSym Apply(TypeSym t, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        if (typeArgs == null && methodArgs == null || !t.ContainsTypeParam()) return Close(t);
        return Close(Substituted(t, typeArgs, methodArgs));
    }

    // A type parameter written with `?` (`T?` of a parameter that is not limited to structs) is the argument with the `?` when the argument is a reference type, and the argument itself when it is a value
    private static TypeSym Substituted(TypeSym t, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        if (t.Kind == TypeKind.TypeParam)
        {
            var args = t.IsMethodParam ? methodArgs : typeArgs;
            if (args == null || t.Index >= args.Count) return t;
            var a = args[t.Index];
            if (t.Annotated && !a.Annotated && !a.IsValueType && a.Kind != TypeKind.TypeParam) return a.WithAnnotation();
            return a;
        }
        if (t.Args == null && t.Ret == null) return t;
        List<TypeSym>? substituted = null;
        if (t.Args != null)
        {
            substituted = new List<TypeSym>();
            foreach (var a in t.Args) substituted.Add(Substituted(a, typeArgs, methodArgs));
        }
        return Rebuilt(t, substituted, t.Ret != null ? Substituted(t.Ret, typeArgs, methodArgs) : null);
    }

    // The generic declaration a type names: for a tuple, the library's ValueTuple of that many elements
    private TypeDeclSym? DeclOf(TypeSym t)
    {
        if (t.Kind != TypeKind.Tuple) return t.Decl;
        return t.Args != null ? Interner.TupleDecl(t.Args.Count) : null;
    }

    // A type argument as the identity of an instance has it: closed, and without the `?` of a reference type at any depth
    private TypeSym Argument(TypeSym t)
    {
        var c = Close(t);
        if (c.Annotated) c = c.WithoutAnnotation();
        if (c.Args == null && c.Ret == null || c.Decl != null && c.Decl.Open != null) return c;
        bool same = c.Ret == null || Argument(c.Ret) == c.Ret;
        if (c.Args != null)
        {
            foreach (var a in c.Args)
            {
                if (Argument(a) != a) same = false;
            }
        }
        if (same) return c;
        List<TypeSym>? args = null;
        if (c.Args != null)
        {
            args = new List<TypeSym>();
            foreach (var a in c.Args) args.Add(Argument(a));
        }
        return Rebuilt(c, args, c.Ret != null ? Argument(c.Ret) : null);
    }

    /// <summary>generic な型 open を args で閉じた型。同じ (open, args) には同じ TypeDeclSym を返す。深すぎるとき、または assemble の後に無いものは null。</summary>
    public TypeDeclSym? Decl(TypeDeclSym open, List<TypeSym> args)
    {
        var closedArgs = new List<TypeSym>();
        foreach (var a in args) closedArgs.Add(Argument(a));
        var id = InstanceId(open.Id, closedArgs);
        TypeDeclSym? found;
        if (_types.TryGetValue(id, out found)) return found;
        if (_frozen)
        {
            Missed.Add("closed type " + Names.ClosedName(open, closedArgs) + " that assemble did not make");
            return null;
        }
        var name = Names.ClosedName(open, closedArgs);
        if (!Within(closedArgs, name)) return null;
        var outer = open.Outer;
        var t = open.Close(id, name, outer != null ? outer.FullName + "." + name : open.Namespace != "" ? open.Namespace + "." + name : name, closedArgs);
        _types[id] = t;
        Types.Add(t);
        // A type a member of the instance has is named where the member is declared
        var at = _at;
        int offset = _offset;
        At(open.Decl);
        foreach (var i in open.Interfaces) t.Interfaces.Add(Apply(i, closedArgs, null));
        if (open.RecordParams != null)
        {
            t.RecordParams = new List<ParamSym>();
            foreach (var p in open.RecordParams) t.RecordParams.Add(Param(p, closedArgs, null));
        }
        foreach (var m in open.Members) t.AddMember(Member(m, t, m.Name, closedArgs, null));
        foreach (var ctor in open.Ctors) t.AddCtor(Member(ctor, t, name, closedArgs, null));
        // The closed generic methods of the interfaces the type implements are made in it too
        int known = _interfaceMethods.Count;
        for (int k = 0; k < known; k++) Implement(t, _interfaceMethods[k]);
        At(at, offset);
        return t;
    }

    // The identity of the instance of an entity with the type arguments args (types without a type parameter)
    private EntityId InstanceId(EntityId generic, List<TypeSym> args)
    {
        var ids = new List<Hash128>();
        foreach (var a in args) ids.Add(a.Id);
        return _ids.Instance(generic, ids);
    }

    private ParamSym Param(ParamSym p, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        var r = new ParamSym(p.Name, Apply(p.Type, typeArgs, methodArgs));
        r.IsOut = p.IsOut;
        r.IsByRef = p.IsByRef;
        r.Decl = p.Decl;
        r.HasDefault = p.HasDefault;
        r.IsThis = p.IsThis;
        return r;
    }

    // The identity of the member m of owner closed with methodArgs: the open member's instance with the type arguments of owner (when owner is closed), then methodArgs
    private EntityId MemberId(Symbol m, TypeDeclSym owner, List<TypeSym>? methodArgs)
    {
        var args = new List<TypeSym>();
        if (owner.OpenArgs != null)
        {
            foreach (var a in owner.OpenArgs) args.Add(a);
        }
        if (methodArgs != null)
        {
            foreach (var a in methodArgs) args.Add(a);
        }
        return InstanceId(m.Open != null ? m.Open.Id! : m.Id!, args);
    }

    // The member m with its types substituted, as a member of owner. Where it is declared is where a type it has is named
    private Symbol Member(Symbol m, TypeDeclSym owner, string name, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        var at = _at;
        int offset = _offset;
        if (m.Owner != null && m.IsDeclared) At(m.Decl!.Value);
        var s = new Symbol(m.Kind, name, Apply(m.Type, typeArgs, methodArgs), m, methodArgs);
        s.Id = MemberId(m, owner, methodArgs);
        s.Owner = owner;
        s.IsStatic = m.IsStatic;
        if (m.Params != null)
        {
            s.Params = new List<ParamSym>();
            foreach (var p in m.Params) s.Params.Add(Param(p, typeArgs, methodArgs));
        }
        s.DeclaredAs(m);
        s.IsConst = m.IsConst;
        s.HasGetter = m.HasGetter;
        s.HasSetter = m.HasSetter;
        s.IsAuto = m.IsAuto;
        s.IsInit = m.IsInit;
        s.IsReadonly = m.IsReadonly;
        s.Builtin = m.Builtin;
        s.BuiltinOwner = m.BuiltinOwner;
        s.IsExtension = m.IsExtension;
        s.TypeRef = m.TypeRef;
        // A generic method of a generic type stays generic in the closed type: it is closed where a call names its own type arguments
        if (m.TypeParams != null && methodArgs == null)
        {
            s.TypeParams = m.TypeParams;
            s.TypeParamClass = m.TypeParamClass;
            if (m.TypeParamConstraints != null)
            {
                s.TypeParamConstraints = new List<List<TypeSym>>();
                foreach (var list in m.TypeParamConstraints)
                {
                    var closed = new List<TypeSym>();
                    foreach (var c in list) closed.Add(Apply(c, typeArgs, null));
                    s.TypeParamConstraints.Add(closed);
                }
            }
        }
        At(at, offset);
        return s;
    }

    // ---- Members ----

    /// <summary>型の上で名指す member s: s を宣言した型が generic なら、それを closedOwnerArgs (closed な型) で閉じた型の member。</summary>
    public Symbol Static(Symbol s, List<TypeSym> closedOwnerArgs)
    {
        var owner = s.Owner;
        if (owner == null || owner.TypeParams.Count == 0) return s;
        var closed = Decl(owner, closedOwnerArgs);
        if (closed == null) return s;
        return s.Kind == SymKind.Ctor ? closed.Ctors[s.Slot] : closed.Members[s.Slot];
    }

    /// <summary>
    /// 値の上で名指す member s の、値の closed な型 closed の member。on は open な body での値の型。type parameter の値の上で読む interface の member は、
    /// type argument がそれを実装する member。
    /// </summary>
    public Symbol MemberOn(Symbol s, TypeSym on, TypeSym closed)
    {
        var d = closed.Kind == TypeKind.Nullable ? closed.Elem.Decl : closed.Decl;
        if (d == null) return s;
        // An element of a tuple is a field of the closed ValueTuple
        if (s.Owner == null)
        {
            var named = s.Builtin == "" ? d.Lookup(s.Name) : null;
            return named != null && named.Count > 0 ? named[0] : s;
        }
        if (s.Owner == d) return s;
        if (d.Open == s.Owner) return d.Members[s.Slot];
        Symbol? declared = null;
        foreach (var i in AllInterfaces(d))
        {
            if (i.Decl == s.Owner) declared = s;
            else if (i.Decl != null && i.Decl.Open == s.Owner) declared = i.Decl.Members[s.Slot];
        }
        if (declared == null) return s;
        if (on.Kind != TypeKind.TypeParam || d.IsInterface) return declared;
        var impl = Implementation(d, declared);
        return impl != null ? impl : declared;
    }

    // ---- Methods ----

    /// <summary>generic な method (generic でない型か closed な型の member) を args で閉じた method。同じ (method, args) には同じ Symbol を返す。作れないときは null。</summary>
    public Symbol? Method(Symbol generic, List<TypeSym> args)
    {
        var owner = generic.Owner!;
        var closedArgs = new List<TypeSym>();
        foreach (var a in args) closedArgs.Add(Argument(a));
        var id = MemberId(generic, owner, closedArgs);
        Symbol? found;
        if (_methods.TryGetValue(id, out found)) return found;
        if (_frozen)
        {
            Missed.Add("closed method " + Names.ClosedMethodName(generic, closedArgs) + " of " + owner.Name + " that assemble did not make");
            return null;
        }
        // A method that implements a generic method of an interface is made with it, under its name
        var declared = InterfaceMethod(generic);
        if (declared != generic)
        {
            if (Method(declared, closedArgs) == null) return null;
            if (_methods.TryGetValue(id, out found)) return found;
        }
        var all = new List<TypeSym>();
        if (owner.OpenArgs != null)
        {
            foreach (var a in owner.OpenArgs) all.Add(a);
        }
        foreach (var a in closedArgs) all.Add(a);
        if (!Within(all, owner.Name + "." + Names.ClosedMethodName(generic, closedArgs))) return null;
        return Add(generic, owner, closedArgs);
    }

    // The symbol of a closed generic method. Its name in the symbol table is not the name of a member the program can write (`<`), and its text in the IL comes from IlNames.MethodName
    private Symbol? Add(Symbol generic, TypeDeclSym owner, List<TypeSym> closedArgs)
    {
        var s = Member(generic, owner, Names.ClosedMethodName(generic, closedArgs), null, closedArgs);
        _methods[s.Id!] = s;
        List<Symbol>? made;
        if (!_madeIn.TryGetValue(owner, out made))
        {
            made = new List<Symbol>();
            _madeIn[owner] = made;
        }
        made.Add(s);
        Methods.Add(s);
        if (owner.IsInterface)
        {
            _interfaceMethods.Add(s);
            foreach (var t in _declared)
            {
                if (t.TypeParams.Count == 0 && !t.IsRef) Implement(t, s);
            }
            int known = Types.Count;
            for (int k = 0; k < known; k++) Implement(Types[k], s);
        }
        return s;
    }

    // The closed generic method of an interface, made in a type that implements the interface (under the name it has in the interface)
    private void Implement(TypeDeclSym type, Symbol declared)
    {
        if (type.IsInterface) return;
        var iface = declared.Owner!;
        bool implements = false;
        foreach (var i in AllInterfaces(type))
        {
            if (i.Decl == iface) implements = true;
        }
        if (!implements) return;
        var generic = declared.Open!;
        Symbol? impl = null;
        foreach (var m in type.Members)
        {
            if (m.Kind == SymKind.Method && m.TypeParams != null && Names.Method(m) == Names.Method(generic)) impl = m;
        }
        if (impl == null || _methods.ContainsKey(MemberId(impl, type, declared.MethodArgs))) return;
        Add(impl, type, declared.MethodArgs!);
    }

    // The generic method of an interface that a method of a class implements (the method itself when there is none)
    private Symbol InterfaceMethod(Symbol m)
    {
        if (m.IsStatic || m.Owner == null || m.Owner.IsInterface) return m;
        foreach (var iface in AllInterfaces(m.Owner))
        {
            foreach (var cand in iface.Decl!.Members)
            {
                if (cand.Kind == SymKind.Method && cand.TypeParams != null && cand.Name == m.Name && Names.Method(cand) == Names.Method(m)) return cand;
            }
        }
        return m;
    }

    /// <summary>interface の member を、型 type の中で実装する member。無ければ null。</summary>
    public static Symbol? Implementation(TypeDeclSym type, Symbol declared)
    {
        Symbol? found = null;
        foreach (var m in type.Members)
        {
            if (m.Kind != declared.Kind || m.IsStatic != declared.IsStatic || m.ParamCount != declared.ParamCount) continue;
            if ((m.Open != null ? m.Open.Name : m.Name) != (declared.Open != null ? declared.Open.Name : declared.Name)) continue;
            if ((m.TypeParams != null) != (declared.TypeParams != null)) continue;
            bool same = true;
            for (int i = 0; i < m.ParamCount; i++)
            {
                if (m.Params![i].Type.Canon != declared.Params![i].Type.Canon) same = false;
            }
            if (same) found = m;
        }
        return found;
    }
}
