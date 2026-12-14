using System.Collections.Generic;

namespace Tcs;

// Instantiation: every generic type and method is bound once, with its type parameters open, and each closed instance the program uses is made here
// by substituting the type arguments into what the binder made: the symbols of the declaration, and the bound tree of each body.
// Nothing here reads syntax, looks a name up or resolves an overload.
//
// What an instance is. A closed type (`Box<int>`, a tuple `(int, string)`, which is the library's `System.ValueTuple<int, string>`) is a TypeDeclSym of its own
// with no type parameter: its name is IlNames.ClosedToken of its key (`Box_of_int`), its members are the members of the generic type at the same position (Symbol.Slot)
// with their types substituted, and TypeDeclSym.Open / OpenArgs say what it closes. A closed generic method is a Symbol of the type that declares it
// (`Id_of_int`, Symbol.Open is the generic method). The backends see only these: the IL has no type parameter and no generic type.
//
// Identity. An instance is (the generic, its type arguments): Instances keeps one TypeDeclSym for each key of a closed type and one Symbol for each key of a closed method,
// so every path to `Box<int>` gives the same symbols. The key writes a type argument without the `?` of a reference type and without tuple element names:
// those do not make another type. A type that names a closed type is the one TypeSym the instance has (TypeDeclSym.Closed), or a copy of it with the `?`.
//
// Which instances exist. Instances are made when something names them: the exporter closes the signatures and the bodies of every type and method that is not generic,
// each closed body names more instances, and the exporter builds those in turn until none is new (IlExporter). A closed type has all its members.
// A generic method of an interface, closed, is also made in every type that implements the interface, under the same name, since a call through the interface
// finds it by that name. A program that never stops naming new instances (`class A<T> { A<List<T>> next; }`) is stopped at 256 instances.
//
// What depends on the type argument in a body, and how substitution decides it (Instantiator). The binder decides on the open body what C# decides there:
// the overload a call names, the operator, the conversions that exist. Those stay as bound. What C# leaves to the type argument is in the tree as a node on a type parameter,
// and is given its form for the argument here:
//   - the default value (BoundDefault of T): the literal of the argument (0, false, null), or the default value of a struct;
//   - `new T()` (BoundNew of T with no constructor): a new object by the constructor with no parameter, or the default value of a struct;
//   - the text of a value of T (HeldToText on T): the text conversion of the argument, or the call of the ToString() it declares;
//   - a conversion from or to T (to object, to an interface, a cast): the conversion between the closed types (a box, a reference, an unbox, a cast, or nothing);
//   - a member called or read on a value of T (a member of an interface T is limited to): the member of the argument that implements it;
//   - `==` and `!=` between two values of T (C# allows them for `where T : class`): the identity of the two objects, whatever the argument declares;
//   - a tuple (BoundTuple, an element): the constructor and the fields of the closed ValueTuple struct;
//   - the variable of a type pattern on an input of T: whether it can take the value is checked for the argument.
// What has no form for an argument (a default value, a conversion, a text, a pattern variable the IL has none for) is refused for that instance (Instantiator.Refused),
// and the compile reports it where the generic body is.
// Everything else that depends on a type reads the type where it is used (which values are copied, how a pattern tests, what a collection holds, a lifted operator):
// those passes run on the closed tree, after this one, and see only closed types.
//
// A body that names no generic is not built again: every part of a tree is the part itself when nothing in it changes.
public sealed class Instances
{
    private readonly Compilation _c;
    // Key of a closed type → the closed type; key of a closed method (`owner key::name<args>`) → the closed method
    private readonly Dictionary<string, TypeDeclSym> _types = new Dictionary<string, TypeDeclSym>();
    private readonly Dictionary<string, Symbol> _methods = new Dictionary<string, Symbol>();
    // The closed names in use (a type's name, or `owner key::name` for a method), so that two keys never share one
    private readonly HashSet<string> _taken = new HashSet<string>();
    // The closed generic methods of interfaces: each is made in every type that implements the interface
    private readonly List<Symbol> _interfaceMethods = new List<Symbol>();

    // Whether the program declares a generic type or method (a tuple is one of the library). When it does not, no body has anything to close
    public readonly bool Any;
    // Why instantiation stopped ("" when it did not): the compile reports it and makes no IL
    public string Error = "";
    // The closed types and the closed methods, in the order they were made
    public readonly List<TypeDeclSym> Types = new List<TypeDeclSym>();
    public readonly List<Symbol> Methods = new List<Symbol>();

    // The table the closed types are made in
    public TypeTable Interner => _c.Interner;

    public Instances(Compilation c)
    {
        _c = c;
        bool any = false;
        foreach (var t in c.Types)
        {
            if (t.TypeParams.Count > 0) any = true;
            foreach (var m in t.Members)
            {
                if (m.TypeParams != null) any = true;
            }
        }
        Any = any;
    }

    /// <summary>program が宣言する generic でない型の signature (member の型、parameter の型、実装する interface) を closed にする。closed な tree が指す symbol は closed な型だけを持つ。</summary>
    public void CloseDeclarations()
    {
        if (!Any) return;
        foreach (var t in _c.Types)
        {
            if (t.TypeParams.Count > 0 || t.IsRef) continue;
            for (int i = 0; i < t.Interfaces.Count; i++) t.Interfaces[i] = Close(t.Interfaces[i]);
            if (t.RecordParams != null)
            {
                foreach (var p in t.RecordParams) p.Type = Close(p.Type);
            }
            // A closed generic method made on the way is closed already
            int members = t.Members.Count;
            for (int i = 0; i < members; i++) CloseSignature(t.Members[i]);
            foreach (var ctor in t.Ctors) CloseSignature(ctor);
        }
    }

    private void CloseSignature(Symbol s)
    {
        s.Type = Close(s.Type);
        if (s.Params == null) return;
        foreach (var p in s.Params) p.Type = Close(p.Type);
    }

    // ---- Types ----

