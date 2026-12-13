using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// One item of an object or collection initializer, bound. `M = v`: Member and Value. `M = { ... }`: Member and Nested (Collection: the items are added to the List M has).
// `[k] = v` and `{ k, v }`: Pair, with Key and Value. An element `x` or `{ x }`: Value. An item with an error has none of these (Value is not bound)
public sealed class InitItem
{
    public Node Syntax;
    public Symbol? Member;
    public TypeSym? Type;
    public Operand Key;
    public Operand Value;
    // The syntax of the value (of a `{ x }` element: x)
    public Node? ValueSyntax;
    public List<InitItem>? Nested;
    public bool Collection;
    public bool Pair;

    public InitItem(Node syntax)
    {
        Syntax = syntax;
    }
}

// Creation: `new T(args)`, the initializers that follow it, arrays, and the creation forms that are another node (`new T?(v)`, a delegate creation, `new int()`).
// An object with an initializer is the object held once, then each member set in order (a BoundSequence).
public sealed class NewBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly Declarer _d;

    public NewBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _d = b.D;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    private Operand No(string what, TypeSym type, IlPos origin)
    {
        _b.Refuse(what);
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

    public Operand New(Node e, TypeSym? expected, int mark)
    {
        var origin = BinderState.Origin(e);
        // Anonymous type creation expressions (outside the subset; already reported by syntax)
        if (e.Value == 3) return Done(e, mark, _b.Bad(TypeSym.ErrorType, origin), null, null);
        TypeSym t;
        if (e.A != null)
        {
            t = _d.ResolveType(e.A, _b.Scope!);
            if (t.Kind == TypeKind.Nullable) return Done(e, mark, NewNullable(e, t, origin), null, null);
            // A written T? that did not resolve to Nullable<T> is a nullable reference type (or a type parameter not known to be a struct)
            if (e.A.Kind == NodeKind.NullableType && !t.IsError) Error("CS8628", "Cannot use a nullable reference type in object creation.", e);
        }
        // A target-typed new() whose target is T? creates a T
        else if (expected != null) t = expected.Kind == TypeKind.Nullable ? expected.Elem : expected;
        else
        {
            Error("CS8754", "There is no target type for 'new()'", e);
            t = TypeSym.ErrorType;
        }
        int n = e.Count;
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
                    if (decl.IsInterface) Error("CS0144", "Cannot create an instance of the abstract type or interface '" + decl.Name + "'", e);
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
                    single = _b.Exprs.Synthesize(e.Item(0).A!);
                    var st = single.Type;
                    if (st.Kind == TypeKind.Int)
                    {
                        _c.Refuse(Refusal.Api("System.Collections.Generic.List<T>", Reason.Runtime), e);
                    }
                    else if (st.Kind == TypeKind.List || st.Kind == TypeKind.Array || st.Kind == TypeKind.KeyCollection || st.Kind == TypeKind.ValueCollection)
                    {
                        var se = st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Kind == TypeKind.ValueCollection ? st.Arg(1) : st.Elem;
                        if (!TypeSym.Same(se, t.Elem)) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "' to 'List<" + t.Elem.Display() + ">'", e);
                        kind = KindListCopy;
                    }
                    else if (!st.IsError) Error("CS1503", "Argument 1: cannot convert from '" + st.Display() + "'", e);
                }
                else Error("CS1729", "'List<T>' does not contain a constructor that takes " + n + " arguments", e);
                break;
            case TypeKind.Dict:
                kind = KindDict;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.Dictionary<TKey, TValue>", Reason.Runtime), e);
                break;
            case TypeKind.HashSet:
                kind = KindHashSet;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.HashSet<T>", Reason.Runtime), e);
                break;
            case TypeKind.Queue:
                kind = KindQueue;
                if (n != 0) _c.Refuse(Refusal.Api("System.Collections.Generic.Queue<T>", Reason.Runtime), e);
                break;
            case TypeKind.Utf8Bytes:
                kind = KindUtf8Bytes;
                if (n > 1) Error("CS1729", "'Utf8Bytes' does not contain a constructor that takes " + n + " arguments", e);
                else if (n == 1) single = _b.Exprs.Check(e.Item(0).A!, TypeSym.StringType);
                break;
            case TypeKind.Random:
                kind = KindRandom;
                if (n > 1) Error("CS1729", "'Random' does not contain a constructor that takes " + n + " arguments", e);
                else if (n == 1) single = _b.Exprs.Check(e.Item(0).A!, TypeSym.IntType);
                break;
            case TypeKind.Error:
                _b.Calls.PreBind(new ArgList(e, null));
                break;
            case TypeKind.Delegate:
                // Delegate creation expressions (`new Action<int>(M)`, `new D(lambda)`, `new D(d)`) are the same as converting the argument to the delegate
                if (n == 1 && e.B == null && e.Item(0).Text == "")
                {
                    var function = _b.Exprs.Check(e.Item(0).A!, t);
                    var same = new Operand(function.E, t, function.Const);
                    if (_b.Checks.Checking(e)) _b.Checks.Bound(e, mark, t, null);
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
                    var zero = n == 0 && e.B == null && !t.IsNullable ? Constants.DefaultConst(t) : null;
                    if (zero != null)
                    {
                        if (_b.Checks.Checking(e)) _b.Checks.Bound(e, mark, t, null);
                        var value = DefaultFor(t, origin);
                        if (value == null) return No("default of " + t.Name, t, origin);
                        return new Operand(value, t, zero);
                    }
                    // object and string constructors (`new object()`, `new string(chars)`) exist in .NET but are outside the subset
                    if (t.Kind == TypeKind.Object || t.Kind == TypeKind.String)
                    {
                        _b.Calls.PreBind(new ArgList(e, null));
                        _c.Refuse(Refusal.Api(t.Display(), Reason.Runtime), e);
                        break;
                    }
                    Error("CS0143", "The type '" + t.Display() + "' has no constructors defined", e);
                    break;
                }
        }
        if (ctor != null) _b.UseOfHost(e, ctor, null, 0);
        var init = e.B;
        // `new List<T> { a, b }` and `new HashSet<T> { a, b }`: a collection of these elements. `new Dictionary<K, V> { { k, v }, [k] = v }`: one of these pairs
        if (init != null && (kind == KindList || kind == KindHashSet || kind == KindDict))
        {
            var items = Initializer(init, t);
            return Done(e, mark, CollectionWith(e, t, kind, items, origin), args, items);
        }
        // A new value of a type of the host: its members by name (the host makes the value; a constructor with arguments is not called)
        if (t.Decl != null && t.Decl.IsRef && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct))
        {
            var items = init != null ? Initializer(init, t) : null;
            return Done(e, mark, HostValue(e, t, items, origin), args, items);
        }
        // `new T(args) { M = v }`: the object, then each member set in order
        if (init != null && (kind != KindClass && kind != KindStruct || !IsObject(t) && !IsStruct(t)))
        {
            var items = Initializer(init, t);
            return Done(e, mark, No("initializer of " + t.Name, t, origin), args, items);
        }
        var made = Creation(e, t, kind, ctor, args, single, origin);
        if (init == null) return Done(e, mark, made, args, null);
        var before = new List<BoundStat>();
        var held = _b.Temp(_b.Val(made, e), before);
        var members = Initializer(init, t);
        Members(held, members, before);
        return Done(e, mark, new Operand(new BoundSequence(before, held, t, origin), t, null), args, members);
    }

    // What the subset leaves out of a creation is looked for once it is bound
    private Operand Done(Node e, int mark, Operand made, ArgList? args, List<InitItem>? items)
    {
        if (_b.Checks.Checking(e)) _b.Checks.New(e, mark, made.Type, args != null ? args.TypeArgs : null, items);
        return made;
    }

    // The creation itself, without an initializer
    private Operand Creation(Node creation, TypeSym t, int kind, Symbol? ctor, ArgList? args, Operand single, IlPos origin)
    {
        int count = creation.List != null ? creation.List.Count : 0;
        // `new List<T>(source)`: a List of the elements of a List or an array of T, or of the keys or the values of a Dictionary
        if (kind == KindListCopy)
        {
            if (count != 1 || t.Kind != TypeKind.List || !IsCollection(t)) return No("new of " + t.Name, t, origin);
            var a = creation.List![0];
            if (a.Flags != 0 || a.A == null) return No("new of " + t.Name, t, origin);
            var st = single.Type;
            if (IlTypes.IsDictCollection(st))
            {
                if (!SameType(st.Kind == TypeKind.KeyCollection ? st.Arg(0) : st.Arg(1), t.Elem)) return No("new of " + t.Name + " from " + st.Name, t, origin);
            }
            else if (st.Kind != TypeKind.List && st.Kind != TypeKind.Array || !IsCollection(st) || !SameType(st.Elem, t.Elem)) return No("new of " + t.Name + " from " + st.Name, t, origin);
            var source = _b.Val(single, a.A);
            if (!SameType(source.Type, st)) return No("new of " + t.Name + " from " + source.Type.Name, t, origin);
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
            if ((kind == KindUtf8Bytes ? !IlTypes.IsUtf8Bytes(t) : t.Kind != TypeKind.Random) || count > 1) return No("new of " + t.Name, t, origin);
            var given = new List<BoundExpr>();
            if (count == 1)
            {
                var a = creation.List![0];
                if (a.Flags != 0 || a.A == null) return No("new of " + t.Name, t, origin);
                var value = _b.Val(single, a.A);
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
    private Operand NewNullable(Node e, TypeSym t, IlPos origin)
    {
        int n = e.Count;
        Operand held = new Operand();
        if (n > 1)
        {
            _b.Calls.PreBind(new ArgList(e, null));
            Error("CS1729", "'" + t.Display() + "' does not contain a constructor that takes " + n + " arguments", e);
        }
        else if (n == 1)
        {
            var arg = e.Item(0);
            if (arg.Has(Mods.Ref) || arg.Has(Mods.Out) || arg.Has(Mods.In))
            {
                _b.Calls.PreBind(new ArgList(e, null));
                Error("CS1615", "Argument 1 may not be passed with the '" + (arg.Has(Mods.Ref) ? "ref" : arg.Has(Mods.Out) ? "out" : "in") + "' keyword", arg);
            }
            else
            {
                held = _b.Exprs.Bind(arg.A!, t.Elem);
                var from = held.Type;
                if (!from.IsError && _b.Conv.ImplicitKind(held.Const, from, t.Elem) < 0) Error("CS1503", "Argument 1: cannot convert from '" + from.Display() + "' to '" + t.Elem.Display() + "'", arg.A!);
                else held = _b.Conv.Coerce(held, t.Elem, arg.A!);
            }
        }
        List<InitItem>? items = null;
        if (e.B != null) items = Initializer(e.B, t);
        if (!IsNullable(t) || items != null && items.Count > 0 || n > 1) return No("new of " + t.Name, t, origin);
        if (n == 0) return new Operand(new BoundConversion(BoundConversionKind.Cast, new BoundLiteral(new ConstValue(ConstKind.Null), t, origin), t, origin), t, null);
        var a = e.List![0];
        if (a.Flags != 0 || a.A == null || !held.IsBound) return No("new of " + t.Name, t, origin);
        var value = _b.Val(held, a.A);
        if (!SameType(value.Type, t.Elem)) return No("new of " + t.Name + " from " + value.Type.Name, t, origin);
        return new Operand(new BoundConversion(BoundConversionKind.ToNullable, value, t, origin), t, null);
    }

    // ---- Initializers ----

    /// <summary>`{ ... }` の initializer init を、型 t の object か collection のものとして bind する。</summary>
    public List<InitItem> Initializer(Node init, TypeSym t)
    {
        var items = new List<InitItem>();
        if (init.List == null) return items;
        if (init.Kind == NodeKind.ObjectInit)
        {
            // Each member is set at most once in one initializer (CS1912)
            var initialized = new List<Symbol>();
            foreach (var item in init.List)
            {
                var bound = new InitItem(item);
                items.Add(bound);
                if (item.Kind == NodeKind.MemberInit)
                {
                    Symbol? member = null;
                    if (t.Decl != null)
                    {
                        var list = t.Decl.Lookup(item.Text);
                        if (list != null) member = list[0];
                    }
                    if (member == null || member.Kind != SymKind.Field && member.Kind != SymKind.Property)
                    {
                        if (!t.IsError) Error("CS0117", "'" + t.Display() + "' does not contain a definition for '" + item.Text + "'", item);
                        _b.Exprs.Synthesize(item.A!);
                        continue;
                    }
                    if (member.IsStatic) Error("CS1914", "Static field or property '" + member.Name + "' cannot be assigned in an object initializer", item);
                    if (initialized.Contains(member)) Error("CS1912", "Duplicate initialization of member '" + member.Name + "'", item);
                    else initialized.Add(member);
                    bool nestedInit = item.A!.Kind == NodeKind.ObjectInit || item.A.Kind == NodeKind.CollectionInit;
                    if (member.Kind == SymKind.Property && !member.HasSetter && !member.IsInit && !nestedInit) Error("CS0200", "Property or indexer '" + member.Name + "' cannot be assigned to -- it is read only", item);
                    bound.Member = member;
                    var mt = member.Type.Subst(t.Args, null);
                    bound.Type = mt;
                    if (_b.Checks.Checking(item)) _b.Checks.DoubleType(item, mt);
                    if (nestedInit)
                    {
                        // Nested initializer: initializes the existing member's object / collection
                        bound.Collection = item.A.Kind == NodeKind.CollectionInit;
                        bound.Nested = Initializer(item.A, mt);
                    }
                    else
                    {
                        bound.Value = _b.Exprs.Check(item.A, mt);
                        bound.ValueSyntax = item.A;
                    }
                }
                else
                {
                    // [k] = v
                    if (t.Kind != TypeKind.Dict)
                    {
                        _c.Refuse(Refusal.Syntax("index initializer", Reason.Semantic), item);
                        continue;
                    }
                    bound.Pair = true;
                    bound.Key = _b.Exprs.Check(item.A!, t.Arg(0));
                    bound.Value = _b.Exprs.Check(item.B!, t.Arg(1));
                    bound.ValueSyntax = item.B;
                }
            }
            return items;
        }
        // Collection initializers
        for (int i = 0; i < init.List.Count; i++)
        {
            var item = init.List[i];
            var bound = new InitItem(item);
            items.Add(bound);
            if (t.Kind == TypeKind.List || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue)
            {
                if (item.Kind == NodeKind.ArrayInit)
                {
                    // { x } holds the arguments of one Add call, and Add of these collections takes one argument: the element is x itself
                    if (item.Count == 0)
                    {
                        Error("CS1920", "Element initializer cannot be empty", item);
                        continue;
                    }
                    if (item.Count != 1)
                    {
                        foreach (var arg in item.List!) _b.Exprs.Synthesize(arg);
                        Error("CS1501", "No overload for method 'Add' takes " + item.Count + " arguments", item);
                        continue;
                    }
                    item = item.Item(0);
                }
                bound.Value = _b.Exprs.Check(item, t.Elem);
                bound.ValueSyntax = item;
                if (t.Kind == TypeKind.Queue) _c.Refuse(Refusal.Syntax("Queue initializer", Reason.Semantic), item);
            }
            else if (t.Kind == TypeKind.Dict)
            {
                if (item.Kind != NodeKind.ArrayInit || item.Count != 2)
                {
                    Error("CS7036", "Dictionary initializer element must be { key, value }", item);
                    continue;
                }
                bound.Pair = true;
                bound.Key = _b.Exprs.Check(item.Item(0), t.Arg(0));
                bound.Value = _b.Exprs.Check(item.Item(1), t.Arg(1));
                bound.ValueSyntax = item.Item(1);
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
    private Operand CollectionWith(Node creation, TypeSym t, int kind, List<InitItem> items, IlPos origin)
    {
        var init = creation.B!;
        int count = creation.List != null ? creation.List.Count : 0;
        bool empty = init.List == null || init.List.Count == 0;
        if (count != 0 || !IsCollection(t)) return No("initializer of " + t.Name, t, origin);
        if (kind == KindDict)
        {
            if (t.Kind != TypeKind.Dict) return No("initializer of " + t.Name, t, origin);
            var pairs = new List<BoundExpr>();
            foreach (var e in items)
            {
                if (!e.Pair || !e.Key.IsBound || !e.Value.IsBound) return No("initializer of " + t.Name, t, origin);
                var key = _b.Val(e.Key, e.Syntax.Kind == NodeKind.IndexInit ? e.Syntax.A! : e.Syntax.Item(0));
                var value = _b.Val(e.Value, e.ValueSyntax!);
                if (!SameType(key.Type, t.Arg(0)) || !SameType(value.Type, t.Arg(1))) return No("pair of " + key.Type.Name + " and " + value.Type.Name + " for " + t.Name, t, origin);
                pairs.Add(key);
                pairs.Add(value);
            }
            return new Operand(new BoundEntries(pairs, t, origin), t, null);
        }
        if (init.Kind != NodeKind.CollectionInit && !empty) return No("initializer of " + t.Name, t, origin);
        if (kind == KindList ? t.Kind != TypeKind.List : t.Kind != TypeKind.HashSet) return No("initializer of " + t.Name, t, origin);
        if (empty) return new Operand(new BoundNewCollection(t, origin), t, null);
        var elements = Elements(items, t, origin);
        if (elements == null) return new Operand(new BoundBad(t, origin), t, null);
        return new Operand(new BoundItems(elements, t, origin), t, null);
    }

    // The elements written for a new List or HashSet, each of the type of an element
    private List<BoundExpr>? Elements(List<InitItem> items, TypeSym type, IlPos origin)
    {
        var elements = new List<BoundExpr>();
        foreach (var item in items)
        {
            if (item.Pair || !item.Value.IsBound)
            {
                _b.Refuse("expression " + item.Syntax.Kind, item.Syntax);
                return null;
            }
            var value = _b.Val(item.Value, item.ValueSyntax!);
            if (!SameType(value.Type, type.Elem))
            {
                _b.Refuse("element of " + value.Type.Name + " for " + type.Name);
                return null;
            }
            elements.Add(value);
        }
        return elements;
    }

    // A new value of a type of the host, with each member written set to its value
    private Operand HostValue(Node creation, TypeSym t, List<InitItem>? items, IlPos origin)
    {
        int count = creation.List != null ? creation.List.Count : 0;
        if (count > 0 || !IsPlain(t)) return No("new of a host type with arguments", t, origin);
        var members = new List<Symbol>();
        var values = new List<BoundExpr>();
        if (items != null)
        {
            foreach (var e in items)
            {
                if (e.Syntax.Kind != NodeKind.MemberInit || e.Syntax.A == null || e.Member == null || e.Nested != null || !e.Value.IsBound) return No("initializer of " + t.Name, t, origin);
                values.Add(_b.Calls.Given(e.Value, e.Syntax.A, e.Member.Type));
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
            var origin = BinderState.Origin(syntax);
            if (syntax.Kind != NodeKind.MemberInit || syntax.A == null || s == null || s.IsStatic || s.Builtin != "" || owner.Decl == null || s.Owner != owner.Decl)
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
            BoundExpr member;
            if (IsAccessed(s)) member = new BoundProperty(target, s, null, type, origin);
            else if (IsStorage(s)) member = new BoundField(target, s, type, origin);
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
                var named = Builtins.Lookup(type, "Add", false);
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
                        _b.Refuse("expression " + item.Syntax.Kind, item.Syntax);
                        return;
                    }
                    var added = _b.Val(item.Value, item.ValueSyntax!);
                    if (!SameType(added.Type, type.Elem))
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
            var value = _b.Val(e.Value, syntax.A);
            if (!SameType(value.Type, type))
            {
                _b.Refuse("initializer of " + value.Type.Name + " for " + type.Name);
                return;
            }
            acc.Add(new BoundExprStat(new BoundAssign(member, value, type, origin), origin));
        }
    }

    // ---- Arrays ----

    // `new T[n]`: n elements of the default value of T. `new T[] { a, b }`: an array of these elements
    public Operand NewArray(Node e, TypeSym? expected, int mark)
    {
        var origin = BinderState.Origin(e);
        TypeSym elem;
        bool inferred = false;
        Operand first = new Operand();
        if (e.A != null) elem = _d.ResolveType(e.A, _b.Scope!);
        else if (expected != null && expected.Kind == TypeKind.Array) elem = expected.Elem;
        else
        {
            // new[] { ... }: from the element types
            elem = TypeSym.ErrorType;
            if (e.C != null && e.C.List != null && e.C.List.Count > 0)
            {
                first = _b.Exprs.Synthesize(e.C.List[0]);
                elem = first.Type;
                inferred = true;
            }
        }
        var type = TypeSym.ArrayOf(elem);
        Operand length = new Operand();
        if (e.B != null) length = _b.Exprs.Check(e.B, TypeSym.IntType);
        List<Operand>? elements = null;
        if (e.C != null) elements = ArrayElements(e.C, elem, inferred, first);
        if (e.B != null && length.Const != null && length.Const.Kind == ConstKind.Int && length.Const.I < 0)
            Error("CS0248", "Cannot create an array with a negative size", e.B);
        else if (e.B != null && e.C != null)
        {
            // n in new T[n] { ... } is a constant equal to the number of elements
            if (length.Const == null) Error("CS0150", "A constant value is expected", e.B);
            else if (length.Const.Kind == ConstKind.Int && length.Const.I != e.C.Count) Error("CS0847", "An array initializer of length '" + length.Const.I + "' is expected", e.C);
        }
        if (_b.Checks.Checking(e)) _b.Checks.NewArray(e, mark, type, e.B != null ? length.Const : null);
        if (e.C != null)
        {
            if (e.B != null || !IsCollection(type)) return No("array initializer", type, origin);
            return new Operand(ArrayItems(e.C, elements!, type, origin), type, null);
        }
        if (e.B == null || !IsCollection(type)) return No("new array", type, origin);
        var size = _b.Val(length, e.B);
        if (size.Type.Kind != TypeKind.Int) return No("array length of type " + size.Type.Name, type, origin);
        return new Operand(new BoundNewArray(size, type, origin), type, null);
    }

    /// <summary>`{ a, b }` を、型 t の配列を宣言する所の初期値として bind する。</summary>
    public Operand ArrayInitializer(Node init, TypeSym t)
    {
        var origin = BinderState.Origin(init);
        if (t.Kind != TypeKind.Array && _b.Exprs.Reported(init.File, "MultiDimensionalArray"))
        {
            var inner = ArrayElements(init, t, false, new Operand());
            var nested = TypeSym.ArrayOf(t);
            if (!IsCollection(nested)) return No("array initializer", nested, origin);
            return new Operand(ArrayItems(init, inner, nested, origin), nested, null);
        }
        if (t.Kind != TypeKind.Array)
        {
            if (!t.IsError) Error("CS0622", "Can only use array initializer expressions to assign to array types", init);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        var elements = ArrayElements(init, t.Elem, false, new Operand());
        if (!IsCollection(t)) return No("array initializer", t, origin);
        return new Operand(ArrayItems(init, elements, t, origin), t, null);
    }

    /// <summary>field や local の初期値 init を、型 type の場所の値として bind する (`{ a, b }` は配列の初期値)。</summary>
    public Operand InitialValue(Node init, TypeSym type)
    {
        if (init.Kind == NodeKind.ArrayInit) return ArrayInitializer(init, type);
        return _b.Exprs.Check(init, type);
    }

    // The elements of an array initializer, each converted to the element type. first: the first element is bound already (`new[] { ... }` takes its type from it)
    private List<Operand> ArrayElements(Node init, TypeSym elem, bool firstBound, Operand first)
    {
        var elements = new List<Operand>();
        if (init.List == null) return elements;
        for (int i = 0; i < init.List.Count; i++)
        {
            // For a multidimensional array initializer (`{{0, 1}, {2, 3}}`; multidimensional arrays are outside the subset and already reported at the type), only the element values are checked
            var x = init.List[i];
            if (x.Kind == NodeKind.ArrayInit && elem.Kind != TypeKind.Array && _b.Exprs.Reported(x.File, "MultiDimensionalArray"))
            {
                var inner = ArrayElements(x, elem, false, new Operand());
                var nested = TypeSym.ArrayOf(elem);
                var origin = BinderState.Origin(x);
                elements.Add(IsCollection(nested) ? new Operand(ArrayItems(x, inner, nested, origin), nested, null) : No("array initializer", nested, origin));
                continue;
            }
            if (i == 0 && firstBound) elements.Add(_b.Conv.Coerce(first, elem, x));
            else elements.Add(_b.Exprs.Check(x, elem));
        }
        if (_b.Checks.Checking(init)) _b.Checks.DoubleType(init, TypeSym.ArrayOf(elem));
        return elements;
    }

    // An array that has the elements written, each of the type of an element
    private BoundExpr ArrayItems(Node init, List<Operand> elements, TypeSym type, IlPos origin)
    {
        var items = new List<BoundExpr>();
        for (int i = 0; i < elements.Count; i++)
        {
            var value = _b.Val(elements[i], init.List![i]);
            if (!SameType(value.Type, type.Elem))
            {
                _b.Refuse("element of " + value.Type.Name + " for " + type.Name);
                return new BoundBad(type, origin);
            }
            items.Add(value);
        }
        return new BoundItems(items, type, origin);
    }

    // `[a, b]`: a collection expression has no bound node. It is bound for what its elements report
    public Operand CollectionExpression(Node e, TypeSym? expected)
    {
        var origin = BinderState.Origin(e);
        if (expected == null || expected.Kind != TypeKind.List && expected.Kind != TypeKind.Array)
        {
            if (expected == null) Error("CS9176", "There is no target type for the collection expression", e);
            else if (!expected.IsError) _c.Refuse(Refusal.Syntax("collection expression of type " + expected.Display(), Reason.Semantic), e);
            if (e.List != null)
            {
                foreach (var x in e.List) _b.Exprs.Synthesize(x);
            }
            return No("expression " + e.Kind, expected ?? TypeSym.ErrorType, origin);
        }
        if (e.List != null)
        {
            for (int i = 0; i < e.List.Count; i++) _b.Exprs.Check(e.List[i], expected.Elem);
        }
        return No("expression " + e.Kind, expected, origin);
    }
}
