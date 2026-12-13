using System.Collections.Generic;

namespace Tcs;

// What a check found: a diagnostic, or what is decided when binding ends (a call, the declaration of a local that holds a double). File and Pos are where it is written
sealed class Finding
{
    public Diagnostic? Diag;
    // A call that is looked at again when binding ends: the method it chose, and for each out argument the local it names (null for any other argument)
    public Node? Call;
    public Symbol? Method;
    public List<LocalSym?>? Outs;
    public Node? Local;
    public SourceFile File;
    public int Pos;

    public Finding(Diagnostic? diag, Node? call, Node? local, SourceFile file, int pos)
    {
        Diag = diag;
        Call = call;
        Local = local;
        File = file;
        Pos = pos;
    }
}

// What the subset leaves out. The binder looks at a construct for it where it binds it, from what it just decided about it (its type, its symbol, its operands).
// The facts about types are in Subset.cs. What it finds is added to the diagnostics when binding ends (Program). What depends on the rest of the program is decided then:
// an `out` argument (a lambda further on may capture the local), a string.CompareOrdinal call (the comparison it is an operand of is bound after it),
// a local that holds a double (reported once on a line), and a reference to a Main that collects.
public sealed class SubsetChecks
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    private readonly List<Finding> _found = new List<Finding>();
    // Program is adding the findings to the diagnostics: what is decided then is reported there
    private bool _deciding;
    // References to methods named Main (the method and where it is named), and the methods whose body calls GC.Collect()
    private readonly List<Symbol> _mainRefs = new List<Symbol>();
    private readonly List<Node> _mainRefsAt = new List<Node>();
    private readonly List<Symbol> _collecting = new List<Symbol>();
    // string.CompareOrdinal calls that are operands of a comparison with 0
    private readonly List<Node> _comparedWithZero = new List<Node>();
    // Locals that hold a double: each is looked at once, where it is declared
    private readonly HashSet<LocalSym> _doubleLocals = new HashSet<LocalSym>();

    public SubsetChecks(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    // The checks are for user sources: --ref declarations and the libraries shipped with tcs are not checked
    public bool Checking(Node at) => _b.Quiet == 0 && !at.File.IsRef && !at.File.IsLibrary;

    /// <summary>今までに見つけたものの数。式を bind する前に取り、式について見つけたものを、その部分について見つけたものの前に置くのに使う。</summary>
    public int Mark() => _found.Count;

    public int MainMark() => _mainRefs.Count;

    /// <summary>bind し直す引数について見つけたものを捨てる。</summary>
    public void Truncate(int found, int main)
    {
        while (_found.Count > found) _found.RemoveAt(_found.Count - 1);
        while (_mainRefs.Count > main)
        {
            _mainRefs.RemoveAt(_mainRefs.Count - 1);
            _mainRefsAt.RemoveAt(_mainRefsAt.Count - 1);
        }
    }

    private void Found(Diagnostic d)
    {
        if (_deciding) _c.Diags.Add(d);
        else _found.Add(new Finding(d, null, null, d.File!, d.Pos));
    }

    private void Report(Refusal r, Node at) => Found(Diagnostic.Of(r, at.File, at.Pos));

    private static Node Unwrap(Node e)
    {
        while (e.Kind == NodeKind.Paren && e.A != null) e = e.A;
        return e;
    }

    // ---- Types ----

    /// <summary>bind した式 e (型 type、名前が指す local は local)。型が double を持てば見つける。</summary>
    public void Bound(Node e, TypeSym type, LocalSym? local)
    {
        Double(e, type, local, null);
    }

    public void DoubleType(Node at, TypeSym type) => Double(at, type, null, null);

    /// <summary>method group の名前 at に書いた型引数。</summary>
    public void TypeArguments(Node at, List<TypeSym>? typeArgs) => Double(at, null, null, typeArgs);

    // A type that is written is reported where it is written (the Declarer); here, a type the binder gave: a type that holds a double but is not double itself
    private void Double(Node n, TypeSym? type, LocalSym? local, List<TypeSym>? typeArgs)
    {
        // A local that holds a double is reported where it is declared (DoubleLocal)
        if (local != null && !local.IsParam && Subset.HoldsDouble(local.Type)) return;
        bool held = type != null && type.Kind != TypeKind.Double && Subset.HoldsDouble(type);
        if (typeArgs != null)
        {
            foreach (var a in typeArgs)
            {
                if (Subset.HoldsDouble(a)) held = true;
            }
        }
        if (held) Report(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), n);
    }

    // A local that holds a double, where it is declared. Whether its line already has the report of a double type (the declaration with its type written)
    // is known when binding ends
    public void DoubleLocal(LocalSym l, Node at)
    {
        if (l.IsParam || !Subset.HoldsDouble(l.Type) || !_doubleLocals.Add(l)) return;
        _found.Add(new Finding(null, null, at, at.File, at.Pos));
    }

    // Whether the line of n has the report of a double type written there: one of the first written diagnostics (those of declaring and binding, before the findings)
    private bool DoubleReportedOnLineOf(Node n, int written)
    {
        int line = n.File.LineOf(n.Pos);
        for (int i = 0; i < written; i++)
        {
            var d = _c.Diags.Items[i];
            if (d.File == n.File && d.Line == line && d.Message.StartsWith("unsupported syntax: DoubleType")) return true;
        }
        return false;
    }

    /// <summary>名前 at が、Main という名前の method s を指す。</summary>
    public void MainReference(Symbol s, Node at)
    {
        if (s.Kind != SymKind.Method || s.Builtin != "" || s.Name != "Main") return;
        _mainRefs.Add(s);
        _mainRefsAt.Add(at);
    }

    // ---- Checks: operators ----

    public void Binary(Node n, Operand x, Operand y, Operand a, Operand b, TypeSym type, Symbol? sym)
    {
        string op = n.Text;
        if (op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=")
        {
            var l = Unwrap(n.A!);
            var r = Unwrap(n.B!);
            if (l.Kind == NodeKind.Call && IsZero(b)) _comparedWithZero.Add(l);
            if (r.Kind == NodeKind.Call && IsZero(a)) _comparedWithZero.Add(r);
        }
        if (_b.CheckedOps && IsCheckedArithmetic(op, type, sym)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (op == "+" && type.Kind == TypeKind.String)
        {
            TextOperand(n.A!, x.Type, !TypeSym.Same(x.Type, a.Type) && Subset.IsReferenceTarget(a.Type));
            TextOperand(n.B!, y.Type, !TypeSym.Same(y.Type, b.Type) && Subset.IsReferenceTarget(b.Type));
        }
        Equality(n, x, y, a, b);
        // uint has the same representation as i32, so an operation whose result can leave 0 to 2^31-1 gives a different value from .NET
        if ((op == "+" || op == "-" || op == "*" || op == "<<") && Subset.IsUInt(type)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, type, null, null);
    }

    private static bool IsZero(Operand e)
    {
        return e.Const != null && e.Const.Kind == ConstKind.Int && e.Const.I == 0;
    }

    // checked detects overflow only for i32 + - * / % and unary - (other checked operations are left out)
    private static bool IsCheckedArithmetic(string op, TypeSym type, Symbol? sym)
    {
        if (op != "+" && op != "-" && op != "*" && op != "/" && op != "%") return false;
        if (sym != null && sym.Builtin == "" && sym.Kind == SymKind.Method) return false;
        if (!IlTypes.IsIntegral(type)) return false;
        return type.Kind != TypeKind.Int;
    }

    // == / != on delegates (except comparison with null), and comparison of Utf8Bytes with null (Utf8Bytes is a struct)
    private void Equality(Node bin, Operand x, Operand y, Operand a, Operand b)
    {
        if (bin.Text != "==" && bin.Text != "!=") return;
        var l = Unwrap(bin.A!);
        var r = Unwrap(bin.B!);
        bool lNull = l.Kind == NodeKind.NullLit || l.Kind == NodeKind.DefaultLit && l.A == null;
        bool rNull = r.Kind == NodeKind.NullLit || r.Kind == NodeKind.DefaultLit && r.A == null;
        bool function = a.Type.Kind == TypeKind.Delegate || x.Type.Kind == TypeKind.Delegate || b.Type.Kind == TypeKind.Delegate || y.Type.Kind == TypeKind.Delegate;
        if (function && !lNull && !rNull) Report(Refusal.Syntax("DelegateEquality", Reason.Runtime), bin);
        if ((lNull && y.Type.Kind == TypeKind.Utf8Bytes) || (rNull && x.Type.Kind == TypeKind.Utf8Bytes))
            Found(new Diagnostic("CS0019", "Operator '" + bin.Text + "' cannot be applied to operands of type 'Utf8Bytes' and '<null>'", bin.File, bin.Pos, true));
    }

    public void Unary(Node n, TypeSym type, Symbol? sym)
    {
        if (n.Text == "~" && Subset.IsUInt(type)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        if (_b.CheckedOps && n.Text == "-" && type.Kind != TypeKind.Int && IlTypes.IsIntegral(type) && sym == null) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        Double(n, type, null, null);
    }

    /// <summary>`++` と `--`。target は代入先の型。</summary>
    public void Step(Node n, TypeSym target)
    {
        if (_b.CheckedOps && IlTypes.IsIntegral(target)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        // ++ / -- and compound assignment on byte do not wrap to 0..255
        if (Subset.IsByte(target)) Report(Refusal.Syntax("ByteNarrowing", Reason.Runtime), n);
        if (Subset.IsUInt(target)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, target, null, null);
    }

    /// <summary>代入。target は代入先の型、indexed は代入先が要素のときの collection の型、written は代入する値の変換前の型、type は式の型。</summary>
    public void Assign(Node n, TypeSym target, TypeSym? indexed, TypeSym? written, TypeSym type)
    {
        if (n.Text == "=" && n.A != null && n.A.Kind == NodeKind.Index && n.B != null && indexed != null && NilLiteralOrDefault(n.B, written))
        {
            if (indexed.Kind == TypeKind.Dict) CollectionNull(DictMessage, n);
            else if (indexed.Kind == TypeKind.Array) CollectionNull(indexed.Display() + " cannot store null elements", n);
        }
        if (_b.CheckedOps && n.Text != "=" && n.Text != "??=" && IlTypes.IsIntegral(target) && n.Text != "&=" && n.Text != "|=" && n.Text != "^=") Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (n.Text != "=" && n.Text != "??=" && Subset.IsByte(target)) Report(Refusal.Syntax("ByteNarrowing", Reason.Runtime), n);
        if ((n.Text == "+=" || n.Text == "-=" || n.Text == "*=" || n.Text == "<<=") && Subset.IsUInt(target)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, type, null, null);
    }

    // A uint constant of 2^31 or more does not fit in i32. The operand of a cast to int or to an enum is taken as two's-complement bits (the cast withdraws the report),
    // and so are the values of the members of an enum
    public void IntLiteral(Node n, TypeSym type, ConstValue c, bool exactMin)
    {
        if (Subset.IsUInt(type) && c.I < 0 && !exactMin && !(_b.Type != null && _b.Type.Decl.Value == DeclKinds.Enum))
            Report(Refusal.Syntax("UIntRange", Reason.Runtime), n);
    }

    public void WithdrawUIntRange(int mark)
    {
        for (int i = _found.Count - 1; i >= mark; i--)
        {
            var d = _found[i].Diag;
            if (d != null && d.Message == "unsupported syntax: UIntRange") _found.RemoveAt(i);
        }
    }

    // ---- Checks: conversions ----

    /// <summary>cast。src は operand の変換前の型、implicitly は cast が暗黙の変換でもあるとき。</summary>
    public void Cast(Node n, TypeSym src, TypeSym to, bool implicitly)
    {
        CastOnly(n, src, to, implicitly);
        Double(n, to, null, null);
    }

    public void CastOnly(Node n, TypeSym src, TypeSym to, bool implicitly)
    {
        if (_b.CheckedOps && Subset.IsCheckedConversion(src, to)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (!implicitly && Subset.IsBoxedStruct(src) && Subset.IsReferenceTarget(to)) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), n);
        CheckGenericTypeTest(src, to, n, "UnverifiableCast");
        CheckRefTypeTest(src, to, n, true);
    }

    /// <summary>binder が作った暗黙の変換。at は型 from から型 to へ変換する式。</summary>
    public void Converted(Node at, TypeSym from, TypeSym to, bool text) => Conversion(at, from, to, text);

    // An implicit conversion the binder made. One that puts a struct into object / interface is left out (except, for a struct that overrides ToString, where the value is written as text),
    // and so is one that puts a value type other than int / float / bool (char, byte, enum, etc.) into object (except where the value is written as text)
    private void Conversion(Node at, TypeSym src, TypeSym to, bool text)
    {
        Double(at, to, null, null);
        if (!Subset.IsReferenceTarget(to)) return;
        if (Subset.IsBoxedStruct(src))
        {
            if (!(!IlTypes.IsNullableValueType(src) && IlTypes.HasToStringOverride(src) && text)) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), at);
            return;
        }
        var u = IlTypes.UnwrapNullable(src);
        if (!u.IsValueType || u.Kind == TypeKind.Int || u.Kind == TypeKind.Float || u.Kind == TypeKind.Bool) return;
        if (text) return;
        Report(Refusal.Syntax("ValueBoxing(" + u.FullDisplay() + ")", Reason.Runtime), at);
    }

    // A value written as text (an operand of string + and an argument of Console.WriteLine): a struct without ToString is boxing, and a type that has no text is left out.
    // t is the type of the value as written, and boxed says it was converted to object or an interface
    private void TextOperand(Node e, TypeSym t, bool boxed)
    {
        var x = Unwrap(e);
        var u = IlTypes.UnwrapNullable(t);
        // The text of a KeyValuePair (C# writes [key, value]) is not implemented
        if (u.Kind == TypeKind.KeyValuePair)
        {
            Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
            return;
        }
        if (Subset.IsBoxedStruct(t) && (IlTypes.IsNullableValueType(t) || !IlTypes.HasToStringOverride(u)))
        {
            if (!boxed) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), x);
            return;
        }
        // Rune is only written as the value itself (Rune? is excluded)
        if (u.Kind == TypeKind.Rune && IlTypes.IsNullableValueType(t)) Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
        // Types that have no text (class / interface without ToString, collections, delegates)
        if ((u.Kind == TypeKind.Class || u.Kind == TypeKind.Interface) && u.Decl != null && !IlTypes.HasToStringOverride(u)) Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
        if (u.Kind == TypeKind.List || u.Kind == TypeKind.Dict || u.Kind == TypeKind.Array || u.Kind == TypeKind.HashSet || u.Kind == TypeKind.Queue || u.Kind == TypeKind.Delegate)
            Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
    }

    // ---- Checks: type tests ----

    public void As(Node n, TypeSym src, TypeSym to)
    {
        CheckInterfaceTypeTest(src, to, n);
        CheckGenericTypeTest(src, to, n, "UnverifiableTypeTest");
        CheckRefTypeTest(src, to, n, false);
        Double(n, to, null, null);
    }

    public void Is(Node n, Pat p, TypeSym input)
    {
        if (Checking(p.Syntax)) Pattern(p, input);
        Double(n, TypeSym.BoolType, null, null);
    }

    public void Switch(Node n, List<Pat> arms, TypeSym input, TypeSym type)
    {
        foreach (var p in arms)
        {
            if (Checking(p.Syntax)) Pattern(p, input);
        }
        Double(n, type, null, null);
    }

    /// <summary>is、case、switch 式の arm の pattern p。input は入力の型。</summary>
    public void Pattern(Pat p, TypeSym? input)
    {
        PatternTypes(p);
        TypeTestPattern(p, input);
        BoxedValuePattern(p, input, null);
    }

    // Every pattern has the type of its input
    private void PatternTypes(Pat? p)
    {
        if (p == null) return;
        Double(p.Syntax, p.Type, p.Local, null);
        switch (p.Kind)
        {
            case NodeKind.PatNot:
                PatternTypes(p.A);
                return;
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                PatternTypes(p.A);
                PatternTypes(p.B);
                return;
            case NodeKind.PatProp:
                if (p.Members != null)
                {
                    foreach (var sub in p.Members)
                    {
                        Double(sub.Syntax, sub.Type, null, null);
                        PatternTypes(sub.Pattern);
                    }
                }
                return;
        }
    }

    private void TypeTestPattern(Pat? p, TypeSym? input)
    {
        if (p == null) return;
        switch (p.Kind)
        {
            case NodeKind.PatType:
            case NodeKind.PatDecl:
                CheckInterfaceTypeTest(input, p.Type, p.Syntax);
                CheckGenericTypeTest(input, p.Type, p.Syntax, "UnverifiableTypeTest");
                CheckRefTypeTest(input, p.Type, p.Syntax, false);
                return;
            case NodeKind.PatProp:
                if (p.Typed)
                {
                    CheckInterfaceTypeTest(input, p.Type, p.Syntax);
                    CheckGenericTypeTest(input, p.Type, p.Syntax, "UnverifiableTypeTest");
                    CheckRefTypeTest(input, p.Type, p.Syntax, false);
                }
                if (p.Members != null)
                {
                    foreach (var sub in p.Members) TypeTestPattern(sub.Pattern, sub.Type);
                }
                return;
            case NodeKind.PatAnd:
            case NodeKind.PatOr:
                TypeTestPattern(p.A, input);
                TypeTestPattern(p.B, input);
                return;
            case NodeKind.PatNot:
                TypeTestPattern(p.A, input);
                return;
        }
    }

    // Type tests on numbers (int / float) stored in object, and forms that read number and bool values stored in object with a pattern (`o is int`, `o is int x`, `o is 5`,
    // `b is bool z`, `b is true`, `o is bool and true`). IL does not distinguish int and float in object (both are number), the C backend does not support them,
    // and the VM cannot extract the value. Extract the value with a cast (`(int)o`). `o is bool` and string patterns are not covered.
    // boxed is that type, on the right side of an `and` after the left side has confirmed that the object value is a bool
    private void BoxedValuePattern(Pat? p, TypeSym? input, TypeSym? boxed)
    {
        if (p == null || input == null) return;
        bool fromObject = input.Kind == TypeKind.Object;
        var at = p.Syntax;
        switch (p.Kind)
        {
            case NodeKind.PatType:
                if (fromObject && IsNumberType(p.Type)) Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case NodeKind.PatDecl:
                if (fromObject && (IsNumberType(p.Type) || IsBoolType(p.Type))) Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                else if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case NodeKind.PatProp:
                if (fromObject && (IsNumberType(p.Type) || (IsBoolType(p.Type) && (at.Text != "" || (at.List != null && at.List.Count > 0)))))
                    Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case NodeKind.PatConst:
                {
                    var vt = p.Value.IsBound ? p.Value.Type : null;
                    if (fromObject && (IsNumberType(vt) || IsBoolType(vt))) Report(Refusal.Syntax("BoxedValuePattern(" + vt!.FullDisplay() + ")", Reason.Runtime), at);
                    else if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                    return;
                }
            case NodeKind.PatVar:
            case NodeKind.PatRel:
                if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case NodeKind.PatAnd:
                {
                    BoxedValuePattern(p.A, input, boxed);
                    bool typeTest = p.A != null && (p.A.Kind == NodeKind.PatType || p.A.Kind == NodeKind.PatDecl);
                    // Type tests on numbers were already reported on the left. For bool, it is reported when the right pattern reads the value
                    var narrowed = boxed;
                    if (narrowed == null && fromObject && typeTest && IsBoolType(p.A!.Type)) narrowed = p.A.Type;
                    BoxedValuePattern(p.B, typeTest ? p.A!.Type : input, narrowed);
                    return;
                }
            case NodeKind.PatOr:
                BoxedValuePattern(p.A, input, boxed);
                BoxedValuePattern(p.B, input, boxed);
                return;
            case NodeKind.PatNot:
                BoxedValuePattern(p.A, input, boxed);
                return;
        }
    }

    private static bool IsNumberType(TypeSym? t) => t != null && t.IsNumeric;

    private static bool IsBoolType(TypeSym? t) => t != null && t.Kind == TypeKind.Bool;

    // An interface check on a class is decided by its implementation list. Interfaces not in the list (host, generic) and inputs without a list (not reference types) are left out
    private void CheckInterfaceTypeTest(TypeSym? input, TypeSym? type, Node at)
    {
        if (type == null || type.Kind != TypeKind.Interface) return;
        bool refInput = input != null && (input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Object || input.Kind == TypeKind.String
            || input.Kind == TypeKind.TypeParam && IsClassConstrained(input));
        bool generic = type.Decl != null && type.Decl.TypeParams.Count > 0;
        // Non-generic --ref interfaces have a separate name (tcs check and tcs c reject them, and the tcs VM decides by the type table; object-model §10.6)
        if (refInput && !generic && type.Decl != null && type.Decl.IsRef) Report(Refusal.Syntax("RefInterfaceTypeTest(" + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), at);
        else if (!refInput || generic || type.Decl == null) Report(Refusal.Syntax("InterfaceTypeTest", Reason.Runtime), at);
    }

    // Type tests and casts to non-generic --ref classes (and interfaces for casts). tcs check and tcs c reject them, and the tcs VM decides by the type table.
    // Only when the value is inspected at run time (a reference-type or type-argument input with no implicit conversion)
    private void CheckRefTypeTest(TypeSym? input, TypeSym? type, Node at, bool cast)
    {
        if (input == null || type == null || type.Decl == null || !type.Decl.IsRef || type.Decl.TypeParams.Count > 0) return;
        if (type.Kind != TypeKind.Class && !(cast && type.Kind == TypeKind.Interface)) return;
        bool runtime = input.Kind == TypeKind.Object || input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface
            || input.Kind == TypeKind.String || input.Kind == TypeKind.TypeParam;
        if (!runtime || Subset.ImplicitReference(input, type)) return;
        Report(Refusal.Syntax((cast ? "RefCast(" : "RefTypeTest(") + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), at);
    }

    // Whether the type argument is constrained to reference types (`where T : class`), read off the declaration of the member or type being bound
    private bool IsClassConstrained(TypeSym tp)
    {
        Node? holder = _b.Type != null ? _b.Type.Decl : null;
        if (tp.IsMethodParam) holder = _b.Member != null && _b.Member.Decl != null && _b.Member.Decl.Kind == NodeKind.Method ? _b.Member.Decl : null;
        if (holder == null || holder.List2 == null || tp.Index >= holder.List2.Count) return false;
        return (holder.List2[tp.Index].Value & 1) != 0;
    }

    // Type checks / casts to generic classes are left out.
    // Only when the value is inspected at run time (a reference-type or type-argument input with no implicit conversion)
    private void CheckGenericTypeTest(TypeSym? input, TypeSym? type, Node at, string name)
    {
        if (type == null || type.Kind != TypeKind.Class || type.Decl == null) return;
        if (type.Args == null || type.Args.Count == 0) return;
        if (input == null) return;
        bool runtime = input.Kind == TypeKind.TypeParam || input.Kind == TypeKind.Object || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Class;
        if (!runtime || TypeSym.Same(input, type)) return;
        if (input.Decl != null && type.Decl != null && input.Decl != type.Decl)
        {
            TypeDeclSym? cur = input.Decl;
            while (cur != null)
            {
                if (cur == type.Decl) return;
                cur = cur.BaseClass;
            }
        }
        // Generic --ref types have no runtime type representation
        if (name == "UnverifiableTypeTest" && type.Decl != null && type.Decl.IsRef) Report(Refusal.Syntax("TypeTestWithoutRuntimeType", Reason.Runtime), at);
        else Report(Refusal.Syntax(name + "(" + type.FullDisplay() + ")", Reason.Runtime), at);
    }

    // ---- Checks: creation ----

    private const string DictMessage = "Dictionary<K,V> cannot store null values";

    /// <summary>`new`。created は作る型、typeArgs は選んだ constructor の型引数、items は bind した initializer。</summary>
    public void New(Node n, TypeSym created, List<TypeSym>? typeArgs, List<InitItem>? items)
    {
        if (created.Decl != null && created.Args != null)
        {
            var constraints = created.Decl.TypeParamConstraints;
            for (int i = 0; i < created.Args.Count && i < constraints.Count; i++)
            {
                if (Subset.IsStructForInterface(created.Args[i], constraints[i])) Report(Refusal.Syntax("StructInterfaceConstraint(" + created.Args[i].FullDisplay() + ")", Reason.Runtime), n);
            }
        }
        // Warns about null Dictionary values (TCS1003)
        if (created.Kind == TypeKind.Dict && n.B != null && n.B.List != null)
        {
            foreach (var item in n.B.List)
            {
                Node? value = null;
                if (item.Kind == NodeKind.ArrayInit && item.List != null && item.List.Count == 2) value = item.List[1];
                else if (item.Kind == NodeKind.IndexInit) value = item.B;
                if (value != null && NilLiteralOrDefault(value, created.Arg(1)))
                {
                    CollectionNull(DictMessage, n);
                    break;
                }
            }
        }
        Double(n, created, null, typeArgs);
    }

    /// <summary>配列の `new`。type は配列の型、length は長さが定数のときの値。null の要素と、default が null の要素の配列を長さで作る形を警告する (TCS1003)。</summary>
    public void NewArray(Node n, TypeSym type, ConstValue? length)
    {
        if (type.Kind == TypeKind.Array)
        {
            if (n.C != null)
            {
                if (HasNilElement(n.C, type.Elem)) CollectionNull(type.Display() + " cannot store null elements", n);
            }
            else if (!(n.B == null || length != null && length.Kind == ConstKind.Int && length.I == 0) && Subset.CanDefaultToNil(type.Elem))
                CollectionNull(type.Display() + " created by size would start with null elements, which an array cannot store", n);
        }
        Double(n, type, null, null);
    }

    private void CollectionNull(string message, Node at)
    {
        Found(new Diagnostic("TCS1003", "unsupported collection null: " + message, at.File, at.Pos, false));
    }

    private bool HasNilElement(Node init, TypeSym elem)
    {
        if (init.List == null) return false;
        foreach (var e in init.List)
        {
            if (NilLiteralOrDefault(e, elem)) return true;
        }
        return false;
    }

    // null, or the default of a type that becomes nil (judged by the type before conversion; default(int) is not null even when converted to int? / object).
    // type is the type the expression has for a `default` that takes its type from where it is written
    private bool NilLiteralOrDefault(Node e, TypeSym? type)
    {
        e = Unwrap(e);
        while (e.Kind == NodeKind.Cast && e.B != null)
        {
            type = WrittenType(e.A!);
            e = Unwrap(e.B);
        }
        if (e.Kind == NodeKind.NullLit) return true;
        if (e.Kind != NodeKind.DefaultLit) return false;
        if (e.A != null) type = WrittenType(e.A);
        return type != null && Subset.CanDefaultToNil(type);
    }

    // The type a type syntax names (what it reports was reported where the expression was bound)
    private TypeSym WrittenType(Node syntax)
    {
        int save = _c.Diags.Items.Count;
        var t = _b.D.ResolveType(syntax, _b.Scope!);
        _c.Diags.Truncate(save);
        return t;
    }

    // ---- Checks: calls ----

    /// <summary>呼び出し。m は選んだ method (無ければ null)、args は引数、recvType は receiver の型、type は式の型。</summary>
    public void Call(Node call, Symbol? m, ArgList? args, TypeSym? recvType, TypeSym type)
    {
        if (m != null && args != null) Method(call, m, args, recvType);
        Double(call, type, null, args != null ? args.TypeArgs : null);
        if (m != null) MainReference(m, call);
    }

    // A call, after overload resolution chose its method and converted its arguments
    private void Method(Node call, Symbol m, ArgList args, TypeSym? recvType)
    {
        int shift = args.Recv != null ? 1 : 0;
        if (m.Name == "Add" && m.BuiltinOwner == "Dictionary" && call.Count >= 2 && call.Item(1).A != null && NilLiteralOrDefault(call.Item(1).A!, args.Ops[1 + shift].Type))
            CollectionNull(DictMessage, call);
        // GC.Collect() is written in the body of a static Main or in top-level statements, outside lambdas:
        // the only place where every reference the running code holds is a local of one known function (il-spec §13).
        // Runtime, C output only: the collection of the C output knows only those locals. The VM saves its frames, whose registers are roots
        if (m.Builtin == "GC.Collect")
        {
            var method = _b.Member != null && _b.Member.Decl != null && _b.Member.Decl.Kind == NodeKind.Method ? _b.Member : null;
            bool topLevel = method == null && _b.Type == null;
            bool main = method != null && method.Decl!.Text == "Main" && method.Decl.Has(Mods.Static);
            if (_b.Lambda != null || !(topLevel || main)) Report(Refusal.Syntax("GcCollectOutsideMain", Reason.Runtime, Outputs.C), call);
            else if (method != null && !_collecting.Contains(method)) _collecting.Add(method);
        }
        bool later = m.Builtin == "String.CompareOrdinal";
        bool user = m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef && call.List != null;
        if (user)
        {
            foreach (var a in call.List!)
            {
                if (a.Has(Mods.Out) && a.A != null) later = true;
            }
        }
        if (later)
        {
            var f = new Finding(null, call, null, call.File, call.Pos);
            f.Method = m;
            if (user)
            {
                // The local each out argument names is looked at when binding ends: a lambda further on may capture it
                f.Outs = new List<LocalSym?>();
                for (int i = 0; i < call.List!.Count; i++)
                {
                    var op = args.Ops[i + shift];
                    f.Outs.Add(call.List[i].Has(Mods.Out) && op.IsBound && op.E is BoundLocal named ? named.Local : null);
                }
            }
            _found.Add(f);
        }
        // `?.ToString()` on Rune? is outside the subset
        if (m.Builtin == "Rune.ToString" && call.A != null && call.A.Kind == NodeKind.Member && call.A.Value == 1) Report(Refusal.Syntax("UnsupportedToString(System.Text.Rune)", Reason.Semantic), call);
        // Console.WriteLine writes its arguments as text
        if ((m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write") && call.List != null && args.Raw != null)
        {
            for (int i = 0; i < call.List.Count; i++)
            {
                var a = call.List[i];
                if (a.A == null || !args.Raw[i].IsBound) continue;
                var written = args.Raw[i].Type;
                var given = args.Ops[i].Type;
                TextOperand(a.A, written, !TypeSym.Same(written, given) && Subset.IsReferenceTarget(given));
            }
        }
        // string.Join elements must be of a type that has a text
        if ((m.Builtin == "String.Join" || m.Builtin == "String.JoinAny") && call.List != null && call.List.Count == 2 && args.Raw != null)
        {
            var values = args.Raw[1].Type;
            var elem = values != null ? IlBuiltins.JoinElement(values) : null;
            // A type parameter is decided when the method is closed (Instantiate.cs checks each instance)
            if (elem != null && elem.Kind != TypeKind.TypeParam && IlNames.EnumTypeRef(elem) == null && IlBuiltins.JoinKind(elem) == null)
                Report(Refusal.Syntax("UnsupportedToString(" + elem.FullDisplay() + ")", Reason.Semantic), call.List[1].A!);
        }
        // Contains / IndexOf / Remove on a List whose elements contain Utf8Bytes are left out (.NET equality compares the byte[] inside Utf8Bytes by reference)
        if ((m.Builtin == "List.Contains" || m.Builtin == "List.IndexOf" || m.Builtin == "List.Remove") && call.A != null && call.A.Kind == NodeKind.Member && call.A.A != null)
        {
            if (recvType != null && recvType.Kind == TypeKind.List && Subset.ContainsUtf8Bytes(recvType.Elem))
                Found(Diagnostic.Of(Refusal.Api("System.Collections.Generic.List<T>." + m.Name, Reason.Semantic), call.A.File, call.A.Pos));
        }
        // Calls that pass a struct to a type argument with an interface constraint are left out
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.TypeParams != null && args.TypeArgs != null && m.TypeParamConstraints != null)
        {
            for (int i = 0; i < args.TypeArgs.Count && i < m.TypeParamConstraints.Count; i++)
            {
                if (Subset.IsStructForInterface(args.TypeArgs[i], m.TypeParamConstraints[i])) Report(Refusal.Syntax("StructInterfaceConstraint(" + args.TypeArgs[i].FullDisplay() + ")", Reason.Runtime), call.A != null ? call.A : call);
            }
        }
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && m.Owner.IsRef && Subset.HostOverloadCount(m) > 1) Report(Refusal.Syntax("MethodOverload", Reason.Runtime), call.A != null ? call.A : call);
    }

    // What a call is checked for when binding ends
    private void CallLater(Finding f)
    {
        var call = f.Call!;
        var m = f.Method!;
        // out of a user-defined method accepts only new variables from `out var` / `out _` and already-declared locals that are not captured by a lambda.
        // Multi-return writes to the targets after the call finishes, so targets visible from inside the call (fields, array elements, parameters, captured variables) would look different from C#
        // Passing the same local to two outs is left out, because inside the call the two parameters become aliases
        if (f.Outs != null)
        {
            var outLocals = new List<LocalSym>();
            for (int i = 0; i < call.List!.Count; i++)
            {
                var a = call.List[i];
                if (!a.Has(Mods.Out) || a.A == null) continue;
                var x = a.A;
                var local = f.Outs[i];
                bool ok = x.Kind == NodeKind.PatDecl || x.Kind == NodeKind.PatDiscard || (x.Kind == NodeKind.Name && x.Text == "_" && local == null)
                    || (x.Kind == NodeKind.Name && local != null && !local.IsParam && !local.Captured);
                if (!ok) Report(Refusal.Syntax("OutArgumentNotDeclaration", Reason.Runtime), a);
                else if (x.Kind == NodeKind.Name && local != null)
                {
                    if (outLocals.Contains(local)) Report(Refusal.Syntax("OutArgumentDuplicate", Reason.Runtime), a);
                    else outLocals.Add(local);
                }
            }
        }
        // Only the sign of string.CompareOrdinal's value is guaranteed, so it can only be used as an operand of a comparison with 0
        if (m.Builtin == "String.CompareOrdinal" && !_comparedWithZero.Contains(call)) Report(Refusal.Syntax("CompareOrdinalValue", Reason.Semantic), call);
    }

    // ---- Checks: declarations and the whole program ----

    /// <summary>program 全体を bind した後に決まること。</summary>
    public void Program()
    {
        _deciding = true;
        int written = _c.Diags.Items.Count;
        foreach (var f in _found)
        {
            if (f.Diag != null) Found(f.Diag);
            else if (f.Call != null) CallLater(f);
            else if (!DoubleReportedOnLineOf(f.Local!, written)) Report(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), f.Local!);
        }
        foreach (var t in _c.Types)
        {
            if (t.IsRef || t.Decl.File.IsLibrary) continue;
            CheckTypeDeclaration(t);
        }
        // A Main that collects runs with no caller below it: a caller would hold references the collection of the C output does not know
        for (int i = 0; i < _mainRefs.Count; i++)
        {
            if (_collecting.Contains(_mainRefs[i])) Report(Refusal.Syntax("CallToCollectingMain", Reason.Runtime, Outputs.C), _mainRefsAt[i]);
        }
    }

    // The type syntax in the base list that refers to decl (the type declaration if there is none)
    private static Node BaseTypeNode(TypeDeclSym t, TypeDeclSym decl)
    {
        if (t.Decl.List3 != null)
        {
            foreach (var b in t.Decl.List3)
            {
                if (b.Text == decl.Name || b.Text.EndsWith("." + decl.Name)) return b;
            }
        }
        return t.Decl;
    }

    private void CheckTypeDeclaration(TypeDeclSym t)
    {
        foreach (var i in t.Interfaces)
        {
            // If a user type implements a host (--ref) interface, calls of the C output by the host name (snake_case) do not reach the implementation.
            // The VM calls it by the C# name
            if (i.Decl != null && i.Decl.IsRef) Report(Refusal.Syntax("RefInterfaceImplementation(" + i.FullDisplay() + ")", Reason.Runtime, Outputs.C), BaseTypeNode(t, i.Decl));
        }
        if (!t.IsInterface && !t.IsEnum) CheckInterfaceMembers(t);
        // Records with a Utf8Bytes field are left out (.NET record value equality compares the byte[] inside Utf8Bytes by reference)
        if (t.IsRecord && Subset.HasUtf8BytesField(t.SelfType())) Report(Refusal.Syntax("Utf8BytesInRecord", Reason.Semantic), t.Decl);
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Method && m.Decl != null && m.Decl.Kind == NodeKind.Method && Subset.IsCollidingOverload(t, m)) Report(Refusal.Syntax("MethodOverload", Reason.Runtime), m.Decl);
        }
    }

    // Whether the interface members are implemented (CS0535)
    private void CheckInterfaceMembers(TypeDeclSym t)
    {
        foreach (var iface in IlTypes.AllInterfaces(t))
        {
            var d = iface.Decl!;
            if (d.IsRef) continue;
            foreach (var member in d.Members)
            {
                // A member with a default implementation needs none (it is refused where it is written)
                if (member.IsStatic || member.Decl != null && Compliance.IsDefaultImplementation(member.Decl)) continue;
                bool found = false;
                foreach (var cand in t.Members)
                {
                    // An explicit implementation (`void I.M()`, refused where it is written) implements the member too
                    if (cand.Name != member.Name && cand.Name != d.Name + "." + member.Name || cand.IsStatic) continue;
                    if (member.Kind == SymKind.Property && cand.Kind == SymKind.Property) found = true;
                    if (member.Kind == SymKind.Method && cand.Kind == SymKind.Method && Subset.SameParams(cand, member, iface)) found = true;
                }
                if (found) continue;
                var shown = member.Kind == SymKind.Method ? d.Name + "." + member.Name + "(" + Subset.ParamList(member, iface) + ")" : d.Name + "." + member.Name;
                _c.Error("CS0535", "'" + t.Name + "' does not implement interface member '" + shown + "'", t.Decl);
            }
        }
    }
}
