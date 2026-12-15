using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>
/// entity の名前の text を作る唯一の module。名前の text は 4 つの形を持ち、どれも identity (宣言の名前、持ち主、parameter の型) だけから決まる。
/// display は C# の書き方 (`Game.Add(int,List&lt;Node&gt;)`) で、VM の関数と型の名前、trace、message が使う。
/// short は parameter の型を書かない C# の名前 (`Add`) で、host が overload の無い method を名指すのに使う。
/// host は --ref の型と member の wire name で、lub-gen も同じ関数を呼ぶ。
/// C は display を C の識別子にした単射の符号化で、CDecode が display に戻す。
/// </summary>
public static class Names
{
    // ---- display: types ----

    // The names the text of a member gives the built-in types (TypeText): a type the program declares in the global namespace
    // under one of them, and the types inside it, are written with `global::`, so that the text of each type is its own
    private static HashSet<string>? _builtinTexts;

    private static bool IsBuiltinText(string name)
    {
        if (_builtinTexts == null)
        {
            var b = new HashSet<string>();
            foreach (var n in "List Dictionary HashSet Queue KeyValuePair Action Func Utf8Bytes Rune Random".Split(' ')) b.Add(n);
            _builtinTexts = b;
        }
        return _builtinTexts.Contains(name);
    }

    /// <summary>
    /// namespace か型の path outer ("" なら global) の中の名前 name の display の path。C# の keyword と同じ綴りの名前は `@` を付ける (`N.@event`)。
    /// </summary>
    public static string Path(string outer, string name)
    {
        string part = Strings.IsKeyword(name) ? "@" + name : name;
        return outer == "" ? part : outer + "." + part;
    }

    /// <summary>
    /// 宣言した型の display の path: namespace と外側の型を `.` でつなぐ (`A.B_C`、`Outer.Inner`)。export の項の名前で、VM の型の名前で、C の型名の元である。
    /// fullName は namespace と外側の型と名前を `.` でつないだもの。
    /// </summary>
    public static string TypePath(string fullName)
    {
        var path = "";
        if (fullName == "") return path;
        foreach (var part in fullName.Split('.')) path = Path(path, part);
        return path;
    }

    /// <summary>
    /// 宣言した型の display の path (TypePath)、closed な型ならその path (ClosedType)。export の項の名前で、VM の型の名前で、C の型名の元である。
    /// </summary>
    public static string Type(TypeDeclSym t)
    {
        if (t.Open != null) return ClosedType(t.Open, t.OpenArgs!);
        return t.PathHasKeyword ? TypePath(t.FullName) : t.FullName;
    }

    /// <summary>generic な型 open を args で閉じた型の display の path (`N.Box&lt;int,List&lt;string&gt;&gt;`)。</summary>
    public static string ClosedType(TypeDeclSym open, List<TypeSym> args)
    {
        return Path(open.Outer != null ? Type(open.Outer) : TypePath(open.Namespace), open.Name) + "<" + TypeTexts(args, null, null) + ">";
    }

    /// <summary>generic な型 open を args で閉じた型の、symbol table の中の名前 (`Box&lt;int&gt;`)。</summary>
    public static string ClosedName(TypeDeclSym open, List<TypeSym> args)
    {
        return open.Name + "<" + TypeTexts(args, null, null) + ">";
    }

    /// <summary>generic な method generic を args で閉じた method の、symbol table の中の名前 (`Map&lt;int&gt;`。program が書ける名前でない)。</summary>
    public static string ClosedMethodName(Symbol generic, List<TypeSym> args)
    {
        return generic.Name + "<" + TypeTexts(args, null, null) + ">";
    }

    /// <summary>
    /// 型 t の C# の表示 (Roslyn の ToDisplayString): 組み込みの generic な型は namespace を付け (`System.Collections.Generic.List&lt;int&gt;`)、
    /// 型の引数は `, ` で区切る。C# の keyword と同じ綴りの名前は `@` を付ける。
    /// </summary>
    public static string TypeDisplay(TypeSym t)
    {
        if (t.Annotated) return TypeDisplayPlain(t) + "?";
        return TypeDisplayPlain(t);
    }

    // Whether d is, or closes, the library's System.ValueTuple that a tuple of its arity is (TypeTable.TupleDecl)
    private static bool IsTupleDecl(TypeDeclSym d)
    {
        var open = d.Open != null ? d.Open : d;
        return d.Table.TupleDecl(open.TypeParams.Count) == open;
    }

