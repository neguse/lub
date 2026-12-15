using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// One item of an object or collection initializer, bound. `M = v`: Member and Value. `M = { ... }`: Member and Nested (Collection: the items are added to the List M has).
// `[k] = v` and `{ k, v }`: Pair, with Key and Value. An element `x` or `{ x }`: Value. An item with an error has none of these (Value is not bound)
public sealed class InitItem
{
    // A MemberInitSyntax or an IndexInitSyntax of an object initializer, or an element of a collection initializer
    public Syntax Syntax;
    public Symbol? Member;
    public TypeSym? Type;
    public Operand Key;
    public Operand Value;
    // The syntax of the key and of the value (of a `{ x }` element: x)
    public ExprSyntax? KeySyntax;
    public ExprSyntax? ValueSyntax;
    public List<InitItem>? Nested;
    public bool Collection;
    public bool Pair;

    public InitItem(Syntax syntax)
    {
        Syntax = syntax;
    }
}

// Creation: `new T(args)`, the initializers that follow it, arrays, and the creation forms that are another node (`new T?(v)`, a delegate creation, `new int()`).
// An object with an initializer is the object held once in a hole, then each member of the hole set in order (a BoundObjectInit).
public sealed class NewBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly TypeNames _names;

    public NewBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    private Operand No(string what, TypeSym type, int origin)
    {
        _b.Refuse(what, type);
        return new Operand(new BoundBad(type, origin), type, null);
    }

    // What `new T(...)` creates, as the binder decided it
    private const int KindNone = 0;
    private const int KindClass = 1;
    private const int KindList = 2;
    private const int KindListCopy = 3;
    private const int KindDict = 4;
    private const int KindHashSet = 5;
    private const int KindQueue = 6;
    private const int KindUtf8Bytes = 7;
    private const int KindStruct = 8;
    private const int KindRandom = 9;
    private const int KindTypeParam = 10;

    public Operand New(NewSyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        // Anonymous type creation expressions (outside the subset; already reported by syntax)
        if (e.Anonymous) return Done(e, _b.Bad(TypeSym.ErrorType, origin), null);
        TypeSym t;
        if (e.Type != null)
        {
            t = _names.ResolveType(e.Type, _b.Scope!);
            if (t.Kind == TypeKind.Nullable) return Done(e, NewNullable(e, t, origin), null);
            // A written T? that did not resolve to Nullable<T> is a nullable reference type (or a type parameter not known to be a struct)
            if (e.Type is NullableTypeSyntax && !t.IsError) Error("CS8628", "Cannot use a nullable reference type in object creation.", e);
        }
        // A target-typed new() whose target is T? creates a T
        else if (expected != null) t = expected.Kind == TypeKind.Nullable ? expected.Elem : expected;
        else
        {
            Error("CS8754", "There is no target type for 'new()'", e);
            t = TypeSym.ErrorType;
        }
        int n = CallBinder.ArgCount(e.Args);
        int kind = KindNone;
        Symbol? ctor = null;
        ArgList? args = null;
        // The argument of `new List<T>(source)`, `new Utf8Bytes(s)` and `new Random(seed)`
        Operand single = new Operand();
        switch (t.Kind)
        {
            case TypeKind.Class:
            case TypeKind.Struct:
                {
                    var decl = t.Decl!;
                    if (decl.IsStatic) Error("CS0712", "Cannot create an instance of the static class '" + decl.Name + "'", e);
                    if (decl.IsInterface || (decl.Modifiers & Mods.Abstract) != 0) Error("CS0144", "Cannot create an instance of the abstract type or interface '" + decl.Name + "'", e);
                    kind = t.Kind == TypeKind.Struct ? KindStruct : KindClass;
                    if (decl.Ctors.Count == 0)
                    {
                        if (n > 0) Error("CS1729", "'" + decl.Name + "' does not contain a constructor that takes " + n + " arguments", e);
                        _b.Calls.PreBind(new ArgList(e, null));
                    }
                    else
                    {
                        if (n == 0 && t.Kind == TypeKind.Struct)
                        {
                            // A struct with no arguments is the default value (or the parameterless constructor if there is one)
                            foreach (var c in decl.Ctors)
                            {
                                if (c.ParamCount == 0) ctor = c;
                            }
                        }
                        else
                        {
                            args = new ArgList(e, null);
                            ctor = _b.Calls.Resolve(decl.Ctors, args, t, e, null);
                            if (args.Temps != null) _b.OrderTemps(args.Temps);
                        }
                    }
                    break;
                }
            case TypeKind.List:
                if (n == 0) kind = KindList;
                else if (n == 1)
                {
                    single = _b.Exprs.Argument(e.Args![0].Value, null);
                    var st = single.Type;
                    if (st.Kind == TypeKind.Int)
                    {
                        _c.Refuse(Refusal.Api("System.Collections.Generic.List<T>", Reason.Runtime), _b.File!, e);
                    }
                    else if (st.Kind == TypeKind.List || st.Kind == TypeKind.Array || st.Kind == TypeKind.KeyCollection || st.Kind == TypeKind.ValueCollection)
                    {
                        var se = st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Kind == TypeKind.ValueCollection ? st.Arg(1) : st.Elem;
                        if (se.Canon != t.Elem.Canon) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "' to 'List<" + t.Elem.Display() + ">'", e);
                        kind = KindListCopy;
                    }
                    else if (!st.IsError) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "'", e);
                }
                else Error("CS1729", "'List<T>' does not contain a constructor that takes " + n + " arguments", e);
                break;
            case TypeKind.Dict:
                kind = KindDict;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.Dictionary<TKey, TValue>", Reason.Runtime), _b.File!, e);
                break;
            case TypeKind.HashSet:
                kind = KindHashSet;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.HashSet<T>", Reason.Runtime), _b.File!, e);
                break;
            case TypeKind.Queue:
                kind = KindQueue;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.Queue<T>", Reason.Runtime), _b.File!, e);
                break;
            case TypeKind.Utf8Bytes:
                kind = KindUtf8Bytes;
                if (n > 1) Error("CS1729", "'Utf8Bytes' does not contain a constructor that takes " + n + " arguments", e);
                else if (n == 1) single = _b.Exprs.Argument(e.Args![0].Value, TypeSym.StringType);
                break;
            case TypeKind.Random:
                kind = KindRandom;
                if (n > 1) Error("CS1729", "'Random' does not contain a constructor that takes " + n + " arguments", e);
                else if (n == 1) single = _b.Exprs.Argument(e.Args![0].Value, TypeSym.IntType);
                break;
            case TypeKind.Error:
                _b.Calls.PreBind(new ArgList(e, null));
                break;
            case TypeKind.Delegate:
                // Delegate creation expressions (`new Action<int>(M)`, `new D(lambda)`, `new D(d)`) are the same as converting the argument to the delegate
                if (n == 1 && e.Init == null)
                {
                    var function = _b.Exprs.Argument(e.Args![0].Value, t);
                    var same = new Operand(function.E, t, function.Const);
                    if (_b.Refusable) _b.RefuseDouble(e, t, null, null);
                    return same;
                }
                _b.Calls.PreBind(new ArgList(e, null));
                Error("CS1729", "'" + t.Display() + "' does not contain a constructor that takes " + n + " arguments", e);
                break;
            case TypeKind.TypeParam:
                // new T() (where T : new())
                kind = KindTypeParam;
                if (n != 0) Error("CS0417", "'" + t.Name + "': cannot provide arguments when creating an instance of a variable type", e);
                break;
            default:
                {
                    // new T() for numeric, bool, char, and enum types is the default value (same as default(T))
                    var zero = n == 0 && e.Init == null && !t.IsNullable ? Constants.DefaultConst(t) : null;
                    if (zero != null)
                    {
                        if (_b.Refusable) _b.RefuseDouble(e, t, null, null);
                        var value = DefaultFor(t, origin);
                        if (value == null) return No("default of " + t.Name, t, origin);
                        return new Operand(value, t, zero);
                    }
                    // object and string constructors (`new object()`, `new string(chars)`) exist in .NET but are outside the subset
                    if (t.Kind == TypeKind.Object || t.Kind == TypeKind.String)
                    {
                        _b.Calls.PreBind(new ArgList(e, null));
                        _c.Refuse(Refusal.Api(t.Display(), Reason.Runtime), _b.File!, e);
                        break;
                    }
                    Error("CS0143", "The type '" + t.Display() + "' has no constructors defined", e);
                    break;
                }
        }
        if (ctor != null) _b.UseOfHost(e, ctor, null, 0);
        var init = e.Init;
        // `new List<T> { a, b }` and `new HashSet<T> { a, b }`: a collection of these elements. `new Dictionary<K, V> { { k, v }, [k] = v }`: one of these pairs
        if (init != null && (kind == KindList || kind == KindHashSet || kind == KindDict))
        {
            var items = Initializer(init, t);
            return Done(e, CollectionWith(e, t, kind, items, origin), args);
        }
        // A new value of a type of the host: its members by name (the host makes the value; a constructor with arguments is not called)
        if (t.Decl != null && t.Decl.IsRef && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct))
        {
            var items = init != null ? Initializer(init, t) : null;
            return Done(e, HostValue(e, t, items, origin), args);
        }
        // `new T(args) { M = v }`: the object, then each member set in order
        if (init != null && (kind != KindClass && kind != KindStruct || !IsObject(t) && !IsStruct(t)))
        {
            var items = Initializer(init, t);
            return Done(e, No("initializer of " + t.Name, t, origin), args);
        }
        var made = Creation(e, t, kind, ctor, args, single, origin);
        if (init == null) return Done(e, made, args);
        var source = _b.Val(made, e);
        var hole = _b.TempLocal(source.Type);
        var held = _b.Lvalues.Local(hole, source.Type, source.Pos);
        var members = Initializer(init, t);
        var inits = new List<BoundStat>();
        Members(held, members, inits);
        return Done(e, new Operand(new BoundObjectInit(source, hole, inits, t, origin), t, null), args);
    }

    // What the subset leaves out of a creation is looked for once it is bound
    private Operand Done(NewSyntax e, Operand made, ArgList? args)
    {
        if (_b.Refusable) _b.RefuseDouble(e, made.Type, null, args != null ? args.TypeArgs : null);
        return made;
    }

    // The creation itself, without an initializer
    private Operand Creation(NewSyntax creation, TypeSym t, int kind, Symbol? ctor, ArgList? args, Operand single, int origin)
    {
        int count = CallBinder.ArgCount(creation.Args);
        // `new List<T>(source)`: a List of the elements of a List or an array of T, or of the keys or the values of a Dictionary
        if (kind == KindListCopy)
        {
            if (count != 1 || t.Kind != TypeKind.List || !IsCollection(t)) return No("new of " + t.Name, t, origin);
            var a = creation.Args![0];
            if (a.Mods != 0) return No("new of " + t.Name, t, origin);
            var st = single.Type;
            if (TypeFacts.IsDictCollection(st))
            {
                if ((st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Arg(1)).Canon != t.Elem.Canon) return No("new of " + t.Name + " from " + st.Name, t, origin);
            }
            else if (st.Kind != TypeKind.List && st.Kind != TypeKind.Array || !IsCollection(st) || st.Elem.Canon != t.Elem.Canon) return No("new of " + t.Name + " from " + st.Name, t, origin);
            var source = _b.Val(single, a.Value);
            if (source.Type.Canon != st.Canon) return No("new of " + t.Name + " from " + source.Type.Name, t, origin);
            return new Operand(new BoundListCopy(source, t, origin), t, null);
        }
        if (kind == KindList || kind == KindDict || kind == KindHashSet || kind == KindQueue)
        {
            if (count != 0 || !IsCollection(t) || t.Kind == TypeKind.Array) return No("new of " + t.Name, t, origin);
            return new Operand(new BoundNewCollection(t, origin), t, null);
        }
        // A new Utf8Bytes of the bytes of a string, and a new Random of the runtime, with no argument or with a seed
        if (kind == KindUtf8Bytes || kind == KindRandom)
        {
            if ((kind == KindUtf8Bytes ? !TypeFacts.IsUtf8Bytes(t) : t.Kind != TypeKind.Random) || count > 1) return No("new of " + t.Name, t, origin);
            var given = new List<BoundExpr>();
            if (count == 1)
            {
                var a = creation.Args![0];
                if (a.Mods != 0) return No("new of " + t.Name, t, origin);
                var value = _b.Val(single, a.Value);
                if (value.Type.Kind != (kind == KindUtf8Bytes ? TypeKind.String : TypeKind.Int)) return No("new of " + t.Name + " from " + value.Type.Name, t, origin);
                given.Add(value);
            }
            return new Operand(new BoundNew(null, given, t, origin), t, null);
        }
        // `new T()` of a type parameter that has a constructor with no parameters
        if (kind == KindTypeParam)
        {
            if (t.Kind != TypeKind.TypeParam || count != 0) return No("new of " + t.Name, t, origin);
            return new Operand(new BoundNew(null, new List<BoundExpr>(), t, origin), t, null);
        }
        // `new S()` of a struct is its default value: no constructor runs. `new S(args)` runs the constructor on a new value
        if (kind == KindStruct && IsStruct(t) && t.Kind == TypeKind.Struct)
        {
            if (count == 0)
            {
                if (ctor != null && ctor.Params != null && ctor.Params.Count > 0) return No("new of " + t.Name + " with omitted arguments", t, origin);
                return new Operand(new BoundDefault(t, origin), t, null);
            }
            if (ctor == null || args == null || ctor.Builtin != "" || ctor.Owner != t.Decl) return No("constructor", t, origin);
            var given = _b.Calls.Arguments(args, ctor, ctor.Params, t.Args, null, 0, null, origin);
            if (given == null) return new Operand(new BoundBad(t, origin), t, null);
            return new Operand(new BoundNew(ctor, given, t, origin), t, null);
        }
        if (kind != KindClass || t.Kind != TypeKind.Class || !IsObject(t)) return No("new of " + t.Name, t, origin);
        if (ctor == null)
        {
            if (count != 0) return No("call arguments", t, origin);
            return new Operand(new BoundNew(null, new List<BoundExpr>(), t, origin), t, null);
        }
        if (ctor.Kind != SymKind.Ctor || args == null || ctor.Builtin != "" || ctor.Owner != t.Decl) return No("constructor", t, origin);
        var list = _b.Calls.Arguments(args, ctor, ctor.Params, t.Args, null, 0, null, origin);
        if (list == null) return new Operand(new BoundBad(t, origin), t, null);
        return new Operand(new BoundNew(ctor, list, t, origin), t, null);
    }

    // new T?() is the T? without a value, and new T?(v) holds v. Nullable<T> has one constructor, which takes a T by value, and no members to initialize
    private Operand NewNullable(NewSyntax e, TypeSym t, int origin)
    {
        int n = CallBinder.ArgCount(e.Args);
        Operand held = new Operand();
        if (n > 1)
        {
            _b.Calls.PreBind(new ArgList(e, null));
            Error("CS1729", "'" + t.Display() + "' does not contain a constructor that takes " + n + " arguments", e);
        }
        else if (n == 1)
        {
            var arg = e.Args![0];
            // An argument without ref, out and in is an expression
            if (arg.Mods == 0 && arg.Value is ExprSyntax written)
            {
                held = _b.Exprs.Bind(written, t.Elem);
                var from = held.Type;
                if (!from.IsError && _b.Conv.ImplicitKind(held.Const, from, t.Elem) < 0) Error("CS1503", "Argument 1: cannot convert from '" + from.Display() + "' to '" + t.Elem.Display() + "'", written);
                else held = _b.Conv.Coerce(held, t.Elem, written);
            }
            else
            {
                _b.Calls.PreBind(new ArgList(e, null));
                Error("CS1615", "Argument 1 may not be passed with the '" + ((arg.Mods & Mods.Ref) != 0 ? "ref" : (arg.Mods & Mods.Out) != 0 ? "out" : "in") + "' keyword", arg);
            }
        }
        List<InitItem>? items = null;
        if (e.Init != null) items = Initializer(e.Init, t);
        if (!IsNullable(t) || items != null && items.Count > 0 || n > 1) return No("new of " + t.Name, t, origin);
        if (n == 0) return new Operand(new BoundConversion(BoundConversionKind.Cast, new BoundConst(new ConstValue(ConstKind.Null), t, origin), t, origin), t, null);
        var a = e.Args![0];
        if (a.Mods != 0 || !held.IsBound) return No("new of " + t.Name, t, origin);
        var value = _b.Val(held, a.Value);
        if (value.Type.Canon != t.Elem.Canon) return No("new of " + t.Name + " from " + value.Type.Name, t, origin);
        return new Operand(new BoundConversion(BoundConversionKind.ToNullable, value, t, origin), t, null);
    }

    // ---- Initializers ----

    /// <summary>`{ ... }` の initializer init (ObjectInitSyntax か CollectionInitSyntax) を、型 t の object か collection のものとして bind する。</summary>
    public List<InitItem> Initializer(ExprSyntax init, TypeSym t)
    {
        if (init is ObjectInitSyntax members) return ObjectItems(members, t);
        if (init is CollectionInitSyntax elements) return CollectionItems(elements, t);
        return new List<InitItem>();
    }

    // Whether an initializer `{ ... }` has an item
    public static bool HasItems(ExprSyntax init)
    {
        if (init is ObjectInitSyntax members) return members.Members != null;
        if (init is CollectionInitSyntax elements) return elements.Elems != null;
        return false;
    }

    private static int Count(ArrayInitSyntax init) => init.Elems != null ? init.Elems.Count : 0;

    // Whether the arguments `{ ... }` of one Add have an expression the parser kept nothing of, as the missing one of `{ k, v, }`: they have no count to check (CallBinder.HasErrorArg)
    private static bool HasErrorArg(ArrayInitSyntax init)
    {
        if (init.Elems == null) return false;
        foreach (var e in init.Elems)
        {
            if (e is UnsupportedSyntax) return true;
        }
        return false;
    }

    // `{ M = v, [k] = v }`
    private List<InitItem> ObjectItems(ObjectInitSyntax init, TypeSym t)
    {
        var items = new List<InitItem>();
        if (init.Members == null) return items;
        // Each member is set at most once in one initializer (CS1912)
        var initialized = new List<Symbol>();
        foreach (var item in init.Members)
        {
            var bound = new InitItem(item);
            items.Add(bound);
            if (item is MemberInitSyntax set)
            {
                Symbol? member = null;
                if (t.Decl != null)
                {
                    var list = t.Decl.Lookup(set.Name);
                    if (list != null) member = list[0];
                }
                if (member == null || member.Kind != SymKind.Field && member.Kind != SymKind.Property)
                {
                    // A member that a refused base of the type has: the initializer has no node, and is not reported (the base was)
                    if (member == null && TypeFacts.HasRefusedBase(t)) _b.Fail("member " + set.Name + " of " + t.Name);
                    else if (!t.IsError) Error("CS0117", "'" + t.Display() + "' does not contain a definition for '" + set.Name + "'", set);
                    _b.Exprs.Synthesize(set.Value);
                    continue;
                }
                if (member.IsStatic) Error("CS1914", "Static field or property '" + member.Name + "' cannot be assigned in an object initializer", set);
                if (initialized.Contains(member)) Error("CS1912", "Duplicate initialization of member '" + member.Name + "'", set);
                else initialized.Add(member);
                bool nestedInit = set.Value is ObjectInitSyntax || set.Value is CollectionInitSyntax;
                if (member.Kind == SymKind.Property && !member.HasSetter && !member.IsInit && !nestedInit) Error("CS0200", "Property or indexer '" + member.Name + "' cannot be assigned to -- it is read only", set);
                bound.Member = member;
                var mt = member.Type.Subst(t.Args, null);
                bound.Type = mt;
                if (_b.Refusable) _b.RefuseDouble(set, mt, null, null);
                if (nestedInit)
                {
                    // Nested initializer: initializes the existing member's object / collection
                    bound.Collection = set.Value is CollectionInitSyntax;
                    bound.Nested = Initializer(set.Value, mt);
                }
                else
                {
                    bound.Value = _b.Exprs.Check(set.Value, mt);
                    bound.ValueSyntax = set.Value;
                }
            }
            else if (item is IndexInitSyntax index)
            {
                // [k] = v
                if (t.Kind != TypeKind.Dict)
                {
                    _c.Refuse(Refusal.Syntax("index initializer", Reason.Semantic), _b.File!, index);
                    continue;
                }
                bound.Pair = true;
                bound.Key = _b.Exprs.Check(index.Key, t.Arg(0));
                bound.KeySyntax = index.Key;
                bound.Value = _b.Exprs.Check(index.Value, t.Arg(1));
                bound.ValueSyntax = index.Value;
            }
        }
        return items;
    }

    // `{ a, b }` and `{ { k, v } }`
    private List<InitItem> CollectionItems(CollectionInitSyntax init, TypeSym t)
    {
        var items = new List<InitItem>();
        if (init.Elems == null) return items;
        for (int i = 0; i < init.Elems.Count; i++)
        {
            var item = init.Elems[i];
            var bound = new InitItem(item);
            items.Add(bound);
            if (t.Kind == TypeKind.List || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue)
            {
                if (item is ArrayInitSyntax arguments)
                {
                    // { x } holds the arguments of one Add call, and Add of these collections takes one argument: the element is x itself
                    if (Count(arguments) == 0)
                    {
                        Error("CS1920", "Element initializer cannot be empty", arguments);
                        continue;
                    }
                    if (Count(arguments) != 1)
                    {
                        foreach (var arg in arguments.Elems!) _b.Exprs.Synthesize(arg);
                        if (!HasErrorArg(arguments)) Error("CS1501", "No overload for method 'Add' takes " + Count(arguments) + " arguments", arguments);
                        continue;
                    }
                    item = arguments.Elems![0];
                }
                bound.Value = _b.Exprs.Check(item, t.Elem);
                bound.ValueSyntax = item;
                if (t.Kind == TypeKind.Queue) _c.Refuse(Refusal.Syntax("Queue initializer", Reason.Semantic), _b.File!, item);
            }
            else if (t.Kind == TypeKind.Dict)
            {
                if (item is ArrayInitSyntax pair && Count(pair) == 2)
                {
                    var key = pair.Elems![0];
                    var value = pair.Elems[1];
                    bound.Pair = true;
                    bound.Key = _b.Exprs.Check(key, t.Arg(0));
                    bound.KeySyntax = key;
                    bound.Value = _b.Exprs.Check(value, t.Arg(1));
                    bound.ValueSyntax = value;
                }
                else if (!(item is ArrayInitSyntax broken && HasErrorArg(broken))) Error("CS7036", "Dictionary initializer element must be { key, value }", item);
            }
            else if (!t.IsError)
            {
                Error("CS1922", "Cannot initialize type '" + t.Display() + "' with a collection initializer", init);
                break;
            }
        }
        return items;
    }

    // A new List or HashSet that has the elements written, or a new Dictionary that has the pairs written
    private Operand CollectionWith(NewSyntax creation, TypeSym t, int kind, List<InitItem> items, int origin)
    {
        var init = creation.Init!;
        int count = CallBinder.ArgCount(creation.Args);
        bool empty = !HasItems(init);
        if (count != 0 || !IsCollection(t)) return No("initializer of " + t.Name, t, origin);
        if (kind == KindDict)
        {
            if (t.Kind != TypeKind.Dict) return No("initializer of " + t.Name, t, origin);
            var pairs = new List<BoundExpr>();
            foreach (var e in items)
            {
                if (!e.Pair || !e.Key.IsBound || !e.Value.IsBound) return No("initializer of " + t.Name, t, origin);
                var key = _b.Val(e.Key, e.KeySyntax!);
                var value = _b.Val(e.Value, e.ValueSyntax!);
                if (key.Type.Canon != t.Arg(0).Canon || value.Type.Canon != t.Arg(1).Canon) return No("pair of " + key.Type.Name + " and " + value.Type.Name + " for " + t.Name, t, origin);
                pairs.Add(key);
                pairs.Add(value);
            }
            return new Operand(new BoundEntries(pairs, t, origin), t, null);
        }
        if (!(init is CollectionInitSyntax) && !empty) return No("initializer of " + t.Name, t, origin);
        if (kind == KindList ? t.Kind != TypeKind.List : t.Kind != TypeKind.HashSet) return No("initializer of " + t.Name, t, origin);
        if (empty) return new Operand(new BoundNewCollection(t, origin), t, null);
        var elements = Elements(items, t, origin);
        if (elements == null) return new Operand(new BoundBad(t, origin), t, null);
        return new Operand(new BoundItems(elements, t, origin), t, null);
    }

    // The elements written for a new List or HashSet, each of the type of an element
    private List<BoundExpr>? Elements(List<InitItem> items, TypeSym type, int origin)
    {
        var elements = new List<BoundExpr>();
        foreach (var item in items)
        {
            if (item.Pair || !item.Value.IsBound)
            {
                _b.Refuse("expression " + ExprBinder.FormName(item.Syntax), item.Syntax);
                return null;
            }
            var value = _b.Val(item.Value, item.ValueSyntax!);
            if (value.Type.Canon != type.Elem.Canon)
            {
                _b.Refuse("element of " + value.Type.Name + " for " + type.Name);
                return null;
            }
            elements.Add(value);
        }
        return elements;
    }

    // A new value of a type of the host, with each member written set to its value
    private Operand HostValue(NewSyntax creation, TypeSym t, List<InitItem>? items, int origin)
    {
        int count = CallBinder.ArgCount(creation.Args);
        if (count > 0 || !IsPlain(t)) return No("new of a host type with arguments", t, origin);
        var members = new List<Symbol>();
        var values = new List<BoundExpr>();
        if (items != null)
        {
            foreach (var e in items)
            {
                if (!(e.Syntax is MemberInitSyntax) || e.Member == null || e.Nested != null || !e.Value.IsBound) return No("initializer of " + t.Name, t, origin);
                values.Add(_b.Calls.Given(e.Value, e.ValueSyntax!, e.Member.Type));
                members.Add(e.Member);
            }
        }
        return new Operand(new BoundRecord(members, values, t, origin), t, null);
    }

    // The members an object initializer sets on target, in order: `M = v` is an assignment, `M = { X = 1 }` sets the members of the object or struct M has,
    // and `M = { a, b }` adds to the List M has
    private void Members(BoundExpr target, List<InitItem> items, List<BoundStat> acc)
    {
        var owner = target.Type;
        foreach (var e in items)
        {
            var s = e.Member;
            var syntax = e.Syntax;
            var origin = _b.Pos(syntax);
            if (!(syntax is MemberInitSyntax) || s == null || s.IsStatic || s.Builtin != "" || owner.Decl == null || s.Owner != owner.Decl)
            {
                _b.Refuse("initializer of " + owner.Name);
                return;
            }
            var type = owner.Args != null && owner.Args.Count > 0 ? s.Type.Subst(owner.Args, null) : s.Type;
            if (!IsPlain(type))
            {
                _b.Refuse("initializer member of type " + type.Name);
                return;
            }
            Place member;
            if (IsAccessed(s)) member = _b.Lvalues.Property(target, s, null, type, origin);
            else if (IsStorage(s)) member = _b.Lvalues.Field(target, s, type, origin);
            else
            {
                _b.Refuse("initializer member: " + NotStorage(s));
                return;
            }
            if (e.Nested != null && !e.Collection)
            {
                if (!IsObject(type) && !IsStruct(type))
                {
                    _b.Refuse("initializer of " + type.Name);
                    return;
                }
                Members(member, e.Nested, acc);
                continue;
            }
            if (e.Nested != null)
            {
                if (type.Kind != TypeKind.List || !IsCollection(type))
                {
                    _b.Refuse("initializer of " + type.Name);
                    return;
                }
                Symbol? add = null;
                var named = Builtins.Lookup(_c.Interner, type, "Add", false);
                if (named != null)
                {
                    foreach (var c in named)
                    {
                        if (c.Builtin == "List.Add") add = c;
                    }
                }
                if (add == null)
                {
                    _b.Refuse("initializer of " + type.Name);
                    return;
                }
                foreach (var item in e.Nested)
                {
                    if (item.Pair || !item.Value.IsBound)
                    {
                        _b.Refuse("expression " + ExprBinder.FormName(item.Syntax), item.Syntax);
                        return;
                    }
                    var added = _b.Val(item.Value, item.ValueSyntax!);
                    if (added.Type.Canon != type.Elem.Canon)
                    {
                        _b.Refuse("element of " + added.Type.Name + " for " + type.Name);
                        return;
                    }
                    var one = new List<BoundExpr>();
                    one.Add(added);
                    acc.Add(new BoundExprStat(new BoundBuiltinCall(member, add, one, null, TypeSym.VoidType, origin), origin));
                }
                continue;
            }
            if (!e.Value.IsBound)
            {
                _b.Refuse("initializer of " + owner.Name);
                return;
            }
            var value = _b.Val(e.Value, e.ValueSyntax!);
            if (value.Type.Canon != type.Canon)
            {
                _b.Refuse("initializer of " + value.Type.Name + " for " + type.Name);
                return;
            }
            acc.Add(new BoundExprStat(new BoundAssign(member, value, type, origin), origin));
        }
    }

    // ---- Arrays ----

    // `new T[n]`: n elements of the default value of T. `new T[] { a, b }`: an array of these elements
    public Operand NewArray(NewArraySyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        TypeSym elem;
        bool inferred = false;
        Operand first = new Operand();
        if (e.Elem != null) elem = _names.ResolveType(e.Elem, _b.Scope!);
        else if (expected != null && expected.Kind == TypeKind.Array) elem = expected.Elem;
        else
        {
            // new[] { ... }: from the element types
            elem = TypeSym.ErrorType;
            if (e.Init != null && e.Init.Elems != null && e.Init.Elems.Count > 0)
            {
                first = _b.Exprs.Synthesize(e.Init.Elems[0]);
                elem = first.Type;
                inferred = true;
            }
        }
        var type = _c.Interner.ArrayOf(elem);
        Operand length = new Operand();
        if (e.Length != null) length = _b.Exprs.Check(e.Length, TypeSym.IntType);
        List<Operand>? elements = null;
        if (e.Init != null) elements = ArrayElements(e.Init, elem, inferred, first);
        if (e.Length != null && length.Const != null && length.Const.Kind == ConstKind.Int && length.Const.I < 0)
            Error("CS0248", "Cannot create an array with a negative size", e.Length);
        else if (e.Length != null && e.Init != null)
        {
            // n in new T[n] { ... } is a constant equal to the number of elements
            if (length.Const == null) Error("CS0150", "A constant value is expected", e.Length);
            else if (length.Const.Kind == ConstKind.Int && length.Const.I != Count(e.Init)) Error("CS0847", "An array initializer of length '" + length.Const.I + "' is expected", e.Init);
        }
        if (_b.Refusable) _b.RefuseDouble(e, type, null, null);
        if (elem.IsError) return _b.Bad(TypeSym.ErrorType, origin);
        if (e.Init != null)
        {
            if (e.Length != null || !IsCollection(type)) return No("array initializer", type, origin);
            return new Operand(ArrayItems(e.Init, elements!, type, origin), type, null);
        }
        if (e.Length == null || !IsCollection(type)) return No("new array", type, origin);
        var size = _b.Val(length, e.Length);
        if (size.Type.Kind != TypeKind.Int) return No("array length of type " + size.Type.Name, type, origin);
        return new Operand(new BoundNewArray(size, type, origin), type, null);
    }

    /// <summary>`{ a, b }` を、型 t の配列を宣言する所の初期値として bind する。</summary>
    public Operand ArrayInitializer(ArrayInitSyntax init, TypeSym t)
    {
        var origin = _b.Pos(init);
        if (t.IsError)
        {
            // The elements of an array whose type is an error (a multidimensional array) are bound for what they report
            ArrayElements(init, t, false, new Operand());
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        if (t.Kind != TypeKind.Array)
        {
            Error("CS0622", "Can only use array initializer expressions to assign to array types", init);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        var elements = ArrayElements(init, t.Elem, false, new Operand());
        if (!IsCollection(t)) return No("array initializer", t, origin);
        return new Operand(ArrayItems(init, elements, t, origin), t, null);
    }

    /// <summary>field や local の初期値 init を、型 type の場所の値として bind する (`{ a, b }` は配列の初期値)。</summary>
    public Operand InitialValue(ExprSyntax init, TypeSym type)
    {
        if (init is ArrayInitSyntax elements) return ArrayInitializer(elements, type);
        return _b.Exprs.Check(init, type);
    }

    // The elements of an array initializer, each converted to the element type. first: the first element is bound already (`new[] { ... }` takes its type from it)
    private List<Operand> ArrayElements(ArrayInitSyntax init, TypeSym elem, bool firstBound, Operand first)
    {
        var elements = new List<Operand>();
        if (init.Elems == null) return elements;
        for (int i = 0; i < init.Elems.Count; i++)
        {
            // An element written `{ ... }` is one of a multidimensional array, whose type is an error: its elements are bound for what they report
            var x = init.Elems[i];
            if (x is ArrayInitSyntax inner && elem.IsError) elements.Add(ArrayInitializer(inner, elem));
            else if (x is ArrayInitSyntax jagged)
            {
                // An element of a jagged array is an array expression: `{ ... }` alone is only the initial value of a declaration
                Error("CS0623", "Array initializers can only be used in a variable or field initializer. Try using a new expression instead.", jagged);
                elements.Add(ArrayInitializer(jagged, TypeSym.ErrorType));
            }
            else if (i == 0 && firstBound) elements.Add(_b.Conv.Coerce(first, elem, x));
            else elements.Add(_b.Exprs.Check(x, elem));
        }
        if (_b.Refusable) _b.RefuseDouble(init, _c.Interner.ArrayOf(elem), null, null);
        return elements;
    }

    // An array that has the elements written, each of the type of an element
    private BoundExpr ArrayItems(ArrayInitSyntax init, List<Operand> elements, TypeSym type, int origin)
    {
        var items = new List<BoundExpr>();
        for (int i = 0; i < elements.Count; i++)
        {
            var value = _b.Val(elements[i], init.Elems![i]);
            if (value.Type.Canon != type.Elem.Canon)
            {
                _b.Refuse("element of " + value.Type.Name + " for " + type.Name);
                return new BoundBad(type, origin);
            }
            items.Add(value);
        }
        return new BoundItems(items, type, origin);
    }

    // `[a, b]`: a collection expression has no bound node. It is bound for what its elements report
    public Operand CollectionExpression(CollectionExprSyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        if (expected == null || expected.Kind != TypeKind.List && expected.Kind != TypeKind.Array)
        {
            if (expected == null) Error("CS9176", "There is no target type for the collection expression", e);
            else if (!expected.IsError) _c.Refuse(Refusal.Syntax("collection expression of type " + expected.Display(), Reason.Semantic), _b.File!, e);
            if (e.Elems != null)
            {
                foreach (var x in e.Elems) _b.Exprs.Synthesize(x);
            }
            return No("expression " + ExprBinder.FormName(e), expected ?? TypeSym.ErrorType, origin);
        }
        if (e.Elems != null)
        {
            for (int i = 0; i < e.Elems.Count; i++) _b.Exprs.Check(e.Elems[i], expected.Elem);
        }
        return No("expression " + ExprBinder.FormName(e), expected, origin);
    }
}
