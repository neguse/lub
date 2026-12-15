using System.Collections.Generic;

namespace Tcs;

// What a check found: a diagnostic, or what is decided when binding ends (a call, the declaration of a local that holds a double). File and Pos are where it is written
sealed class Finding
{
    public Diagnostic? Diag;
    // A call that is looked at again when binding ends, and the file it is written in: the method it chose, and for each out argument the local it names (null for any other argument)
    public CallSyntax? Call;
    public SyntaxFile? CallFile;
    public Symbol? Method;
    public List<LocalSym?>? Outs;
    public SourceFile File;
    public int Pos;

    public Finding(Diagnostic? diag, CallSyntax? call, SourceFile file, int pos)
    {
        Diag = diag;
        Call = call;
        File = file;
        Pos = pos;
    }
}

// What the subset leaves out. The binder looks at a construct for it where it binds it, from what it just decided about it (its type, its symbol, its operands).
// The facts about types are in Subset.cs. What it finds is added to the diagnostics when binding ends (Program). What depends on the rest of the program is decided then:
// an `out` argument (a lambda further on may capture the local), a string.CompareOrdinal call (the comparison it is an operand of is bound after it),
// a local that holds a double (reported once on a line), and a reference to a Main that collects.
// What is found while binding is written in the file being bound (BinderState.File); what is decided at the end is reported in the file it was found in
public sealed class SubsetChecks
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    private readonly List<Finding> _found = new List<Finding>();
    // Program is adding the findings to the diagnostics: what is decided then is reported there
    private bool _deciding;
    // References to methods named Main (the method, and the report the reference gives if that Main collects), and the methods whose body calls GC.Collect()
    private readonly List<Symbol> _mainRefs = new List<Symbol>();
    private readonly List<Diagnostic> _mainRefsAt = new List<Diagnostic>();
    private readonly List<Symbol> _collecting = new List<Symbol>();
    // string.CompareOrdinal calls that are operands of a comparison with 0, and their files. A call is told from the other calls of its file by its first and last tokens
    private readonly List<CallSyntax> _comparedWithZero = new List<CallSyntax>();
    private readonly List<SourceFile> _comparedFiles = new List<SourceFile>();
    // Locals that hold a double: each is looked at once, where it is declared
    private readonly HashSet<LocalSym> _doubleLocals = new HashSet<LocalSym>();

    public SubsetChecks(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    // The checks are for user sources: --ref declarations and the libraries shipped with tcs are not checked. at is written in the file being bound
    public bool Checking(Syntax at) => _b.Quiet == 0 && !_b.File!.Source.IsRef && !_b.File.Source.IsLibrary;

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
        else _found.Add(new Finding(d, null, d.File!, d.Pos));
    }

    private void Report(Refusal r, Syntax at) => Found(Diagnostic.Of(r, _b.File!.Source, _b.File.Pos(at)));

    // A report about syntax of the file given, or at a declaration (what is decided when binding ends)
    private void Report(Refusal r, SyntaxFile file, Syntax at) => Found(Diagnostic.Of(r, file.Source, file.Pos(at)));

    private void Report(Refusal r, DeclRef at) => Found(Diagnostic.Of(r, _c.File(at), _c.Pos(at)));

    private static Syntax Unwrap(Syntax e)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        return e;
    }

    // ---- Types ----

    /// <summary>bind した式 e (型 type、名前が指す local は local)。型が double を持てば見つける。</summary>
    public void Bound(Syntax e, TypeSym type, LocalSym? local)
    {
        Double(e, type, local, null);
    }

    public void DoubleType(Syntax at, TypeSym type) => Double(at, type, null, null);

    /// <summary>method group の名前 at に書いた型引数。</summary>
    public void TypeArguments(Syntax at, List<TypeSym>? typeArgs) => Double(at, null, null, typeArgs);

    // A type that is written is reported where it is written (the Declarer); here, a type the binder gave: a type that holds a double but is not double itself
    private void Double(Syntax n, TypeSym? type, LocalSym? local, List<TypeSym>? typeArgs)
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
    public void DoubleLocal(LocalSym l, Syntax at)
    {
        if (l.IsParam || !Subset.HoldsDouble(l.Type) || !_doubleLocals.Add(l)) return;
        _found.Add(new Finding(null, null, _b.File!.Source, _b.File.Pos(at)));
    }

    // Whether the line of pos in file has the report of a double type written there: one of the first written diagnostics (those of declaring and binding, before the findings)
    private bool DoubleReportedOnLineOf(SourceFile file, int pos, int written)
    {
        int line = file.LineOf(pos);
        for (int i = 0; i < written; i++)
        {
            var d = _c.Diags.Items[i];
            if (d.File == file && d.Line == line && d.Message.StartsWith("unsupported syntax: DoubleType")) return true;
        }
        return false;
    }

    /// <summary>名前 at が、Main という名前の method s を指す。</summary>
    public void MainReference(Symbol s, Syntax at)
    {
        if (s.Kind != SymKind.Method || s.Builtin != "" || s.Name != "Main") return;
        _mainRefs.Add(s);
        _mainRefsAt.Add(Diagnostic.Of(Refusal.Syntax("CallToCollectingMain", Reason.Runtime, Outputs.C), _b.File!.Source, _b.File.Pos(at)));
    }

    // ---- Checks: operators ----

    public void Binary(BinarySyntax n, Operand x, Operand y, Operand a, Operand b, TypeSym type, Symbol? sym)
    {
        string op = n.Op;
        if (op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=")
        {
            if (Unwrap(n.Left) is CallSyntax l && IsZero(b)) ComparedWithZero(l);
            if (Unwrap(n.Right) is CallSyntax r && IsZero(a)) ComparedWithZero(r);
        }
        if (_b.CheckedOps && IsCheckedArithmetic(op, type, sym)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (op == "+" && type.Kind == TypeKind.String)
        {
            TextOperand(n.Left, x.Type, x.Type.Canon != a.Type.Canon && Subset.IsReferenceTarget(a.Type));
            TextOperand(n.Right, y.Type, y.Type.Canon != b.Type.Canon && Subset.IsReferenceTarget(b.Type));
        }
        Equality(n, x, y, a, b);
        // uint has the same representation as i32, so an operation whose result can leave 0 to 2^31-1 gives a different value from .NET
        if ((op == "+" || op == "-" || op == "*" || op == "<<") && Subset.IsUInt(type)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, type, null, null);
    }

    private void ComparedWithZero(CallSyntax call)
    {
        _comparedWithZero.Add(call);
        _comparedFiles.Add(_b.File!.Source);
    }

    private bool IsComparedWithZero(SourceFile file, CallSyntax call)
    {
        for (int i = 0; i < _comparedWithZero.Count; i++)
        {
            var c = _comparedWithZero[i];
            if (_comparedFiles[i] == file && c.First == call.First && c.Last == call.Last) return true;
        }
        return false;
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
        if (!TypeFacts.IsIntegral(type)) return false;
        return type.Kind != TypeKind.Int;
    }

    // == / != on delegates (except comparison with null), and comparison of Utf8Bytes with null (Utf8Bytes is a struct)
    private void Equality(BinarySyntax bin, Operand x, Operand y, Operand a, Operand b)
    {
        if (bin.Op != "==" && bin.Op != "!=") return;
        var l = Unwrap(bin.Left);
        var r = Unwrap(bin.Right);
        bool lNull = l is NullLiteralSyntax || l is DefaultSyntax ld && ld.Type == null;
        bool rNull = r is NullLiteralSyntax || r is DefaultSyntax rd && rd.Type == null;
        bool function = a.Type.Kind == TypeKind.Delegate || x.Type.Kind == TypeKind.Delegate || b.Type.Kind == TypeKind.Delegate || y.Type.Kind == TypeKind.Delegate;
        if (function && !lNull && !rNull) Report(Refusal.Syntax("DelegateEquality", Reason.Runtime), bin);
        if ((lNull && y.Type.Kind == TypeKind.Utf8Bytes) || (rNull && x.Type.Kind == TypeKind.Utf8Bytes))
            Found(new Diagnostic("CS0019", "Operator '" + bin.Op + "' cannot be applied to operands of type 'Utf8Bytes' and '<null>'", _b.File!.Source, _b.File.Pos(bin), true));
    }

    public void Unary(UnarySyntax n, TypeSym type, Symbol? sym)
    {
        if (n.Op == "~" && Subset.IsUInt(type)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        if (_b.CheckedOps && n.Op == "-" && type.Kind != TypeKind.Int && TypeFacts.IsIntegral(type) && sym == null) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        Double(n, type, null, null);
    }

    /// <summary>`++` と `--`。target は代入先の型。</summary>
    public void Step(Syntax n, TypeSym target)
    {
        if (_b.CheckedOps && TypeFacts.IsIntegral(target)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        // ++ / -- and compound assignment on byte do not wrap to 0..255
        if (Subset.IsByte(target)) Report(Refusal.Syntax("ByteNarrowing", Reason.Runtime), n);
        if (Subset.IsUInt(target)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, target, null, null);
    }

    /// <summary>代入。target は代入先の型、type は式の型。</summary>
    public void Assign(AssignSyntax n, TypeSym target, TypeSym type)
    {
        if (_b.CheckedOps && n.Op != "=" && n.Op != "??=" && TypeFacts.IsIntegral(target) && n.Op != "&=" && n.Op != "|=" && n.Op != "^=") Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (n.Op != "=" && n.Op != "??=" && Subset.IsByte(target)) Report(Refusal.Syntax("ByteNarrowing", Reason.Runtime), n);
        if ((n.Op == "+=" || n.Op == "-=" || n.Op == "*=" || n.Op == "<<=") && Subset.IsUInt(target)) Report(Refusal.Syntax("UIntArithmetic", Reason.Runtime), n);
        Double(n, type, null, null);
    }

    // A uint constant of 2^31 or more does not fit in i32. The operand of a cast to int or to an enum is taken as two's-complement bits (the cast withdraws the report),
    // and so are the values of the members of an enum
    public void IntLiteral(Syntax n, TypeSym type, ConstValue c, bool exactMin)
    {
        if (Subset.IsUInt(type) && c.I < 0 && !exactMin && !(_b.Type != null && _b.Type.IsEnum))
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
    public void Cast(Syntax n, TypeSym src, TypeSym to, bool implicitly)
    {
        CastOnly(n, src, to, implicitly);
        Double(n, to, null, null);
    }

    public void CastOnly(Syntax n, TypeSym src, TypeSym to, bool implicitly)
    {
        if (_b.CheckedOps && Subset.IsCheckedConversion(src, to)) Report(Refusal.Syntax("CheckedOperation", Reason.Semantic), n);
        if (!implicitly && Subset.IsBoxedStruct(src) && Subset.IsReferenceTarget(to)) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), n);
        CheckRefTypeTest(src, to, n, true);
    }

    /// <summary>binder が作った暗黙の変換。at は型 from から型 to へ変換する式。</summary>
    public void Converted(Syntax at, TypeSym from, TypeSym to, bool text) => Conversion(at, from, to, text);

    // An implicit conversion the binder made. One that puts a struct into object / interface is left out (except, for a struct that overrides ToString, where the value is written as text),
    // and so is one that puts a value type other than int / float / bool (char, byte, enum, etc.) into object (except where the value is written as text)
    private void Conversion(Syntax at, TypeSym src, TypeSym to, bool text)
    {
        Double(at, to, null, null);
        if (!Subset.IsReferenceTarget(to)) return;
        if (Subset.IsBoxedStruct(src))
        {
            if (!(!TypeFacts.IsNullableValueType(src) && TypeFacts.HasToStringOverride(src) && text)) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), at);
            return;
        }
        var u = TypeFacts.UnwrapNullable(src);
        if (!u.IsValueType || u.Kind == TypeKind.Int || u.Kind == TypeKind.Float || u.Kind == TypeKind.Bool) return;
        if (text) return;
        Report(Refusal.Syntax("ValueBoxing(" + u.FullDisplay() + ")", Reason.Runtime), at);
    }

    // A value written as text (an operand of string + and an argument of Console.WriteLine): a struct without ToString is boxing, and a type that has no text is left out.
    // t is the type of the value as written, and boxed says it was converted to object or an interface
    private void TextOperand(Syntax e, TypeSym t, bool boxed)
    {
        var x = Unwrap(e);
        var u = TypeFacts.UnwrapNullable(t);
        // The text of a KeyValuePair (C# writes [key, value]) is not implemented
        if (u.Kind == TypeKind.KeyValuePair)
        {
            Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
            return;
        }
        if (Subset.IsBoxedStruct(t) && (TypeFacts.IsNullableValueType(t) || !TypeFacts.HasToStringOverride(u)))
        {
            if (!boxed) Report(Refusal.Syntax("StructBoxing", Reason.Runtime), x);
            return;
        }
        // Rune is only written as the value itself (Rune? is excluded)
        if (u.Kind == TypeKind.Rune && TypeFacts.IsNullableValueType(t)) Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
        // Types that have no text (class / interface without ToString, collections, delegates)
        if ((u.Kind == TypeKind.Class || u.Kind == TypeKind.Interface) && u.Decl != null && !TypeFacts.HasToStringOverride(u)) Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
        if (u.Kind == TypeKind.List || u.Kind == TypeKind.Dict || u.Kind == TypeKind.Array || u.Kind == TypeKind.HashSet || u.Kind == TypeKind.Queue || u.Kind == TypeKind.Delegate)
            Report(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), x);
    }

    // ---- Checks: type tests ----

    public void As(Syntax n, TypeSym src, TypeSym to)
    {
        CheckInterfaceTypeTest(src, to, n);
        CheckRefTypeTest(src, to, n, false);
        Double(n, to, null, null);
    }

    public void Is(Syntax n, Pat p, TypeSym input)
    {
        if (Checking(p.Syntax)) Pattern(p, input);
        Double(n, TypeSym.BoolType, null, null);
    }

    public void Switch(Syntax n, List<Pat> arms, TypeSym input, TypeSym type)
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
            case PatKind.Not:
                PatternTypes(p.A);
                return;
            case PatKind.And:
            case PatKind.Or:
                PatternTypes(p.A);
                PatternTypes(p.B);
                return;
            case PatKind.Prop:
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
            case PatKind.Type:
            case PatKind.Decl:
                CheckInterfaceTypeTest(input, p.Type, p.Syntax);
                CheckRefTypeTest(input, p.Type, p.Syntax, false);
                return;
            case PatKind.Prop:
                if (p.Typed)
                {
                    CheckInterfaceTypeTest(input, p.Type, p.Syntax);
                    CheckRefTypeTest(input, p.Type, p.Syntax, false);
                }
                if (p.Members != null)
                {
                    foreach (var sub in p.Members) TypeTestPattern(sub.Pattern, sub.Type);
                }
                return;
            case PatKind.And:
            case PatKind.Or:
                TypeTestPattern(p.A, input);
                TypeTestPattern(p.B, input);
                return;
            case PatKind.Not:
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
            case PatKind.Type:
                if (fromObject && IsNumberType(p.Type)) Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case PatKind.Decl:
                if (fromObject && (IsNumberType(p.Type) || IsBoolType(p.Type))) Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                else if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case PatKind.Prop:
                if (fromObject && (IsNumberType(p.Type) || (IsBoolType(p.Type) && at is PropertyPatternSyntax prop && (prop.Name != "" || (prop.Subs != null && prop.Subs.Count > 0)))))
                    Report(Refusal.Syntax("BoxedValuePattern(" + p.Type.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case PatKind.Const:
                {
                    var vt = p.Value.IsBound ? p.Value.Type : null;
                    if (fromObject && (IsNumberType(vt) || IsBoolType(vt))) Report(Refusal.Syntax("BoxedValuePattern(" + vt!.FullDisplay() + ")", Reason.Runtime), at);
                    else if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                    return;
                }
            case PatKind.Var:
            case PatKind.Rel:
                if (boxed != null) Report(Refusal.Syntax("BoxedValuePattern(" + boxed.FullDisplay() + ")", Reason.Runtime), at);
                return;
            case PatKind.And:
                {
                    BoxedValuePattern(p.A, input, boxed);
                    bool typeTest = p.A != null && (p.A.Kind == PatKind.Type || p.A.Kind == PatKind.Decl);
                    // Type tests on numbers were already reported on the left. For bool, it is reported when the right pattern reads the value
                    var narrowed = boxed;
                    if (narrowed == null && fromObject && typeTest && IsBoolType(p.A!.Type)) narrowed = p.A.Type;
                    BoxedValuePattern(p.B, typeTest ? p.A!.Type : input, narrowed);
                    return;
                }
            case PatKind.Or:
                BoxedValuePattern(p.A, input, boxed);
                BoxedValuePattern(p.B, input, boxed);
                return;
            case PatKind.Not:
                BoxedValuePattern(p.A, input, boxed);
                return;
        }
    }

    private static bool IsNumberType(TypeSym? t) => t != null && t.IsNumeric;

    private static bool IsBoolType(TypeSym? t) => t != null && t.Kind == TypeKind.Bool;

    // An interface check on a class is decided by the list of interfaces its runtime type implements. Inputs without a list (not reference types) and interfaces
    // the list cannot answer for are left out
    private void CheckInterfaceTypeTest(TypeSym? input, TypeSym? type, Syntax at)
    {
        if (type == null || type.Kind != TypeKind.Interface) return;
        bool refInput = input != null && (input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface || input.Kind == TypeKind.Object || input.Kind == TypeKind.String
            || input.Kind == TypeKind.TypeParam && IsClassConstrained(input));
        bool generic = type.Decl != null && type.Decl.TypeParams.Count > 0;
        // Non-generic --ref interfaces have a separate name (tcs check and tcs c reject them, and the tcs VM decides by the type table; object-model §10.6)
        if (refInput && !generic && type.Decl != null && type.Decl.IsRef) Report(Refusal.Syntax("RefInterfaceTypeTest(" + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), at);
        // Runtime: the list holds the closed interfaces of the program. A generic --ref interface is not in it, and .NET matches a variant interface also by
        // the interfaces its variance converts to (a C : I<string> is an I<object> for `interface I<out T>`), which the list does not hold
        else if (!refInput || type.Decl == null || generic && (type.Decl.IsRef || IsVariant(type.Decl))) Report(Refusal.Syntax("InterfaceTypeTest", Reason.Runtime), at);
    }

    private bool IsVariant(TypeDeclSym t)
    {
        var typeParams = _c.DeclOf(t).TypeParams;
        if (typeParams == null) return false;
        foreach (var tp in typeParams)
        {
            if ((tp.Variance & (Mods.In | Mods.Out)) != 0) return true;
        }
        return false;
    }

    // Type tests and casts to --ref classes (and to non-generic --ref interfaces for casts), where the value is inspected at run time (a reference-type or
    // type-argument input with no implicit conversion). A generic --ref class has no runtime type in either output. A non-generic one is rejected by tcs check
    // and tcs c, and the tcs VM decides by the type table
    private void CheckRefTypeTest(TypeSym? input, TypeSym? type, Syntax at, bool cast)
    {
        if (input == null || type == null || type.Decl == null || !type.Decl.IsRef) return;
        bool generic = type.Decl.TypeParams.Count > 0;
        if (type.Kind != TypeKind.Class && !(cast && !generic && type.Kind == TypeKind.Interface)) return;
        bool runtime = input.Kind == TypeKind.Object || input.Kind == TypeKind.Class || input.Kind == TypeKind.Interface
            || input.Kind == TypeKind.String || input.Kind == TypeKind.TypeParam;
        if (!runtime || input.Canon == type.Canon || Subset.ImplicitReference(input, type)) return;
        if (generic) Report(Refusal.Syntax(cast ? "UnverifiableCast(" + type.FullDisplay() + ")" : "TypeTestWithoutRuntimeType", Reason.Runtime), at);
        else Report(Refusal.Syntax((cast ? "RefCast(" : "RefTypeTest(") + type.FullDisplay() + ")", Reason.Runtime, Outputs.C), at);
    }

    // Whether the type argument is constrained to reference types (`where T : class`), read off the declaration of the member or type being bound
    private bool IsClassConstrained(TypeSym tp)
    {
        List<TypeParamSyntax>? typeParams = null;
        List<ConstraintSyntax>? constraints = null;
        if (tp.IsMethodParam)
        {
            if (_b.Member != null && _c.DeclOf(_b.Member) is MethodSyntax method)
            {
                typeParams = method.TypeParams;
                constraints = method.Constraints;
            }
        }
        else if (_b.Type != null)
        {
            var written = _c.DeclOf(_b.Type);
            typeParams = written.TypeParams;
            constraints = written.Constraints;
        }
        if (typeParams == null || tp.Index >= typeParams.Count) return false;
        return (Constraints.Flags(typeParams, constraints, tp.Index) & 1) != 0;
    }

    // ---- Checks: creation ----

    /// <summary>`new`。created は作る型、typeArgs は選んだ constructor の型引数。</summary>
    public void New(Syntax n, TypeSym created, List<TypeSym>? typeArgs)
    {
        Double(n, created, null, typeArgs);
    }

    /// <summary>配列の `new`。type は配列の型。</summary>
    public void NewArray(Syntax n, TypeSym type)
    {
        Double(n, type, null, null);
    }

    // ---- Checks: calls ----

    /// <summary>呼び出し。m は選んだ method (無ければ null)、args は引数、recvType は receiver の型、type は式の型。</summary>
    public void Call(ExprSyntax call, Symbol? m, ArgList? args, TypeSym? recvType, TypeSym type)
    {
        // Only a call written as one has a method chosen (`with` has none)
        if (m != null && args != null && call is CallSyntax written) Method(written, m, args, recvType);
        Double(call, type, null, args != null ? args.TypeArgs : null);
        if (m != null) MainReference(m, call);
    }

    // A call, after overload resolution chose its method and converted its arguments
    private void Method(CallSyntax call, Symbol m, ArgList args, TypeSym? recvType)
    {
        int shift = args.Recv != null ? 1 : 0;
        // GC.Collect() is written in the body of a static Main or in top-level statements, outside lambdas:
        // the only place where every reference the running code holds is a local of one known function (il-spec §13).
        // Runtime, C output only: the collection of the C output knows only those locals. The VM saves its frames, whose registers are roots
        if (m.Builtin == "GC.Collect")
        {
            Symbol? method = null;
            bool main = false;
            if (_b.Member != null && _c.DeclOf(_b.Member) is MethodSyntax declared)
            {
                method = _b.Member;
                main = declared.Name == "Main" && (declared.Mods & Mods.Static) != 0;
            }
            bool topLevel = method == null && _b.Type == null;
            if (_b.Lambda != null || !(topLevel || main)) Report(Refusal.Syntax("GcCollectOutsideMain", Reason.Runtime, Outputs.C), call);
            else if (method != null && !_collecting.Contains(method)) _collecting.Add(method);
        }
        bool later = m.Builtin == "String.CompareOrdinal";
        bool user = m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef && call.Args != null;
        if (user)
        {
            foreach (var a in call.Args!)
            {
                if ((a.Mods & Mods.Out) != 0) later = true;
            }
        }
        if (later)
        {
            var f = new Finding(null, call, _b.File!.Source, _b.File.Pos(call));
            f.CallFile = _b.File;
            f.Method = m;
            if (user)
            {
                // The local each out argument names is looked at when binding ends: a lambda further on may capture it
                f.Outs = new List<LocalSym?>();
                for (int i = 0; i < call.Args!.Count; i++)
                {
                    var op = args.Ops[i + shift];
                    f.Outs.Add((call.Args[i].Mods & Mods.Out) != 0 && op.IsBound && op.E is LocalPlace named ? named.Local : null);
                }
            }
            _found.Add(f);
        }
        // `?.ToString()` on Rune? is outside the subset
        if (m.Builtin == "Rune.ToString" && call.Callee is MemberAccessSyntax conditional && conditional.Conditional) Report(Refusal.Syntax("UnsupportedToString(System.Text.Rune)", Reason.Semantic), call);
        // Console.WriteLine writes its arguments as text
        if ((m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write") && call.Args != null && args.Raw != null)
        {
            for (int i = 0; i < call.Args.Count; i++)
            {
                var a = call.Args[i];
                if (!args.Raw[i].IsBound) continue;
                var written = args.Raw[i].Type;
                var given = args.Ops[i].Type;
                TextOperand(a.Value, written, written.Canon != given.Canon && Subset.IsReferenceTarget(given));
            }
        }
        // string.Join elements must be of a type that has a text
        if ((m.Builtin == "String.Join" || m.Builtin == "String.JoinAny") && call.Args != null && call.Args.Count == 2 && args.Raw != null)
        {
            var values = args.Raw[1].Type;
            // A type parameter is decided when the method is closed (assemble checks each instance)
            var elem = values != null ? Builtins.JoinElementWithoutText(values) : null;
            if (elem != null)
                Report(Refusal.Syntax("UnsupportedToString(" + elem.FullDisplay() + ")", Reason.Semantic), call.Args[1].Value);
        }
        // Contains / IndexOf / Remove on a List whose elements contain Utf8Bytes are left out (.NET equality compares the byte[] inside Utf8Bytes by reference)
        if ((m.Builtin == "List.Contains" || m.Builtin == "List.IndexOf" || m.Builtin == "List.Remove") && call.Callee is MemberAccessSyntax)
        {
            if (recvType != null && recvType.Kind == TypeKind.List && Subset.ContainsUtf8Bytes(recvType.Elem))
                Report(Refusal.Api("System.Collections.Generic.List<T>." + m.Name, Reason.Semantic), call.Callee);
        }
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && m.Owner.IsRef && Subset.HostOverloadCount(m) > 1) Report(Refusal.Syntax("MethodOverload", Reason.Runtime), call.Callee);
    }

    // What a call is checked for when binding ends
    private void CallLater(Finding f)
    {
        var call = f.Call!;
        var file = f.CallFile!;
        var m = f.Method!;
        // out of a user-defined method accepts only new variables from `out var` / `out _` and already-declared locals that are not captured by a lambda.
        // Multi-return writes to the targets after the call finishes, so targets visible from inside the call (fields, array elements, parameters, captured variables) would look different from C#
        // Passing the same local to two outs is left out, because inside the call the two parameters become aliases
        if (f.Outs != null)
        {
            var outLocals = new List<LocalSym>();
            for (int i = 0; i < call.Args!.Count; i++)
            {
                var a = call.Args[i];
                if ((a.Mods & Mods.Out) == 0) continue;
                var x = a.Value;
                var local = f.Outs[i];
                bool name = x is NameSyntax;
                bool ok = x is DeclPatternSyntax || x is DiscardPatternSyntax || (x is NameSyntax discard && discard.Name == "_" && local == null)
                    || (name && local != null && !local.IsParam && !local.Captured);
                if (!ok) Report(Refusal.Syntax("OutArgumentNotDeclaration", Reason.Runtime), file, a);
                else if (name && local != null)
                {
                    if (outLocals.Contains(local)) Report(Refusal.Syntax("OutArgumentDuplicate", Reason.Runtime), file, a);
                    else outLocals.Add(local);
                }
            }
        }
        // Only the sign of string.CompareOrdinal's value is guaranteed, so it can only be used as an operand of a comparison with 0
        if (m.Builtin == "String.CompareOrdinal" && !IsComparedWithZero(f.File, call)) Report(Refusal.Syntax("CompareOrdinalValue", Reason.Semantic), file, call);
    }

    // ---- Checks: declarations and the whole program ----

    /// <summary>program 全体を bind した後に決まること。</summary>
    public void Program()
    {
        Decide();
        foreach (var t in _c.Types)
        {
            if (t.IsRef || _c.File(t.Decl).IsLibrary) continue;
            CheckTypeDeclaration(t);
        }
        // A Main that collects runs with no caller below it: a caller would hold references the collection of the C output does not know
        for (int i = 0; i < _mainRefs.Count; i++)
        {
            if (_collecting.Contains(_mainRefs[i])) Found(_mainRefsAt[i]);
        }
    }

    /// <summary>bind して見つけたものを診断にする (constants の pass は、自分が見つけたものを、終わるときにこれで出す)。</summary>
    public void Decide()
    {
        _deciding = true;
        int written = _c.Diags.Items.Count;
        foreach (var f in _found)
        {
            if (f.Diag != null) Found(f.Diag);
            else if (f.Call != null) CallLater(f);
            // A local that holds a double, declared at f.Pos
            else if (!DoubleReportedOnLineOf(f.File, f.Pos, written)) Found(Diagnostic.Of(Refusal.Syntax("DoubleType (numbers are int and float)", Reason.Runtime), f.File, f.Pos));
        }
    }

    // The type syntax in the base list of the type declaration written that refers to decl (the type declaration if there is none)
    private static Syntax BaseTypeNode(TypeDeclSyntax written, TypeDeclSym decl)
    {
        if (written.Bases != null)
        {
            foreach (var b in written.Bases)
            {
                if (b is TypeNameSyntax name && (name.Name == decl.Name || name.Name.EndsWith("." + decl.Name))) return b;
            }
        }
        return written;
    }

    private void CheckTypeDeclaration(TypeDeclSym t)
    {
        foreach (var i in t.Interfaces)
        {
            // If a user type implements a host (--ref) interface, calls of the C output by the host name (snake_case) do not reach the implementation.
            // The VM calls it by the C# name
            if (i.Decl != null && i.Decl.IsRef) Report(Refusal.Syntax("RefInterfaceImplementation(" + i.FullDisplay() + ")", Reason.Runtime, Outputs.C), _c.FileOf(t.Decl), BaseTypeNode(_c.DeclOf(t), i.Decl));
        }
        if (!t.IsInterface && !t.IsEnum) CheckInterfaceMembers(t);
        foreach (var m in t.Members)
        {
            // Runtime: the host calls a method of a --ref interface by its C# name, so a type implements one method of each name of it
            if (m.Kind == SymKind.Method && _c.DeclOf(m) is MethodSyntax && Subset.ImplementsRefInterfaceOverload(t, m)) Report(Refusal.Syntax("MethodOverload", Reason.Runtime), m.Decl!.Value);
        }
        // Records with a Utf8Bytes field are left out (.NET record value equality compares the byte[] inside Utf8Bytes by reference)
        if (t.IsRecord && Subset.HasUtf8BytesField(t.SelfType())) Report(Refusal.Syntax("Utf8BytesInRecord", Reason.Semantic), t.Decl);
    }

    // Whether the interface members are implemented (CS0535)
    private void CheckInterfaceMembers(TypeDeclSym t)
    {
        foreach (var iface in t.AllInterfaces())
        {
            var d = iface.Decl!;
            if (d.IsRef) continue;
            foreach (var member in d.Members)
            {
                // A member with a default implementation needs none (it is refused where it is written)
                var written = _c.DeclOf(member);
                if (member.IsStatic || written != null && Compliance.IsDefaultImplementation(written)) continue;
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