    /// <summary>参照型の `?` を書かない TypeDisplay。</summary>
    public static string TypeDisplayPlain(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Nullable: return TypeDisplay(t.Elem) + "?";
            case TypeKind.Array: return TypeDisplay(t.Elem) + "[]";
            case TypeKind.List: return "System.Collections.Generic.List<" + TypeDisplay(t.Elem) + ">";
            case TypeKind.Dict: return "System.Collections.Generic.Dictionary<" + TypeDisplay(t.Arg(0)) + ", " + TypeDisplay(t.Arg(1)) + ">";
            case TypeKind.HashSet: return "System.Collections.Generic.HashSet<" + TypeDisplay(t.Elem) + ">";
            case TypeKind.Queue: return "System.Collections.Generic.Queue<" + TypeDisplay(t.Elem) + ">";
            case TypeKind.KeyValuePair: return "System.Collections.Generic.KeyValuePair<" + TypeDisplay(t.Arg(0)) + ", " + TypeDisplay(t.Arg(1)) + ">";
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                return "System.Collections.Generic.Dictionary<" + TypeDisplay(t.Arg(0)) + ", " + TypeDisplay(t.Arg(1)) + ">." + t.Name;
            case TypeKind.Tuple:
                {
                    // If elements have names, write them after the type (`(int x, int y)`)
                    var parts = new List<string>();
                    for (int i = 0; i < t.Args!.Count; i++)
                    {
                        string name = t.Names != null && i < t.Names.Count ? t.Names[i] : "";
                        parts.Add(name != "" ? TypeDisplay(t.Args[i]) + " " + name : TypeDisplay(t.Args[i]));
                    }
                    return "(" + string.Join(", ", parts) + ")";
                }
            case TypeKind.Delegate:
                {
                    var parts = new List<string>();
                    foreach (var a in t.Args!) parts.Add(TypeDisplay(a));
                    if (t.Ret!.Kind == TypeKind.Void)
                    {
                        if (parts.Count == 0) return "System.Action";
                        return "System.Action<" + string.Join(", ", parts) + ">";
                    }
                    parts.Add(TypeDisplay(t.Ret));
                    return "System.Func<" + string.Join(", ", parts) + ">";
                }
            case TypeKind.Class:
            case TypeKind.Struct:
            case TypeKind.Interface:
            case TypeKind.Enum:
                // The library's System.ValueTupleN is displayed in tuple syntax (`(T1, T2)`)
                if (t.Decl != null && IsTupleDecl(t.Decl))
                {
                    var parts = new List<string>();
                    if (t.Args != null && t.Args.Count > 0)
                    {
                        foreach (var a in t.Args) parts.Add(TypeDisplay(a));
                    }
                    else if (t.Decl.OpenArgs != null)
                    {
                        foreach (var a in t.Decl.OpenArgs) parts.Add(TypeDisplay(a));
                    }
                    else
                    {
                        foreach (var p in t.Decl.TypeParams) parts.Add(p);
                    }
                    return "(" + string.Join(", ", parts) + ")";
                }
                if (t.Decl != null)
                {
                    var name = Type(t.Decl);
                    if (t.Args != null && t.Args.Count > 0)
                    {
                        var parts = new List<string>();
                        foreach (var a in t.Args) parts.Add(TypeDisplay(a));
                        return name + "<" + string.Join(", ", parts) + ">";
                    }
                    if (t.Decl.TypeParams.Count > 0) return name + "<" + string.Join(", ", t.Decl.TypeParams) + ">";
                    return name;
                }
                break;
            case TypeKind.Utf8Bytes: return "TinySystem.Text.Utf8Bytes";
            case TypeKind.Rune: return "System.Text.Rune";
            case TypeKind.Random: return "TinySystem.Random";
        }
        return t.Name;
    }

    // ---- display: the owner and the members of a type ----

    /// <summary>member の持ち主の型の text: export の項の名前 (--ref の型は host の path。組み込みの型の member には "")。</summary>
    public static string Owner(Symbol member)
    {
        if (member.Owner == null) return "";
        return member.Owner.IsRef ? HostPath(member.Owner) : Type(member.Owner);
    }

    /// <summary>method でない member (field、property、enum の member) の型の中の text: C# の名前 (--ref の型の member は host の名前)。</summary>
    public static string Member(Symbol member)
    {
        return member.Owner != null && member.Owner.IsRef ? Host(member) : member.Name;
    }

    // The host name of a member of a --ref type: of an enum member its constant (HostConst), of any other member HostMember
    private static string Host(Symbol member)
    {
        return member.Kind == SymKind.EnumMember ? HostConst(member.Name) : HostMember(member.Name);
    }

    /// <summary>property の get accessor の型の中の text。</summary>
    public static string Getter(Symbol property) => "get_" + Member(property);

    /// <summary>property の set accessor の型の中の text。</summary>
    public static string Setter(Symbol property) => "set_" + Member(property);

    /// <summary>型が宣言なしに持つ、新しい object を作る constructor (record の positional な constructor も。struct なら 0 の値) の型の中の text。</summary>
    public const string New = "new";

    /// <summary>struct が宣言なしに持つ、値を作る constructor (record の positional な constructor も) の型の中の text。括弧を持たないので method の text とは別である。</summary>
    public const string StructCtor = "ctor";

    /// <summary>struct の 0 の値 (IlNewObj が作る) の identity の名前。宣言が持てない名前で、constructor (StructCtor) とは別の entity である。</summary>
    public const string ZeroValue = "<new>";

    /// <summary>instance member の receiver の、IL の local の名前。`&lt;` を持つので、program の local の名前とは別である。</summary>
    public const string This = "<this>";

    /// <summary>closure conversion が作る、関数値が `this` を読む cell の名前。</summary>
    public const string ThisCell = "<cell this>";

    /// <summary>compiler が作る local (一時の値、compiler が作る関数の parameter) の名前: `&lt;` と role (`&lt;t3&gt;`)。program の local の名前とは別である。</summary>
    public static string Temp(string role) => "<" + role + ">";

    /// <summary>local の名前が compiler の作ったもの (receiver か Temp) か。</summary>
    public static bool IsMade(string local) => local.StartsWith("<");

    /// <summary>struct の member ごとの等価 (型の関数) の型の中の text。</summary>
    public const string Equality = "op_Equality";
    public const string Inequality = "op_Inequality";

    /// <summary>型 owner の member の display (`Game.Add(int,int)`): VM の関数と static の名前で、C の名前の元である。</summary>
    public static string Display(string owner, string member) => owner + "." + member;

    // The functions the backends make for a type: their names have `<`, which no member of the program can spell

    /// <summary>型 owner の static の初期化子の VM の関数の名前 (`Game.&lt;static&gt;`)。</summary>
    public static string StaticInit(string owner) => owner + ".<static>";

    /// <summary>reload で足した static と評価し直す static の初期化子の VM の関数の名前 (`Game.&lt;reload-static&gt;`)。</summary>
    public static string ReloadStatic(string owner) => owner + ".<reload-static>";

    /// <summary>型 owner の instance field の初期化子の VM の関数の名前 (`Game.&lt;init&gt;hp`)。</summary>
    public static string FieldInit(string owner, string field) => Display(owner, FieldInitMember(field));

    /// <summary>field の初期値を返す関数 (Identity.FieldInit) の型の中の text (`&lt;init&gt;hp`)。</summary>
    public static string FieldInitMember(string field) => "<init>" + field;

    /// <summary>関数の中の ordinal 番目の関数値 (Identity.Lambda) の型の中の text: その関数の型の中の text と番号 (`Run()&lt;lambda0&gt;`)。
    /// 関数値の code に依らない (code は版で、名前ではない)。</summary>
    public static string Lambda(string outer, int ordinal) => outer + "<lambda" + ordinal + ">";

    /// <summary>型 owner の static の初期化を始めたかの印の VM の static の名前 (`Game.&lt;init&gt;`)。</summary>
    public static string StaticInitFlag(string owner) => owner + ".<init>";

    /// <summary>interface の selector の型で受けて、型 owner の method を呼ぶ VM の関数の名前 (`Game.Run(int)&lt;adapter&gt;`)。</summary>
    public static string Adapter(string owner, string method) => owner + "." + method + "<adapter>";

    // ---- display: the text of a member in its type ----

    /// <summary>
    /// method の型の中の text: 名前と parameter の型の text (`Add(int,List&lt;Node&gt;)`)。method の宣言だけで決まり (型がほかに何を宣言するかに依らない)、
    /// 1 つの型の 2 つの method が同じ text を持つことは無い (識別子は `(` を持たない)。
    /// interface の method を実装する method は、その method の text を持つ (2 つは型の 1 つの slot である)。
    /// closed な generic method は名前の後に type argument を持つ (`Map&lt;int,string&gt;(List&lt;int&gt;)`)。
    /// closed な型の member で parameter の型が type parameter を名指すものは、閉じた型の後に宣言の型を持つ (`Put(int:!0)`)。
    /// 別の member が同じ閉じた型を持ちうるからである (`Box&lt;int&gt;` の `Put(T)` と `Put(int)`)。
    /// </summary>
    public static string Method(Symbol m)
    {
        if (m.Kind != SymKind.Method) return m.Name;
        if (m.Operator != "")
        {
            var op = Operator(m);
            if (op != null) return op;
        }
        return MethodText(m);
    }

    /// <summary>method の short: parameter の型を書かない C# の名前 (closed な generic method なら generic な method の名前)。host は overload の無い method をこれで名指す。</summary>
    public static string Short(Symbol m)
    {
        return m.MethodArgs != null && m.Open != null ? m.Open.Name : m.Name;
    }

    private static string MethodText(Symbol m)
    {
        if (m.Owner != null && m.Owner.IsRef) return Host(m);
        if (m.Owner == null) return m.Name;
        var implemented = ImplementedInterfaceMethod(m, out bool closes);
        // Methods of a --ref interface use the C# name (not the host name; tcs check stops at RefInterfaceImplementation, and the tcs VM and C call by the C# name)
        if (implemented != null && implemented.Owner != null && implemented.Owner.IsRef) return implemented.Name;
        // The method of a generic interface, as the type names the interface (`IHandle<int>`): the text the member has in the closed interface
        if (implemented != null && closes) return implemented.Name + "(" + Closed(Signature(m, null), Signature(implemented, implemented.Owner!.TypeParams)) + ")";
        if (implemented != null) return Method(implemented);
        var parts = new List<string>();
        if (m.MethodArgs != null && m.Open != null)
        {
            parts.Add(Strings.IsKeyword(m.Open.Name) ? "@" + m.Open.Name : m.Open.Name);
            parts.Add("<");
            for (int i = 0; i < m.MethodArgs.Count; i++)
            {
                if (i > 0) parts.Add(",");
                parts.Add(TypeText(m.MethodArgs[i], null, null));
            }
            parts.Add(">");
        }
        else parts.Add(Strings.IsKeyword(m.Name) ? "@" + m.Name : m.Name);
        string closed = Signature(m, null);
        parts.Add("(");
        parts.Add(m.MethodArgs == null && m.Open != null && m.Open.Owner != null ? Closed(closed, Signature(m.Open, m.Open.Owner.TypeParams)) : closed);
        parts.Add(")");
        return string.Join("", parts);
    }

    // The parameter types of a member of a closed type: the closed types, and the types as declared when they name a type parameter
    private static string Closed(string closed, string declared)
    {
        return declared == closed ? closed : closed + ":" + declared;
    }

    // The interface method that an instance method implements (from the interfaces of the declaring type)
    // closes: the type names the interface with type arguments, and the method found is the member of the generic interface
    private static Symbol? ImplementedInterfaceMethod(Symbol m, out bool closes)
    {
        closes = false;
        if (m.IsStatic || m.Owner == null || m.Owner.IsInterface) return null;
        var ifaces = new List<TypeSym>();
        CollectAllInterfaces(m.Owner, ifaces);
        // A member of a closed type implements what its member of the generic type implements: two members can have the same parameter types once closed
        if (m.Open != null && m.MethodArgs == null && m.Owner.Open != null)
        {
            var declared = ImplementedInterfaceMethod(m.Open, out bool ignored);
            if (declared == null || declared.Owner == null) return null;
            foreach (var iface in ifaces)
            {
                var decl = iface.Decl!;
                if (decl != declared.Owner && decl.Open != declared.Owner || declared.Slot >= decl.Members.Count) continue;
                var cand = decl.Members[declared.Slot];
                if (cand.Kind != SymKind.Method || cand.Name != m.Name || !SameSignature(m, cand, iface)) continue;
                closes = decl.TypeParams.Count > 0 && iface.Args != null && iface.Args.Count > 0;
                return cand;
            }
            return null;
        }
        foreach (var iface in ifaces)
        {
            var decl = iface.Decl!;
            foreach (var cand in decl.Members)
            {
                if (cand.Kind != SymKind.Method || cand.Name != m.Name || (cand.TypeParams != null) != (m.TypeParams != null)) continue;
                if (!SameSignature(m, cand, iface)) continue;
                closes = decl.TypeParams.Count > 0 && iface.Args != null && iface.Args.Count > 0;
                return cand;
            }
        }
        return null;
    }

    private static void CollectAllInterfaces(TypeDeclSym t, List<TypeSym> into)
    {
        foreach (var i in t.Interfaces)
        {
            if (i.Decl == null) continue;
            bool seen = false;
            foreach (var x in into)
            {
                if (x.Canon == i.Canon) seen = true;
            }
            if (seen) continue;
            into.Add(i);
            CollectAllInterfaces(i.Decl, into);
        }
    }

    private static bool SameSignature(Symbol impl, Symbol iface, TypeSym ifaceType)
    {
        if (impl.ParamCount != iface.ParamCount) return false;
        for (int i = 0; i < impl.ParamCount; i++)
        {
            var it = iface.Params![i].Type.Subst(ifaceType.Args, null);
            if (impl.Params![i].Type.Canon != it.Canon) return false;
        }
        return true;
    }

    // The text of the parameter types of a method or a constructor: `int,out string`. A type parameter of the method is its position (`!!0`),
    // and so is one of the type (ofType: their names, `!0`), so that the text does not depend on how they are named
    private static string Signature(Symbol m, List<string>? ofType)
    {
        var parts = new List<string>();
        if (m.Params != null)
        {
            for (int i = 0; i < m.Params.Count; i++)
            {
                if (i > 0) parts.Add(",");
                if (m.Params[i].IsOut) parts.Add("out ");
                parts.Add(TypeText(m.Params[i].Type, m.TypeParams, ofType));
            }
        }
        return string.Join("", parts);
    }

    /// <summary>
    /// member の text と closed な型の名前の中の型の text。2 つの型が同じ text を持つのは、C# がそれを同じ parameter の型とみなすときだけである。
    /// program が宣言する型はその path で、組み込みの型の名前で始まるものは `global::` を付ける。参照型の `?` は書かない (別の型にならない)。
    /// </summary>
    public static string TypeText(TypeSym t, List<string>? own, List<string>? ofType)
    {
        switch (t.Kind)
        {
            case TypeKind.Nullable:
                return TypeText(t.Elem, own, ofType) + "?";
            case TypeKind.Array: return TypeText(t.Elem, own, ofType) + "[]";
            case TypeKind.Tuple: return "(" + TypeTexts(t.Args!, own, ofType) + ")";
            case TypeKind.Delegate:
                if (t.Ret!.Kind == TypeKind.Void) return t.Args!.Count == 0 ? "Action" : "Action<" + TypeTexts(t.Args, own, ofType) + ">";
                return "Func<" + (t.Args!.Count == 0 ? "" : TypeTexts(t.Args, own, ofType) + ",") + TypeText(t.Ret, own, ofType) + ">";
            case TypeKind.KeyCollection: return "Dictionary<" + TypeTexts(t.Args!, own, ofType) + ">.Keys";
            case TypeKind.ValueCollection: return "Dictionary<" + TypeTexts(t.Args!, own, ofType) + ">.Values";
            case TypeKind.TypeParam:
                if (own != null)
                {
                    for (int i = 0; i < own.Count; i++)
                    {
                        if (own[i] == t.Name) return "!!" + i;
                    }
                }
                if (ofType != null)
                {
                    for (int i = 0; i < ofType.Count; i++)
                    {
                        if (ofType[i] == t.Name) return "!" + i;
                    }
                }
                return t.Name;
        }
        string name = t.Name;
        if (t.Decl != null)
        {
            name = Type(t.Decl);
            var top = t.Decl;
            while (top.Outer != null) top = top.Outer;
            if (top.Namespace == "" && IsBuiltinText(top.Open != null ? top.Open.Name : top.Name)) name = "global::" + name;
        }
        if (t.Args != null && t.Args.Count > 0) return name + "<" + TypeTexts(t.Args, own, ofType) + ">";
        return name;
    }

    private static string TypeTexts(List<TypeSym> types, List<string>? own, List<string>? ofType)
    {
        var parts = new List<string>();
        foreach (var a in types) parts.Add(TypeText(a, own, ofType));
        return string.Join(",", parts);
    }

    /// <summary>
    /// 型が宣言する constructor の text: `new` と parameter の型の text (`new(int,float)`)。member の text は C# の keyword を `@` 付きで書くので、
    /// `@new` という名前の method とは別の text である。型が宣言なしに持つ constructor と record の positional な constructor は、New と StructCtor である。
    /// </summary>
    public static string Ctor(Symbol ctor)
    {
        return "new(" + Signature(ctor, null) + ")";
    }

    // The name of an operator as C# names it in metadata (binary + - * / % and unary -), which C# does not let a method of the same parameters have. null otherwise
    private static string? BaseOperatorName(Symbol op)
    {
        int arity = op.ParamCount;
        if (arity == 2)
        {
            switch (op.Operator)
            {
                case "+": return "op_Addition";
                case "-": return "op_Subtraction";
                case "*": return "op_Multiply";
                case "/": return "op_Division";
                case "%": return "op_Modulus";
            }
        }
        if (arity == 1 && op.Operator == "-") return "op_UnaryNegation";
        return null;
    }

    /// <summary>
    /// 型が宣言する operator の text: metadata の名前と parameter の型の text (`op_Multiply(Vec,float)`)。その名前の無い operator には null。
    /// sym は型の member としての operator (closed な型なら閉じた parameter の型を持つ)。
    /// </summary>
    public static string? Operator(Symbol sym)
    {
        var mm = BaseOperatorName(sym);
        if (mm == null) return null;
        return mm + "(" + Signature(sym, null) + ")";
    }

    // ---- host: the wire names of --ref declarations (lub-gen maps the stubs with the same functions) ----

    /// <summary>--ref の member の host の名前: snake_case (BeginPass → begin_pass)。</summary>
    public static string HostMember(string name) => ToSnake(name);

    /// <summary>--ref の enum の member の host の名前: UPPER_SNAKE (Rgba8 → RGBA8)。</summary>
    public static string HostConst(string name) => ToSnake(name).ToUpper();

    /// <summary>--ref の型の path の 1 つの部分 (namespace か型) の host の名前: 小文字 (Gfx → gfx)。</summary>
    public static string HostPathSegment(string name) => name.ToLower();

    /// <summary>
    /// --ref の型の host の path: namespace と外側の型を host の規則で `.` でつなぐ (Lub.Gfx → lub.gfx)。
    /// enum は、それを含む型か namespace の下に平らに置く (global な enum は自分の名前)。
    /// </summary>
    public static string HostPath(TypeDeclSym t)
    {
        var parts = new List<string>();
        TypeDeclSym? cur = t;
        bool skipSelf = t.IsEnum && (t.Outer != null || t.Namespace != "");
        if (skipSelf) cur = t.Outer;
        while (cur != null)
        {
            parts.Insert(0, HostPathSegment(cur.Name));
            cur = cur.Outer;
        }
        if (t.Namespace != "")
        {
            var ns = t.Namespace.Split('.');
            for (int i = ns.Length - 1; i >= 0; i--) parts.Insert(0, HostPathSegment(ns[i]));
        }
        return string.Join(".", parts);
    }

    // A name with no lowercase letters (CLEAR / DEPTH24_STENCIL8) is treated as already all-uppercase snake_case and lowercased.
    // Otherwise, keep a leading _, insert _ before each uppercase letter from the second character on, and lowercase
    private static string ToSnake(string name)
    {
        var b = new Utf8Bytes(name);
        bool anyLower = false;
        for (int i = 0; i < b.Length; i++)
        {
            if (b[i] >= 'a' && b[i] <= 'z') anyLower = true;
        }
        if (!anyLower) return name.ToLower();
        var parts = new List<string>();
        int k = 0;
        while (k < b.Length && b[k] == '_')
        {
            parts.Add("_");
            k++;
        }
        bool first = true;
        int run = k;
        for (; k < b.Length; k++)
        {
            int c = b[k];
            if (c >= 'A' && c <= 'Z')
            {
                if (k > run) parts.Add(b.Slice(run, k - run).ToString());
                if (!first) parts.Add("_");
                parts.Add(b.Slice(k, 1).ToString().ToLower());
                run = k + 1;
            }
            first = false;
        }
        if (k > run) parts.Add(b.Slice(run, k - run).ToString());
        return string.Join("", parts);
    }

    // ---- C: an injective encoding of display texts ----

    // A display text has a path and, for a member that takes parameters, a parameter list at its end (`A.B_C.Add(int,List<Node>)`).
    // The path is written letters and digits as they are, `.` as `_`, and every other byte as `_` and a digit:
    // `_0` is `_`, `_2` to `_9` are `<` `>` `,` `[` `]` `?` `(` `)`, and `_1` and two hex digits is any other byte (a non-ASCII byte, `@`).
    // A part of a path is an identifier, which never starts with a digit, so a `_` followed by a digit is an escape and any other `_` is the separator.
    // The parameter list is written after `__` (a separator followed by an empty part, which no path has): letters and digits as they are, `.` as `_`,
    // and every other byte as `Z` and a letter (`Zc` is `,`, `Zu` is `_`, `Zh` and two hex digits is any other byte).
    // A name without `_` and non-ASCII bytes keeps the spelling C names had before the encoding was injective:
    // `Tcs_Lub_Gfx`, `tcs_m_Game_OnError__string`, `tcs_m_G_SetA__NodeZcNode`.

    /// <summary>display の text の C の識別子の部分。単射で、CDecode が display に戻す。</summary>
    public static string C(string display)
    {
        var u = new Utf8Bytes(display);
        int sig = SignatureStart(u);
        int end = sig < 0 ? u.Length : sig;
        var parts = new List<string>();
        int run = 0;
        for (int i = 0; i < end; i++)
        {
            int c = u[i];
            if (Strings.IsAsciiLetterOrDigit(c)) continue;
            if (i > run) parts.Add(u.Slice(run, i - run).ToString());
            parts.Add(PathEscape(c));
            run = i + 1;
        }
        if (parts.Count == 0 && sig < 0) return display;
        if (end > run) parts.Add(u.Slice(run, end - run).ToString());
        if (sig >= 0)
        {
            parts.Add("__");
            int i = u[sig] == '(' ? sig + 1 : sig;
            // The `)` that ends the parameter list is not written
            while (i < u.Length - 1)
            {
                int c = u[i];
                if (c == '[' && i + 1 < u.Length - 1 && u[i + 1] == ']')
                {
                    parts.Add("Za");
                    i += 2;
                    continue;
                }
                parts.Add(Strings.IsAsciiLetterOrDigit(c) && c != 'Z' ? u.Slice(i, 1).ToString() : SignatureEscape(c));
                i++;
            }
        }
        return string.Join("", parts);
    }

    // Where the parameter list of a member starts: the `(` outside type arguments of a text that ends with `)`,
    // or the `<` of the type arguments of a closed generic method in front of it (`Map<int>(List<int>)`). -1 for a text without one
    private static int SignatureStart(Utf8Bytes u)
    {
        if (u.Length == 0 || u[u.Length - 1] != ')') return -1;
        int depth = 0;
        for (int i = 0; i < u.Length; i++)
        {
            int c = u[i];
            if (c == '<') depth++;
            else if (c == '>') depth--;
            else if (c == '(' && depth == 0)
            {
                if (i == 0 || u[i - 1] != '>') return i;
                int open = i - 1;
                int d = 0;
                while (open > 0)
                {
                    if (u[open] == '>') d++;
                    else if (u[open] == '<') d--;
                    if (d == 0) break;
                    open--;
                }
                return open;
            }
        }
        return -1;
    }

    private static string PathEscape(int c)
    {
        switch (c)
        {
            case '.': return "_";
            case '_': return "_0";
            case '<': return "_2";
            case '>': return "_3";
            case ',': return "_4";
            case '[': return "_5";
            case ']': return "_6";
            case '?': return "_7";
            case '(': return "_8";
            case ')': return "_9";
        }
        return "_1" + HexByte(c);
    }

    private static string SignatureEscape(int c)
    {
        switch (c)
        {
            case '.': return "_";
            case '_': return "Zu";
            case 'Z': return "ZZ";
            case ',': return "Zc";
            case '<': return "Zl";
            case '>': return "Zg";
            case '?': return "Zq";
            case '(': return "Zp";
            case ')': return "Zr";
            case ' ': return "Zs";
            case '!': return "Zx";
            case ':': return "Zo";
        }
        return "Zh" + HexByte(c);
    }

    private const string HexDigits = "0123456789abcdef";

    private static string HexByte(int c)
    {
        var digits = new Utf8Bytes(HexDigits);
        return digits.Slice(c >> 4 & 15, 1).ToString() + digits.Slice(c & 15, 1).ToString();
    }

    /// <summary>C が作った識別子の部分を display の text に戻す。C が作らない text には null。</summary>
    public static string? CDecode(string encoded)
    {
        var u = new Utf8Bytes(encoded);
        var bytes = new List<int>();
        int i = 0;
        bool signature = false;
        while (i < u.Length && !signature)
        {
            int c = u[i];
            if (Strings.IsAsciiLetterOrDigit(c))
            {
                bytes.Add(c);
                i++;
                continue;
            }
            if (c != '_' || i + 1 == u.Length) return null;
            int next = u[i + 1];
            if (next >= '0' && next <= '9')
            {
                if (next == '1')
                {
                    if (i + 3 >= u.Length) return null;
                    int b = Hex(u[i + 2]) * 16 + Hex(u[i + 3]);
                    if (b < 0) return null;
                    bytes.Add(b);
                    i += 4;
                    continue;
                }
                bytes.Add(PathUnescape(next));
                i += 2;
                continue;
            }
            if (next == '_' && (i + 2 == u.Length || u[i + 2] < '0' || u[i + 2] > '9'))
            {
                signature = true;
                i += 2;
                continue;
            }
            bytes.Add('.');
            i++;
        }
        if (!signature) return Text(bytes);
        var sig = new List<int>();
        while (i < u.Length)
        {
            int c = u[i];
            if (c == '_')
            {
                sig.Add('.');
                i++;
                continue;
            }
            if (c != 'Z')
            {
                if (!Strings.IsAsciiLetterOrDigit(c)) return null;
                sig.Add(c);
                i++;
                continue;
            }
            if (i + 1 == u.Length) return null;
            int code = u[i + 1];
            i += 2;
            if (code == 'a')
            {
                sig.Add('[');
                sig.Add(']');
                continue;
            }
            if (code == 'h')
            {
                if (i + 1 >= u.Length) return null;
                int b = Hex(u[i]) * 16 + Hex(u[i + 1]);
                if (b < 0) return null;
                sig.Add(b);
                i += 2;
                continue;
            }
            int s = SignatureUnescape(code);
            if (s < 0) return null;
            sig.Add(s);
        }
        if (sig.Count == 0 || sig[0] != '<') bytes.Add('(');
        foreach (var b in sig) bytes.Add(b);
        bytes.Add(')');
        return Text(bytes);
    }

    private static int PathUnescape(int digit)
    {
        switch (digit)
        {
            case '0': return '_';
            case '2': return '<';
            case '3': return '>';
            case '4': return ',';
            case '5': return '[';
            case '6': return ']';
            case '7': return '?';
            case '8': return '(';
        }
        return ')';
    }

    private static int SignatureUnescape(int code)
    {
        switch (code)
        {
            case 'Z': return 'Z';
            case 'u': return '_';
            case 'c': return ',';
            case 'l': return '<';
            case 'g': return '>';
            case 'q': return '?';
            case 'p': return '(';
            case 'r': return ')';
            case 's': return ' ';
            case 'x': return '!';
            case 'o': return ':';
        }
        return -1;
    }

    private static int Hex(int c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        return -100;
    }

    // The text of UTF-8 bytes
    private static string Text(List<int> bytes)
    {
        var parts = new List<string>();
        int i = 0;
        while (i < bytes.Count)
        {
            int b = bytes[i];
            int n = b < 0x80 ? 1 : b >= 0xf0 ? 4 : b >= 0xe0 ? 3 : 2;
            int cp = n == 1 ? b : n == 2 ? b & 31 : n == 3 ? b & 15 : b & 7;
            for (int k = 1; k < n && i + k < bytes.Count; k++) cp = cp << 6 | bytes[i + k] & 63;
            parts.Add(char.ConvertFromUtf32(cp));
            i += n;
        }
        return string.Join("", parts);
    }

    // ---- C: the symbols of entities. Each kind has its own prefix, and no prefix is the start of another one or of a name of the runtime ----

    /// <summary>型の C の型名。</summary>
    public static string CType(string type) => "Tcs_" + C(type);

    /// <summary>struct の値の Nullable の C の型名。</summary>
    public static string COptional(string type) => "TcsOpt_S_" + C(type);

    /// <summary>field の C の名前 (その型の struct の中)。</summary>
    public static string CField(string name) => "f_" + C(name);

    public static string CStaticField(string type, string name) => "tcs_s_" + C(type + "." + name);

    public static string CStaticPlace(string type, string name) => "tcs_sp_" + C(type + "." + name);

    /// <summary>型 type の member (その型の中の text) の C の関数名。</summary>
    public static string CMethod(string type, string member) => "tcs_m_" + C(type + "." + member);

    /// <summary>host が呼ぶ入口の C の関数名 (`tcs_entry_Game_OnFrame`)。</summary>
    public static string CEntry(string type, string member) => "tcs_entry_" + C(type + "." + member);

    public static string CThunk(string type, string member) => "tcs_thunk_" + C(type + "." + member);

    public static string CDispatch(string type, string member) => "tcs_dispatch_" + C(type + "." + member);

    public static string CStaticInit(string type) => "tcs_sinit_" + C(type);

    public static string CInterfaceCheck(string type) => "tcs_is_" + C(type);

    public static string CNew(string type) => "tcs_new_" + C(type);

    public static string CTypeId(string type) => "TCS_TYPE_" + C(type);

    public static string CTypeIdMax(string type) => "TCS_TYPEMAX_" + C(type);

    /// <summary>The index of the entry of an enum in the C output's table of type descriptors (a macro).</summary>
    public static string CEnumEntry(string type) => "TCS_ENUMENTRY_" + C(type);

    /// <summary>The runtime type id of a structural type (a container, an array, a function type) of the C output, by the key of the type (a macro). Not an
    /// entity's name, so its prefix is not one of CPrefixes, and no entity's name has it.</summary>
    public static string CStructuralTypeId(string key) => "TCS_STYPE_" + C(key);

    public static string CInit(string type) => "tcs_init_" + C(type);

    public static string CStructCtor(string type) => "tcs_ctor_S_" + C(type);

    public static string CClassLayout(string type) => "tcs_layout_C_" + C(type);

    public static string CStructLayout(string type) => "tcs_layout_S_" + C(type);

    public static string CNullableLayout(string type) => "tcs_layout_N_" + C(type);

    // The offsets of the references in a layout
    public static string CClassOffsets(string type) => "tcs_offsets_C_" + C(type);

    public static string CStructOffsets(string type) => "tcs_offsets_S_" + C(type);

    public static string CNullableOffsets(string type) => "tcs_offsets_N_" + C(type);

    /// <summary>List の並べ替えが要素を比べる C の関数名。比べ方 (mode) と要素の型 (CType.Key) の関数である。</summary>
    public static string CComparator(string mode, string elementKey) => "tcs_cmp_" + C(mode + ":" + elementKey);

    /// <summary>host の関数 (wire name `lub.gfx.draw_rect`) の C の関数名。host が実装する名前で、wire name の `.` を `_` にする。</summary>
    public static string CHost(string wire) => "tcs_host_" + wire.Replace(".", "_");

    // The prefix of each kind of entity symbol, for CDecodeSymbol
    private static readonly string[] SymbolPrefixes = ("Tcs_ TcsOpt_S_ tcs_s_ tcs_sp_ tcs_m_ tcs_entry_ tcs_thunk_ tcs_dispatch_ tcs_sinit_ tcs_is_ tcs_new_ "
        + "TCS_TYPE_ TCS_TYPEMAX_ TCS_ENUMENTRY_ tcs_init_ tcs_eq_C_ tcs_ctor_S_ tcs_eq_S_ tcs_layout_C_ tcs_layout_S_ tcs_layout_N_ tcs_offsets_C_ tcs_offsets_S_ tcs_offsets_N_").Split(' ');

    /// <summary>entity の C の名前の prefix (Tcs_、tcs_m_、...) をすべて返す。</summary>
    public static string[] CPrefixes() => SymbolPrefixes;
}