    /// <summary>type parameter を持たない型 t の中の generic な型を、closed な型に置き換えた型。何も変わらなければ t 自身。</summary>
    public TypeSym Close(TypeSym t)
    {
        if (t.Args == null && t.Ret == null) return t;
        if (t.ClosedBy == this) return t.ClosedForm!;
        var r = CloseCore(t);
        // Only a type that names a generic of this program is given its closed form to keep: a type with nothing to close can be one every compile shares
        // (the signature of a built-in member), which must not hold on to this compile
        if (r != t)
        {
            t.ClosedForm = r;
            t.ClosedBy = this;
        }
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
        TypeDeclSym? vt;
        if (t.Args != null && _c.TypesByFullName.TryGetValue("System.ValueTuple" + t.Args.Count, out vt)) return vt;
        return null;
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

    /// <summary>generic な型 open を args で閉じた型。同じ (open, args) には同じ TypeDeclSym を返す。作れないときは null (理由は Error)。</summary>
    public TypeDeclSym? Decl(TypeDeclSym open, List<TypeSym> args)
    {
        var closedArgs = new List<TypeSym>();
        foreach (var a in args) closedArgs.Add(Argument(a));
        bool tuple = IsValueTuple(open);
        string key = tuple ? "(" + ArgsKey(closedArgs).Replace(",", ", ") + ")" : "global::" + open.FullName + "<" + ArgsKey(closedArgs) + ">";
        TypeDeclSym? found;
        if (_types.TryGetValue(key, out found)) return found;
        if (Error != "") return null;
        if (!tuple && open.Outer == null && open.Namespace != "") return Fail("C specialization requires top-level or nested generic types");
        if ((open.Modifiers & Mods.Partial) != 0) return Fail("C specialization does not support partial generic types");
        if (_types.Count + _methods.Count >= 256) return Fail("C generic specialization exceeds 256 closed classes");
        var name = IlNames.ClosedToken(key);
        if (_c.TypesByFullName.ContainsKey(name) || _taken.Contains(name)) return Fail("C specialization name conflicts with " + name);
        _taken.Add(name);
        var outer = tuple ? null : open.Outer;
        var t = open.Close(InstanceId(open.Id, closedArgs), name, outer != null ? outer.FullName + "." + name : name, outer != null ? open.Namespace : "");
        t.Outer = outer;
        t.Scope = open.Scope;
        t.IsStatic = open.IsStatic;
        t.Order = open.Order;
        t.IsImmutable = open.IsImmutable;
        t.MembersDeclared = true;
        t.Open = open;
        t.OpenArgs = closedArgs;
        t.Closed = _c.Interner.OfDecl(t, null);
        _types[key] = t;
        Types.Add(t);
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
        return t;
    }

    // The identity of the instance of an entity with the type arguments args (types without a type parameter)
    private EntityId InstanceId(EntityId generic, List<TypeSym> args)
    {
        var ids = new List<Hash128>();
        foreach (var a in args) ids.Add(a.Id);
        return _c.Ids.Instance(generic, ids);
    }

    private TypeDeclSym? Fail(string error)
    {
        Error = error;
        return null;
    }

    private static bool IsValueTuple(TypeDeclSym t)
    {
        return t.IsStruct && t.File.IsLibrary && t.FullName.StartsWith("System.ValueTuple");
    }

    private ParamSym Param(ParamSym p, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        var r = new ParamSym(p.Name, Apply(p.Type, typeArgs, methodArgs));
        r.IsOut = p.IsOut;
        r.IsByRef = p.IsByRef;
        r.Default = p.Default;
        r.IsThis = p.IsThis;
        return r;
    }

    // The member m with its types substituted, as a member of owner. Its identity is the open member's instance with the type arguments of owner (when owner is closed),
    // then methodArgs
    private Symbol Member(Symbol m, TypeDeclSym owner, string name, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs)
    {
        var s = new Symbol(m.Kind, name, Apply(m.Type, typeArgs, methodArgs));
        var args = new List<TypeSym>();
        if (owner.OpenArgs != null)
        {
            foreach (var a in owner.OpenArgs) args.Add(a);
        }
        if (methodArgs != null)
        {
            foreach (var a in methodArgs) args.Add(a);
        }
        s.Id = InstanceId(m.Open != null ? m.Open.Id! : m.Id!, args);
        s.Owner = owner;
        s.IsStatic = m.IsStatic;
        if (m.Params != null)
        {
            s.Params = new List<ParamSym>();
            foreach (var p in m.Params) s.Params.Add(Param(p, typeArgs, methodArgs));
        }
        s.DeclaredAs(m);
        s.IsConst = m.IsConst;
        s.ConstVal = m.ConstVal;
        s.HasGetter = m.HasGetter;
        s.HasSetter = m.HasSetter;
        s.IsAuto = m.IsAuto;
        s.IsInit = m.IsInit;
        s.IsReadonly = m.IsReadonly;
        s.Builtin = m.Builtin;
        s.BuiltinOwner = m.BuiltinOwner;
        s.IsExtension = m.IsExtension;
        s.ConstState = m.ConstState;
        s.TypeRef = m.TypeRef;
        s.Open = m;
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
        return s;
    }

    // ---- Methods ----

    /// <summary>generic な method (generic でない型か closed な型の member) を args で閉じた method。同じ (method, args) には同じ Symbol を返す。作れないときは null。</summary>
    public Symbol? Method(Symbol generic, List<TypeSym> args)
    {
        var owner = generic.Owner!;
        var closedArgs = new List<TypeSym>();
        foreach (var a in args) closedArgs.Add(Argument(a));
        string argsKey = ArgsKey(closedArgs);
        string key = Key(Self(owner)) + "::" + IlNames.MethodName(generic) + "<" + argsKey + ">";
        Symbol? found;
        if (_methods.TryGetValue(key, out found)) return found;
        if (Error != "") return null;
        // A method that implements a generic method of an interface is made with it, under its name
        var declared = InterfaceMethod(generic);
        if (declared != generic)
        {
            if (Method(declared, closedArgs) == null) return null;
            if (_methods.TryGetValue(key, out found)) return found;
        }
        if (_types.Count + _methods.Count >= 256)
        {
            Error = "C generic specialization exceeds 256 closed classes";
            return null;
        }
        return Add(generic, owner, key, closedArgs);
    }

    // The symbol of a closed generic method. Its name in the symbol table is not the name of a member the program can write (`<`), and its text in the IL comes from IlNames.MethodName
    private Symbol? Add(Symbol generic, TypeDeclSym owner, string key, List<TypeSym> closedArgs)
    {
        var s = Member(generic, owner, generic.Name + "<" + ArgsKey(closedArgs) + ">", null, closedArgs);
        s.MethodArgs = closedArgs;
        _methods[key] = s;
        owner.AddMember(s);
        Methods.Add(s);
        if (owner.IsInterface)
        {
            _interfaceMethods.Add(s);
            foreach (var t in _c.Types)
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
        if (type.IsInterface || Error != "") return;
        var iface = declared.Owner!;
        bool implements = false;
        foreach (var i in IlTypes.AllInterfaces(type))
        {
            if (i.Decl == iface) implements = true;
        }
        if (!implements) return;
        var generic = declared.Open!;
        Symbol? impl = null;
        foreach (var m in type.Members)
        {
            if (m.Kind == SymKind.Method && m.TypeParams != null && IlNames.MethodName(m) == IlNames.MethodName(generic)) impl = m;
        }
        if (impl == null) return;
        string key = Key(Self(type)) + "::" + IlNames.MethodName(impl) + "<" + ArgsKey(declared.MethodArgs!) + ">";
        if (_methods.ContainsKey(key)) return;
        Add(impl, type, key, declared.MethodArgs!);
    }

    // The generic method of an interface that a method of a class implements (the method itself when there is none)
    private static Symbol InterfaceMethod(Symbol m)
    {
        if (m.IsStatic || m.Owner == null || m.Owner.IsInterface) return m;
        foreach (var iface in IlTypes.AllInterfaces(m.Owner))
        {
            foreach (var cand in iface.Decl!.Members)
            {
                if (cand.Kind == SymKind.Method && cand.TypeParams != null && cand.Name == m.Name && IlNames.MethodName(cand) == IlNames.MethodName(m)) return cand;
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

    // ---- Keys ----

    // The type a declaration is, as a key names it
    private static TypeSym Self(TypeDeclSym t)
    {
        return t.Closed != null ? t.Closed : t.SelfType();
    }

    // The key of a type: the generic and its type arguments as C# writes them. Tuple element names and the `?` of a reference type do not make distinct types
    private static string Key(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Tuple: return "(" + ArgsKey(t.Args!).Replace(",", ", ") + ")";
            case TypeKind.Array: return Key(t.Elem) + "[]";
            case TypeKind.Nullable: return Key(t.Elem) + "?";
            case TypeKind.List: return "List<" + ArgsKey(t.Args!) + ">";
            case TypeKind.Dict: return "Dictionary<" + ArgsKey(t.Args!) + ">";
            case TypeKind.HashSet: return "HashSet<" + ArgsKey(t.Args!) + ">";
            case TypeKind.Queue: return "Queue<" + ArgsKey(t.Args!) + ">";
            case TypeKind.KeyValuePair: return "KeyValuePair<" + ArgsKey(t.Args!) + ">";
            case TypeKind.KeyCollection: return "Dictionary<" + ArgsKey(t.Args!) + ">.KeyCollection";
            case TypeKind.ValueCollection: return "Dictionary<" + ArgsKey(t.Args!) + ">.ValueCollection";
            case TypeKind.Delegate:
                {
                    var all = new List<TypeSym>();
                    foreach (var a in t.Args!) all.Add(a);
                    if (t.Ret!.Kind != TypeKind.Void) all.Add(t.Ret);
                    return (t.Ret.Kind == TypeKind.Void ? "Action" : "Func") + "<" + ArgsKey(all) + ">";
                }
            case TypeKind.TypeParam: return t.Name;
        }
        if (t.Decl != null)
        {
            // A closed type is named by what it closes
            if (t.Decl.Open != null)
            {
                if (IsValueTuple(t.Decl.Open)) return "(" + ArgsKey(t.Decl.OpenArgs!).Replace(",", ", ") + ")";
                return "global::" + t.Decl.Open.FullName + "<" + ArgsKey(t.Decl.OpenArgs!) + ">";
            }
            if (t.Args != null && t.Args.Count > 0) return "global::" + t.Decl.FullName + "<" + ArgsKey(t.Args) + ">";
            return "global::" + t.Decl.FullName;
        }
        return IlTypes.Display(t.WithoutAnnotation());
    }

    private static string ArgsKey(List<TypeSym> args)
    {
        var parts = new List<string>();
        foreach (var a in args) parts.Add(Key(a));
        return string.Join(",", parts);
    }
}

// The bound tree of one body with the type arguments of an instance substituted (typeArgs: those of the type the body is a member of, methodArgs: those of the generic method
// it is the body of; each null when there is none), and with every generic it names replaced by its closed instance. A body that is not of a generic is given the same way
// with no type argument: what it names is closed. See the comment of Instances for what is decided here.
public sealed class Instantiator : TempSource
{
    private readonly Instances _instances;
    private readonly List<TypeSym>? _typeArgs;
    private readonly List<TypeSym>? _methodArgs;
    private readonly bool _substitutes;
    // The locals of the body whose type changes, and what stands for each in the closed body
    private Dictionary<LocalSym, LocalSym>? _locals;
    // The types substituted so far
    private Dictionary<TypeSym, TypeSym>? _substituted;
    private int _temps;
    // The statement being closed: where a refusal is reported
    private IlPos? _at;
    // What has no closed form for these type arguments, with where it is written
    public readonly List<Diagnostic> Refused = new List<Diagnostic>();

    // temps is how many temporaries the builder made in the open body
    public Instantiator(Instances instances, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs, int temps)
    {
        _temps = temps;
        _instances = instances;
        _typeArgs = typeArgs;
        _methodArgs = methodArgs;
        _substitutes = typeArgs != null || methodArgs != null;
    }

    public BoundBlock Body(BoundBlock body)
    {
        return Block(body);
    }

    public BoundExpr Value(BoundExpr value)
    {
        return Expr(value);
    }

    public TypeSym Type(TypeSym t)
    {
        if (t.Args == null && t.Ret == null && t.Kind != TypeKind.TypeParam) return t;
        if (!_substitutes) return _instances.Close(t);
        if (_substituted == null) _substituted = new Dictionary<TypeSym, TypeSym>();
        TypeSym? r;
        if (_substituted.TryGetValue(t, out r)) return r;
        r = _instances.Apply(t, _typeArgs, _methodArgs);
        // A Dictionary or a HashSet of a type parameter: the key of this instance (the type as written was checked where it is written)
        if (t.ContainsTypeParam())
        {
            var key = Subset.KeyRefusalIn(r);
            // Runtime: no output has keys of value equality, float or delegate types
            if (key != null) No(Refusal.Syntax(key, Reason.Runtime), null);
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

    public LocalSym Local(LocalSym l)
    {
        var t = Type(l.Type);
        if (t == l.Type) return l;
        if (_locals == null) _locals = new Dictionary<LocalSym, LocalSym>();
        LocalSym? r;
        if (_locals.TryGetValue(l, out r)) return r;
        r = new LocalSym(l.Name, t);
        r.IlName = l.IlName;
        r.IsParam = l.IsParam;
        r.IsOut = l.IsOut;
        r.IsConst = l.IsConst;
        r.ConstVal = l.ConstVal;
        r.Tracked = l.Tracked;
        r.Captured = l.Captured;
        r.Depth = l.Depth;
        _locals[l] = r;
        return r;
    }

    // Like the builder, a refusal is reported where the statement it is in starts
    private void No(Refusal r, IlPos? at)
    {
        if (_at != null && _at.Source != null) at = _at;
        if (at != null && at.Source != null) Refused.Add(Diagnostic.Of(r, at.Source, at.Pos));
        else if (_instances.Error == "") _instances.Error = r.Message;
    }

    // ---- Members ----

    // A static member of a type: the member of the closed type when the type that declares it is generic (ownerArgs is its type arguments as the open body names them)
    private Symbol Static(Symbol s, List<TypeSym>? ownerArgs)
    {
        var owner = s.Owner;
        if (owner == null || owner.TypeParams.Count == 0 || ownerArgs == null) return s;
        var closed = _instances.Decl(owner, Types(ownerArgs));
        if (closed == null) return s;
        return s.Kind == SymKind.Ctor ? closed.Ctors[s.Slot] : closed.Members[s.Slot];
    }

    // A member read or called on a value: the member of the closed type of the value. on is the type the open body has for the value, and closed the type it has here.
    // A member of an interface that is read on a value of a type parameter is the member of the argument that implements it
    private Symbol Instance(Symbol s, TypeSym on, TypeSym closed)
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
        foreach (var i in IlTypes.AllInterfaces(d))
        {
            if (i.Decl == s.Owner) declared = s;
            else if (i.Decl != null && i.Decl.Open == s.Owner) declared = i.Decl.Members[s.Slot];
        }
        if (declared == null) return s;
        if (on.Kind != TypeKind.TypeParam || d.IsInterface) return declared;
        var impl = Instances.Implementation(d, declared);
        return impl != null ? impl : declared;
    }

    // ---- Statements ----

    private BoundBlock Block(BoundBlock block)
    {
        var stats = Stats(block.Stats);
        return stats == block.Stats ? block : new BoundBlock(stats);
    }

    private BoundBlock? BlockOrNull(BoundBlock? block)
    {
        return block != null ? Block(block) : null;
    }

    private List<BoundStat> Stats(List<BoundStat> list)
    {
        List<BoundStat>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Stat(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<BoundStat>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private BoundStat Stat(BoundStat s)
    {
        var outer = _at;
        if (s.Origin != null) _at = s.Origin;
        var r = StatAt(s);
        _at = outer;
        return r;
    }

    private BoundStat StatAt(BoundStat s)
    {
        if (s is BoundExprStat stat)
        {
            var e = Expr(stat.E);
            return e == stat.E ? s : stat with { E = e };
        }
        if (s is BoundLocalDecl decl)
        {
            var local = Local(decl.Local);
            var init = decl.Init != null ? Expr(decl.Init) : null;
            var type = Type(decl.DeclaredType);
            // A `var` of a type parameter shows the `?` of its context on the parameter, not on the argument
            if (decl.DeclaredType.Kind == TypeKind.TypeParam && decl.DeclaredType.Annotated && !decl.Local.Type.Annotated) type = local.Type;
            return local == decl.Local && init == decl.Init && type == decl.DeclaredType ? s : new BoundLocalDecl(local, init, type, decl.Origin);
        }
        if (s is BoundIf branch)
        {
            var cond = Expr(branch.Cond);
            var then = Block(branch.Then);
            var otherwise = BlockOrNull(branch.Else);
            return cond == branch.Cond && then == branch.Then && otherwise == branch.Else ? s : new BoundIf(cond, then, otherwise, branch.Origin);
        }
        if (s is BoundReturn ret)
        {
            var value = ret.Value != null ? Expr(ret.Value) : null;
            return value == ret.Value ? s : new BoundReturn(value, ret.Origin);
        }
        if (s is BoundWhile loop)
        {
            var cond = Expr(loop.Cond);
            var body = Block(loop.Body);
            var step = BlockOrNull(loop.Step);
            return cond == loop.Cond && body == loop.Body && step == loop.Step ? s : new BoundWhile(cond, body, step, loop.Origin);
        }
        if (s is BoundDoWhile repeat)
        {
            var body = Block(repeat.Body);
            var cond = Expr(repeat.Cond);
            return cond == repeat.Cond && body == repeat.Body ? s : new BoundDoWhile(body, cond, repeat.Origin);
        }
        if (s is BoundCount count)
        {
            var local = Local(count.Local);
            var start = Expr(count.Start);
            var limit = Expr(count.Limit);
            var body = Block(count.Body);
            return local == count.Local && start == count.Start && limit == count.Limit && body == count.Body ? s : new BoundCount(local, start, limit, count.Inclusive, body, count.Origin);
        }
        if (s is BoundScope scope)
        {
            var body = Block(scope.Body);
            return body == scope.Body ? s : new BoundScope(body, scope.Origin);
        }
        if (s is BoundForeach each)
        {
            var local = Local(each.Local);
            var collection = Expr(each.Collection);
            var body = Block(each.Body);
            return local == each.Local && collection == each.Collection && body == each.Body ? s : new BoundForeach(local, collection, body, each.Origin);
        }
        if (s is BoundMultiAssign multi)
        {
            var targets = Exprs(multi.Targets);
            var before = Block(multi.Before);
            var values = Exprs(multi.Values);
            return targets == multi.Targets && before == multi.Before && values == multi.Values ? s : new BoundMultiAssign(targets, before, values, multi.Origin);
        }
        if (s is BoundSwitch sw)
        {
            var input = Expr(sw.Input);
            List<BoundSwitchSection>? sections = null;
            for (int i = 0; i < sw.Sections.Count; i++)
            {
                var x = Section(sw.Sections[i], sw.Input.Type, input.Type);
                if (sections == null)
                {
                    if (x == sw.Sections[i]) continue;
                    sections = new List<BoundSwitchSection>();
                    for (int j = 0; j < i; j++) sections.Add(sw.Sections[j]);
                }
                sections.Add(x);
            }
            return input == sw.Input && sections == null ? s : new BoundSwitch(input, sections != null ? sections : sw.Sections, sw.Origin);
        }
        return s;
    }

    private BoundSwitchSection Section(BoundSwitchSection section, TypeSym on, TypeSym input)
    {
        List<BoundCase>? cases = null;
        for (int i = 0; i < section.Cases.Count; i++)
        {
            var x = Case(section.Cases[i], on, input);
            if (cases == null)
            {
                if (x == section.Cases[i]) continue;
                cases = new List<BoundCase>();
                for (int j = 0; j < i; j++) cases.Add(section.Cases[j]);
            }
            cases.Add(x);
        }
        var body = Block(section.Body);
        return cases == null && body == section.Body ? section : new BoundSwitchSection(cases != null ? cases : section.Cases, section.Default, body, section.Origin);
    }

    private BoundCase Case(BoundCase c, TypeSym on, TypeSym input)
    {
        var pattern = Pattern(c.Pattern, on, input);
        var local = c.Local != null ? Local(c.Local) : null;
        Variable(pattern, local, on, input);
        var when = c.When != null ? Expr(c.When) : null;
        return pattern == c.Pattern && local == c.Local && when == c.When ? c : new BoundCase(pattern, local, when);
    }

    // The variable of a type pattern on an input of a type parameter takes the value only from an input its argument allows
    private void Variable(BoundPattern pattern, LocalSym? local, TypeSym on, TypeSym input)
    {
        if (local == null || on.Kind != TypeKind.TypeParam || !(pattern is BoundTypePattern typed)) return;
        // A variable of a reference type takes an object: a value of a value type is not one in the IL
        if (!BoundTypes.TakesValue(input, typed.Target) || !typed.Target.IsValueType && input.IsValueType) No(Refusal.Syntax("pattern variable of " + typed.Target.Name + " on " + input.Name, Reason.Semantic), typed.Origin);
    }

    // A pattern on an input the open body has as the type on, and this body as the type input
    private BoundPattern Pattern(BoundPattern p, TypeSym on, TypeSym input)
    {
        if (p is BoundConstantPattern constant)
        {
            var value = (BoundLiteral)Expr(constant.Value);
            return value == constant.Value ? p : new BoundConstantPattern(value, constant.Origin);
        }
        if (p is BoundRelationalPattern relational)
        {
            var value = (BoundLiteral)Expr(relational.Value);
            return value == relational.Value ? p : new BoundRelationalPattern(relational.Op, value, relational.Origin);
        }
        if (p is BoundTypePattern typed)
        {
            var target = Type(typed.Target);
            return target == typed.Target ? p : new BoundTypePattern(target, typed.Origin);
        }
        if (p is BoundPropertyPattern property)
        {
            var target = property.Target != null ? Type(property.Target) : null;
            var ownerOn = property.Target != null ? property.Target : on;
            var owner = target != null ? target : input;
            List<BoundMemberPattern>? members = null;
            for (int i = 0; i < property.Members.Count; i++)
            {
                var m = property.Members[i];
                var member = Instance(m.Member, ownerOn, owner);
                var type = Type(m.Type);
                var inner = Pattern(m.Pattern, m.Type, type);
                var x = member == m.Member && type == m.Type && inner == m.Pattern ? m : new BoundMemberPattern(member, m.Accessed, type, inner);
                if (members == null)
                {
                    if (x == m) continue;
                    members = new List<BoundMemberPattern>();
                    for (int j = 0; j < i; j++) members.Add(property.Members[j]);
                }
                members.Add(x);
            }
            return target == property.Target && members == null ? p : new BoundPropertyPattern(target, members != null ? members : property.Members, property.Origin);
        }
        if (p is BoundNotPattern negated)
        {
            var inner = Pattern(negated.Pattern, on, input);
            return inner == negated.Pattern ? p : new BoundNotPattern(inner, negated.Origin);
        }
        if (p is BoundAndPattern both)
        {
            var left = Pattern(both.Left, on, input);
            var narrowed = both.Narrowed != null ? Type(both.Narrowed) : null;
            var right = Pattern(both.Right, both.Narrowed != null ? both.Narrowed : on, narrowed != null ? narrowed : input);
            return left == both.Left && right == both.Right && narrowed == both.Narrowed ? p : new BoundAndPattern(left, right, narrowed, both.Origin);
        }
        if (p is BoundOrPattern either)
        {
            var left = Pattern(either.Left, on, input);
            var right = Pattern(either.Right, on, input);
            return left == either.Left && right == either.Right ? p : new BoundOrPattern(left, right, either.Origin);
        }
        return p;
    }

    // ---- Expressions ----

    private List<BoundExpr> Exprs(List<BoundExpr> list)
    {
        List<BoundExpr>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Expr(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<BoundExpr>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private List<Symbol> Members(List<Symbol> list, TypeSym on, TypeSym closed)
    {
        List<Symbol>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Instance(list[i], on, closed);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<Symbol>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private BoundExpr Expr(BoundExpr e)
    {
        // The nodes a body is mostly made of come first
        if (e is BoundLiteral lit)
        {
            var t = Type(lit.Type);
            return t == lit.Type ? e : lit with { Type = t };
        }
        if (e is BoundLocal read)
        {
            var l = Local(read.Local);
            var t = Type(read.Type);
            return l == read.Local && t == read.Type ? e : new BoundLocal(l, t, read.Origin);
        }
        if (e is BoundThis me)
        {
            var t = Type(me.Type);
            return t == me.Type ? e : new BoundThis(t, me.Origin);
        }
        if (e is BoundField field)
        {
            var recv = Expr(field.Recv);
            var s = Instance(field.Field, field.Recv.Type, recv.Type);
            var t = Type(field.Type);
            return recv == field.Recv && s == field.Field && t == field.Type ? e : new BoundField(recv, s, t, field.Origin);
        }
        if (e is BoundCall call) return Call(call);
        if (e is BoundBinary binary)
        {
            bool concat = binary.Op == BoundBinaryOp.StringConcat;
            var l = concat ? ConcatOperand(binary.L) : Expr(binary.L);
            var r = concat ? ConcatOperand(binary.R) : Expr(binary.R);
            var t = Type(binary.Type);
            // `==` between two values of a type parameter is the identity of the two objects, also when the argument is a record (whose own == compares members)
            if ((binary.Op == BoundBinaryOp.RefEq || binary.Op == BoundBinaryOp.RefNe) && binary.L.Type.Kind == TypeKind.TypeParam && binary.R.Type.Kind == TypeKind.TypeParam)
            {
                bool leftNull = l is BoundLiteral ll && ll.Value.Kind == ConstKind.Null;
                bool rightNull = r is BoundLiteral rl && rl.Value.Kind == ConstKind.Null;
                if (leftNull || rightNull)
                {
                    // A value of a value type compared with null is compared as the `T?` that has it (it is never null)
                    var held = leftNull ? r : l;
                    if (held.Type.IsValueType && held.Type.Kind != TypeKind.Nullable)
                    {
                        var wide = _instances.Interner.NullableOf(held.Type);
                        BoundExpr value = new BoundConversion(BoundConversionKind.ToNullable, held, wide, held.Origin);
                        BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), wide, binary.Origin);
                        return new BoundLifted(binary.Op == BoundBinaryOp.RefEq ? BoundBinaryOp.IntEq : BoundBinaryOp.IntNe, leftNull ? none : value, leftNull ? value : none, t, binary.Origin);
                    }
                }
                else
                {
                    l = AsObject(l);
                    r = AsObject(r);
                }
            }
            return l == binary.L && r == binary.R && t == binary.Type ? e : new BoundBinary(binary.Op, l, r, t, binary.Origin);
        }
        if (e is BoundConversion conv) return Conversion(conv);
        if (e is BoundAssign assign)
        {
            var target = Expr(assign.Target);
            var value = Expr(assign.Value);
            var t = Type(assign.Type);
            return target == assign.Target && value == assign.Value && t == assign.Type ? e : new BoundAssign(target, value, t, assign.Origin);
        }
        if (e is BoundNonNull check)
        {
            var inner = Expr(check.E);
            var t = Type(check.Type);
            // A value of a value type is never null
            if (check.E.Type.Kind == TypeKind.TypeParam && inner.Type.IsValueType && inner.Type.Kind != TypeKind.Nullable) return inner;
            return inner == check.E && t == check.Type ? e : new BoundNonNull(inner, t, check.Origin);
        }
        if (e is BoundProperty property)
        {
            var t = Type(property.Type);
            if (property.Recv == null)
            {
                var shared = Static(property.Property, property.TypeArgs);
                return shared == property.Property && t == property.Type ? e : new BoundProperty(null, shared, null, t, property.Origin);
            }
            var recv = Expr(property.Recv);
            var s = Instance(property.Property, property.Recv.Type, recv.Type);
            // A property of an interface that the argument implements as a field or as a property without accessors is that storage
            if (s != property.Property && property.Recv.Type.Kind == TypeKind.TypeParam && s.Owner != null && !s.Owner.IsInterface && !IlTypes.IsCustomProperty(s)) return new BoundField(recv, s, t, property.Origin);
            return recv == property.Recv && s == property.Property && t == property.Type ? e : new BoundProperty(recv, s, null, t, property.Origin);
        }
        if (e is BoundStaticField stat)
        {
            var s = Static(stat.Field, stat.TypeArgs);
            var t = Type(stat.Type);
            return s == stat.Field && t == stat.Type ? e : new BoundStaticField(s, null, t, stat.Origin);
        }
        if (e is BoundConditional choice)
        {
            var cond = Expr(choice.Cond);
            var a = Expr(choice.WhenTrue);
            var b = Expr(choice.WhenFalse);
            var t = Type(choice.Type);
            return cond == choice.Cond && a == choice.WhenTrue && b == choice.WhenFalse && t == choice.Type ? e : new BoundConditional(cond, a, b, t, choice.Origin);
        }
        if (e is BoundElement element)
        {
            var recv = Expr(element.Recv);
            var index = Expr(element.Index);
            var t = Type(element.Type);
            return recv == element.Recv && index == element.Index && t == element.Type ? e : new BoundElement(recv, index, t, element.Origin);
        }
        if (e is BoundBuiltinMember member)
        {
            var recv = Expr(member.Recv);
            var t = Type(member.Type);
            return recv == member.Recv && t == member.Type ? e : new BoundBuiltinMember(recv, member.Member, t, member.Origin);
        }
        if (e is BoundBuiltinCall builtin)
        {
            var recv = builtin.Recv != null ? Expr(builtin.Recv) : null;
            var args = Exprs(builtin.Args);
            var t = Type(builtin.Type);
            // string.Join of a List or an array of a type parameter: the elements of this instance must be of a type that has a text (the check of the generic body could not tell)
            if ((builtin.Method.Builtin == "String.Join" || builtin.Method.Builtin == "String.JoinAny") && args.Count == 2 && builtin.Args[1].Type.ContainsTypeParam())
            {
                var elem = IlBuiltins.JoinElement(args[1].Type);
                if (elem != null && elem.Kind != TypeKind.TypeParam && IlNames.EnumTypeRef(elem) == null && IlBuiltins.JoinKind(elem) == null)
                    No(Refusal.Syntax("UnsupportedToString(" + elem.FullDisplay() + ")", Reason.Semantic), builtin.Origin);
            }
            return recv == builtin.Recv && args == builtin.Args && t == builtin.Type ? e : new BoundBuiltinCall(recv, builtin.Method, args, builtin.Facade, t, builtin.Origin);
        }
        if (e is BoundUnary unary)
        {
            var inner = Expr(unary.E);
            var t = Type(unary.Type);
            return inner == unary.E && t == unary.Type ? e : new BoundUnary(unary.Op, inner, t, unary.Origin);
        }
        if (e is BoundNew made) return New(made);
        if (e is BoundOutCall outs)
        {
            var inner = Expr(outs.Call);
            var places = Exprs(outs.Outs);
            var t = Type(outs.Type);
            return inner == outs.Call && places == outs.Outs && t == outs.Type ? e : new BoundOutCall(inner, places, t, outs.Origin);
        }
        if (e is BoundDiscard dropped)
        {
            var t = Type(dropped.Type);
            return t == dropped.Type ? e : new BoundDiscard(t, dropped.Origin);
        }
        if (e is BoundRecord record)
        {
            var values = Exprs(record.Values);
            return values == record.Values ? e : record with { Values = values };
        }
        if (e is BoundHostOperator computed)
        {
            var operands = Exprs(computed.Operands);
            return operands == computed.Operands ? e : computed with { Operands = operands };
        }
        if (e is BoundWith copied)
        {
            var src = Expr(copied.Src);
            var members = Members(copied.Members, copied.Type, src.Type);
            var values = Exprs(copied.Values);
            var t = Type(copied.Type);
            return src == copied.Src && members == copied.Members && values == copied.Values && t == copied.Type ? e : new BoundWith(src, members, values, t, copied.Origin);
        }
        if (e is BoundNewCollection collection)
        {
            var t = Type(collection.Type);
            return t == collection.Type ? e : new BoundNewCollection(t, collection.Origin);
        }
        if (e is BoundItems items)
        {
            var list = Exprs(items.Items);
            var t = Type(items.Type);
            return list == items.Items && t == items.Type ? e : new BoundItems(list, t, items.Origin);
        }
        if (e is BoundEntries pairs)
        {
            var list = Exprs(pairs.Pairs);
            var t = Type(pairs.Type);
            return list == pairs.Pairs && t == pairs.Type ? e : new BoundEntries(list, t, pairs.Origin);
        }
        if (e is BoundListCopy copy)
        {
            var source = Expr(copy.Source);
            var t = Type(copy.Type);
            return source == copy.Source && t == copy.Type ? e : new BoundListCopy(source, t, copy.Origin);
        }
        if (e is BoundNewArray array)
        {
            var length = Expr(array.Length);
            var t = Type(array.Type);
            return length == array.Length && t == array.Type ? e : new BoundNewArray(length, t, array.Origin);
        }
        if (e is BoundLifted lifted)
        {
            var l = Expr(lifted.L);
            var r = Expr(lifted.R);
            var t = Type(lifted.Type);
            return l == lifted.L && r == lifted.R && t == lifted.Type ? e : new BoundLifted(lifted.Op, l, r, t, lifted.Origin);
        }
        if (e is BoundLiftedUnary lone)
        {
            var inner = Expr(lone.E);
            var t = Type(lone.Type);
            return inner == lone.E && t == lone.Type ? e : new BoundLiftedUnary(lone.Op, inner, t, lone.Origin);
        }
        if (e is BoundFormat format)
        {
            var inner = Expr(format.E);
            return inner == format.E ? e : format with { E = inner };
        }
        if (e is BoundPad pad)
        {
            var inner = Expr(pad.E);
            return inner == pad.E ? e : pad with { E = inner };
        }
        if (e is BoundCompoundAssign compound)
        {
            var target = Expr(compound.Target);
            var value = compound.Op == BoundBinaryOp.StringConcat ? ConcatOperand(compound.Value) : Expr(compound.Value);
            var t = Type(compound.Type);
            var op = compound.Operator != null ? Static(compound.Operator, IlTypes.UnwrapNullable(compound.Target.Type).Args) : null;
            return target == compound.Target && value == compound.Value && t == compound.Type && op == compound.Operator ? e : new BoundCompoundAssign(compound.Op, target, value, op, compound.ValueIsOld, t, compound.Origin);
        }
        if (e is BoundTypeTest test)
        {
            var inner = Expr(test.E);
            var target = Type(test.Target);
            return inner == test.E && target == test.Target ? e : new BoundTypeTest(inner, target, test.Type, test.Origin);
        }
        if (e is BoundLambda function)
        {
            List<LocalSym>? parameters = null;
            for (int i = 0; i < function.Params.Count; i++)
            {
                var x = Local(function.Params[i]);
                if (parameters == null)
                {
                    if (x == function.Params[i]) continue;
                    parameters = new List<LocalSym>();
                    for (int j = 0; j < i; j++) parameters.Add(function.Params[j]);
                }
                parameters.Add(x);
            }
            var body = Block(function.Body);
            var t = Type(function.Type);
            return parameters == null && body == function.Body && t == function.Type ? e : new BoundLambda(parameters != null ? parameters : function.Params, body, t, function.Origin);
        }
        if (e is BoundMethodGroup group)
        {
            var m = Closed(Static(group.Method, group.OwnerArgs), group.TypeArgs);
            var t = Type(group.Type);
            return m == group.Method && t == group.Type ? e : new BoundMethodGroup(m, null, null, t, group.Origin);
        }
        if (e is BoundTuple tuple)
        {
            var list = Exprs(tuple.Items);
            var t = Type(tuple.Type);
            // A tuple is a value of the closed ValueTuple struct, made by its constructor
            if (t.Kind == TypeKind.Struct && t.Decl != null && t.Decl.Ctors.Count > 0) return new BoundNew(t.Decl.Ctors[0], list, t, tuple.Origin);
            return list == tuple.Items && t == tuple.Type ? e : new BoundTuple(list, t, tuple.Origin);
        }
        if (e is BoundDefault zero)
        {
            var t = Type(zero.Type);
            if (t == zero.Type) return e;
            var value = BoundTypes.DefaultFor(t, zero.Origin);
            if (value != null) return value;
            No(Refusal.Syntax("default of " + t.Name, Reason.Semantic), zero.Origin);
            return e;
        }
        if (e is BoundCopy own)
        {
            var inner = Expr(own.E);
            var t = Type(own.Type);
            return inner == own.E && t == own.Type ? e : new BoundCopy(inner, t, own.Origin);
        }
        if (e is BoundInvoke invoke)
        {
            var callee = Expr(invoke.Callee);
            var args = Exprs(invoke.Args);
            var t = Type(invoke.Type);
            return callee == invoke.Callee && args == invoke.Args && t == invoke.Type ? e : new BoundInvoke(callee, args, t, invoke.Origin);
        }
        if (e is BoundSequence seq)
        {
            var before = Stats(seq.Before);
            var value = Expr(seq.Value);
            var t = Type(seq.Type);
            return before == seq.Before && value == seq.Value && t == seq.Type ? e : new BoundSequence(before, value, t, seq.Origin);
        }
        if (e is BoundIs matched)
        {
            var input = Expr(matched.Input);
            var pattern = Pattern(matched.Pattern, matched.Input.Type, input.Type);
            var local = matched.Local != null ? Local(matched.Local) : null;
            Variable(pattern, local, matched.Input.Type, input.Type);
            return input == matched.Input && pattern == matched.Pattern && local == matched.Local ? e : new BoundIs(input, pattern, local, matched.Type, matched.Origin);
        }
        if (e is BoundSwitchValue sx)
        {
            var input = Expr(sx.Input);
            List<BoundSwitchArm>? arms = null;
            for (int i = 0; i < sx.Arms.Count; i++)
            {
                var arm = sx.Arms[i];
                var c = Case(arm.Case, sx.Input.Type, input.Type);
                var value = Expr(arm.Value);
                var x = c == arm.Case && value == arm.Value ? arm : new BoundSwitchArm(c, value);
                if (arms == null)
                {
                    if (x == arm) continue;
                    arms = new List<BoundSwitchArm>();
                    for (int j = 0; j < i; j++) arms.Add(sx.Arms[j]);
                }
                arms.Add(x);
            }
            var t = Type(sx.Type);
            return input == sx.Input && arms == null && t == sx.Type ? e : new BoundSwitchValue(input, arms != null ? arms : sx.Arms, t, sx.Origin);
        }
        return e;
    }

    // A generic method closed with its type arguments (the method itself when it is not generic)
    private Symbol Closed(Symbol method, List<TypeSym>? typeArgs)
    {
        if (typeArgs == null || method.TypeParams == null) return method;
        var closed = _instances.Method(method, Types(typeArgs));
        return closed != null ? closed : method;
    }

    private BoundExpr Call(BoundCall call)
    {
        var recv = call.Recv != null ? Expr(call.Recv) : null;
        var args = Exprs(call.Args);
        var t = Type(call.Type);
        var m = recv != null ? Instance(call.Method, call.Recv!.Type, recv.Type) : Static(call.Method, call.OwnerArgs);
        m = Closed(m, call.TypeArgs);
        if (recv == call.Recv && args == call.Args && t == call.Type && m == call.Method) return call;
        return new BoundCall(recv, m, args, null, null, t, call.Origin);
    }

    private BoundExpr New(BoundNew made)
    {
        var args = Exprs(made.Args);
        var t = Type(made.Type);
        if (made.Type.Kind == TypeKind.TypeParam)
        {
            // `new T()`: the default value of a struct, or a new object by the constructor with no parameter
            if (t.IsValueType)
            {
                var value = BoundTypes.DefaultFor(t, made.Origin);
                if (value != null) return value;
            }
            else if (t.Kind == TypeKind.Class && t.Decl != null)
            {
                Symbol? ctor = null;
                foreach (var c in t.Decl.Ctors)
                {
                    if (c.ParamCount == 0 && !c.IsPositional) ctor = c;
                }
                return new BoundNew(ctor, args, t, made.Origin);
            }
            No(Refusal.Syntax("new of " + t.Name, Reason.Semantic), made.Origin);
            return made;
        }
        var ctorOf = made.Ctor;
        if (ctorOf != null && t.Decl != null && t.Decl.Open != null && t.Decl.Open == ctorOf.Owner) ctorOf = t.Decl.Ctors[ctorOf.Slot];
        return args == made.Args && t == made.Type && ctorOf == made.Ctor ? made : new BoundNew(ctorOf, args, t, made.Origin);
    }

    // A value of a reference type as an object
    private static BoundExpr AsObject(BoundExpr value)
    {
        if (value.Type.Kind == TypeKind.Object) return value;
        return new BoundConversion(BoundConversionKind.Cast, value, TypeSym.ObjectType, value.Origin);
    }

    // An operand of a concatenation. The text of a value of a type parameter whose argument is string is the string itself there (a null one is the empty text);
    // anywhere else it is a text that is never null (Conversion)
    private BoundExpr ConcatOperand(BoundExpr operand)
    {
        if (_substitutes && operand is BoundConversion conv && conv.Kind == BoundConversionKind.HeldToText && conv.E.Type.Kind == TypeKind.TypeParam)
        {
            var value = Expr(conv.E);
            if (value.Type.Kind == TypeKind.String) return value;
            return Text(conv, value);
        }
        return Expr(operand);
    }

    // A conversion from or to a type parameter is the conversion between the closed types; any other conversion is the same one
    private BoundExpr Conversion(BoundConversion conv)
    {
        // `x.ToString()` on a value of a type parameter (the builder marks the value as not null): the ToString() of the argument
        if (_substitutes && conv.Kind == BoundConversionKind.HeldToText && conv.E is BoundNonNull marked && marked.E.Type.Kind == TypeKind.TypeParam)
        {
            var value = Expr(marked.E);
            var vt = value.Type;
            if (vt.Kind == TypeKind.TypeParam) return conv;
            var declared = Conversions.ToStringOf(vt);
            BoundExpr checkedValue = vt.IsValueType ? value : new BoundNonNull(value, vt, marked.Origin);
            if (declared != null) return new BoundCall(checkedValue, declared, new List<BoundExpr>(), null, null, TypeSym.StringType, conv.Origin);
            if (vt.Kind == TypeKind.String) return checkedValue;
            if (vt.WithoutAnnotation().Kind == TypeKind.Object) return new BoundConversion(BoundConversionKind.HeldToText, checkedValue, TypeSym.StringType, conv.Origin);
            var text = Conversions.TextFor(_instances.Interner, value, conv.Origin, this);
            if (text != null) return text;
            No(Refusal.Syntax("ToString() of " + vt.Name, Reason.Semantic), conv.Origin);
            return conv;
        }
        var inner = Expr(conv.E);
        var t = Type(conv.Type);
        if (!_substitutes || !conv.E.Type.ContainsTypeParam() && !conv.Type.ContainsTypeParam()) return inner == conv.E && t == conv.Type ? conv : new BoundConversion(conv.Kind, inner, t, conv.Origin);
        // null as a value of the type of a cast
        if (inner is BoundLiteral none && none.Value.Kind == ConstKind.Null) return new BoundConversion(conv.Kind, inner, t, conv.Origin);
        if (conv.Kind == BoundConversionKind.HeldToText || conv.Kind == BoundConversionKind.EnumToText)
        {
            // The text of a string is the string, and of a null one the empty text
            if (inner.Type.Kind == TypeKind.String) return new BoundBinary(BoundBinaryOp.StringConcat, new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, conv.Origin), inner, TypeSym.StringType, conv.Origin);
            return Text(conv, inner);
        }
        BoundExpr? closed = null;
        switch (conv.Kind)
        {
            case BoundConversionKind.Reference:
            case BoundConversionKind.Box:
                closed = Conversions.WidenedFor(inner, t, conv.Origin);
                break;
            case BoundConversionKind.Cast:
            case BoundConversionKind.Unbox:
                closed = Conversions.CastFor(inner, t, t, conv.Origin);
                break;
            default:
                closed = new BoundConversion(conv.Kind, inner, t, conv.Origin);
                break;
        }
        if (closed != null) return closed;
        // Runtime: no output boxes a struct
        No(Refusal.Syntax("conversion from " + inner.Type.Name + " to " + t.Name, Reason.Runtime), conv.Origin);
        return conv;
    }

    private BoundExpr Text(BoundConversion conv, BoundExpr value)
    {
        var text = Conversions.TextFor(_instances.Interner, value, conv.Origin, this);
        if (text != null) return text;
        No(Refusal.Syntax("text of " + value.Type.Name, Reason.Semantic), conv.Origin);
        return conv;
    }

    /// <summary>この body の新しい temporary に value を置く。宣言は acc に足す。名前は、builder が open な body に作った temporary (`__tcs_bN`) の続き。</summary>
    public BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = new LocalSym("__tcs_b" + _temps, value.Type);
        _temps++;
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Origin));
        return new BoundLocal(local, value.Type, value.Origin);
    }
}
