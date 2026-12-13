using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Compliance checks decided by syntax alone (TCS1001). Only this compiler holds the compliance rules, and the IDE analyzer (src/tcs-analyzers) also
// runs this compiler to report the same diagnostics. Names appear as `unsupported syntax: <name>` (matched to Roslyn syntax kind names).
// --ref declarations and the libraries tcs ships are excluded
public sealed class Compliance
{
    private readonly Diagnostics _diags;
    private SourceFile? _file;

    // Runtime: IL names the constructors of a class `new` and of a struct `ctor`, in the name space of methods
    private static readonly List<string> ReservedClassKeys = SplitWords("new ctor");
    // Runtime: the C output names builtins by the runtime's owners (`Math.Max`), and a user type of one of these names takes their place.
    // A user type named like a library type (`List`) also hides it in lookup, which keys types by name without arity
    public static readonly List<string> RuntimeGlobals = SplitWords("TinySystem List Dict Math String TcsQueue TcsHashSet");
    private static readonly List<string> CallerInfoNames = SplitWords("CallerArgumentExpression CallerMemberName CallerLineNumber CallerFilePath");

    public Compliance(Diagnostics diags)
    {
        _diags = diags;
    }

    private static List<string> SplitWords(string s)
    {
        var result = new List<string>();
        foreach (var w in s.Split(' ')) result.Add(w);
        return result;
    }

    public void CheckUnit(Node unit)
    {
        _file = unit.File;
        if (unit.List != null)
        {
            foreach (var n in unit.List) Declaration(n, null, false);
        }
        if (unit.List2 != null)
        {
            foreach (var st in unit.List2) Walk(st);
        }
    }

    private void Report(Refusal r, Node at)
    {
        _diags.Refuse(r, at.File, at.Pos);
    }

    // ---- Declarations ----

    private void Declaration(Node n, Node? owner, bool inGeneric)
    {
        switch (n.Kind)
        {
            case NodeKind.Namespace:
                NamespaceName(n);
                if (n.List != null)
                {
                    foreach (var m in n.List) Declaration(m, null, false);
                }
                return;
            case NodeKind.TypeDecl:
                TypeDecl(n, owner, inGeneric);
                return;
        }
    }

    private void NamespaceName(Node n)
    {
        foreach (var part in n.Text.Split('.'))
        {
            string common = IdentifierRule(part);
            if (common != "")
            {
                Report(Refusal.Syntax(common, Reason.Runtime), n);
                return;
            }
            if (part.Contains("_"))
            {
                Report(Refusal.Syntax("UnderscoreNamespaceName(" + part + ")", Reason.Runtime), n);
                return;
            }
        }
    }

    private void TypeDecl(Node n, Node? owner, bool inGeneric)
    {
        if (n.Text == "") return;
        bool isInterface = n.Value == DeclKinds.Interface;
        string common = IdentifierRule(n.Text);
        if (common != "") Report(Refusal.Syntax(common, Reason.Runtime), n);
        // Runtime: an IL type name joins its namespaces and outer types with `_`, and IL names the receiver `self`
        else if (n.Text.Contains("_")) Report(Refusal.Syntax("UnderscoreTypeName(" + n.Text + ")", Reason.Runtime), n);
        else if (n.Text == "self") Report(Refusal.Syntax("ReservedIdentifier(self)", Reason.Runtime), n);
        else if (!isInterface && RuntimeGlobals.Contains(n.Text)) Report(Refusal.Syntax("RuntimeGlobalIdentifier(" + n.Text + ")", Reason.Runtime), n);
        if (inGeneric) Report(Refusal.Declaration("NestedTypeInGenericType", Reason.Semantic), n);
        if (n.Has(Mods.Abstract) && (n.Value == DeclKinds.Class || n.Value == DeclKinds.RecordClass)) Report(Refusal.Syntax("AbstractClass", Reason.Semantic), n);
        // Parameters of delegate declarations (out can only be written in method declarations)
        if (n.Has(Mods.Delegate))
        {
            if (n.B != null) Params(n.B, false);
            return;
        }
        bool generic = inGeneric || n.Count2 > 0;
        // An empty primary parameter list of a record struct is a parameterless struct constructor, which tcs does not run (`new R()` is the zero value)
        if (n.Value == DeclKinds.RecordStruct && n.A != null && (n.A.List == null || n.A.List.Count == 0)) Report(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), n);
        // Record positional parameters become members
        if (n.A != null && n.A.List != null)
        {
            foreach (var p in n.A.List) MemberName(p.Text, p);
        }
        if (n.List == null) return;
        foreach (var m in n.List) Member(m, n, generic);
    }

    private void Member(Node m, Node owner, bool inGeneric)
    {
        if (m.Kind == NodeKind.TypeDecl)
        {
            TypeDecl(m, owner, inGeneric);
            return;
        }
        if (m.Kind == NodeKind.EnumMember)
        {
            MemberName(m.Text, m);
            return;
        }
        bool isClass = owner.Value == DeclKinds.Class || owner.Value == DeclKinds.RecordClass;
        bool isStruct = owner.Value == DeclKinds.Struct || owner.Value == DeclKinds.RecordStruct;
        if (m.Has(Mods.New)) Report(Refusal.Syntax("NewMemberHiding", Reason.Semantic), m);
        else if ((isClass || isStruct) && !IsToStringOverride(m))
        {
            string inherit = InheritanceModifierName(m);
            if (inherit != "") Report(Refusal.Syntax(inherit, Reason.Semantic), m);
        }
        if (isStruct && m.Kind == NodeKind.Ctor && !m.Has(Mods.Static) && m.Count == 0) Report(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), m);
        // Reject interface fields
        if (owner.Value == DeclKinds.Interface && m.Kind == NodeKind.Field) Report(Refusal.Syntax("InterfaceField", Reason.Semantic), m);
        // A record class body may contain only methods, operators, static fields and auto properties, and types
        if (owner.Value == DeclKinds.RecordClass && !IsRecordClassMember(m)) Report(Refusal.Syntax("member: " + RoslynMemberKind(m), Reason.Semantic), m);
        Attributes(m.D);
        switch (m.Kind)
        {
            case NodeKind.Field:
                if (m.Has(Mods.Static) && !m.Has(Mods.Const) && inGeneric) Report(Refusal.Syntax("GenericStaticField", Reason.Runtime), m);
                if (m.List != null)
                {
                    foreach (var v in m.List)
                    {
                        MemberName(v.Text, v);
                        if (v.A != null) Initializer(v.A);
                    }
                }
                return;
            case NodeKind.Property:
                MemberName(m.Text, m);
                // Reject interface members with an implementation (default implementations)
                if (owner.Value == DeclKinds.Interface && IsDefaultImplementation(m)) Report(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), m);
                if (m.Has(Mods.Static) && inGeneric && IsAutoAccessor(m.B) && IsAutoAccessor(m.C)) Report(Refusal.Syntax("GenericStaticField", Reason.Runtime), m);
                if (m.B != null) Walk(m.B);
                if (m.C != null) Walk(m.C);
                if (m.D != null && m.D.Kind != NodeKind.Attribute) Walk(m.D);
                return;
            case NodeKind.Method:
                MemberName(m.Text, m);
                if (owner.Value == DeclKinds.Interface && IsDefaultImplementation(m)) Report(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), m);
                Params(m, true);
                Body(m);
                return;
            case NodeKind.Ctor:
                if (m.D != null && m.D.Kind == NodeKind.Call && m.D.Text == "this") Report(Refusal.Syntax("ThisConstructorInitializer", Reason.Semantic), m.D);
                Params(m, false);
                Body(m);
                return;
            case NodeKind.OperatorDecl:
                if (owner.Value == DeclKinds.Interface) Report(Refusal.Declaration("InterfaceOperatorDeclaration", Reason.Semantic), m);
                else if (!IsSupportedOperator(m.Text, m.Count)) Report(Refusal.Declaration("OperatorDeclaration(" + m.Text + ")", Reason.Semantic), m);
                Params(m, true);
                Body(m);
                return;
        }
    }

    private static bool IsRecordClassMember(Node m)
    {
        switch (m.Kind)
        {
            case NodeKind.Method:
                return true;
            case NodeKind.OperatorDecl:
                return IsSupportedOperator(m.Text, m.Count);
            case NodeKind.Field:
                return m.Has(Mods.Static) || m.Has(Mods.Const);
            case NodeKind.Property:
                return m.Has(Mods.Static) && IsAutoAccessor(m.B) && IsAutoAccessor(m.C);
        }
        return false;
    }

    private static string RoslynMemberKind(Node m)
    {
        switch (m.Kind)
        {
            case NodeKind.Field: return "FieldDeclaration";
            case NodeKind.Property: return "PropertyDeclaration";
            case NodeKind.Ctor: return "ConstructorDeclaration";
            case NodeKind.OperatorDecl: return "OperatorDeclaration";
        }
        return "MemberDeclaration";
    }

    private static bool IsAutoAccessor(Node? acc) => acc == null || acc.A == null && acc.B == null;

    /// <summary>interface の method か property の宣言 m が本体を持つ (既定の実装)。実装する型はそれを実装しなくてよい。</summary>
    public static bool IsDefaultImplementation(Node m)
    {
        if (m.Kind == NodeKind.Method) return m.B != null || m.C != null;
        if (m.Kind == NodeKind.Property) return !IsAutoAccessor(m.B) || !IsAutoAccessor(m.C) || m.D != null && m.D.Kind != NodeKind.Attribute;
        return false;
    }

    // `public override string ToString()` (sealed is an inheritance keyword, so it is not allowed)
    private static bool IsToStringOverride(Node m) =>
        m.Kind == NodeKind.Method && m.Text == "ToString" && m.Count == 0 && m.Has(Mods.Override) && !m.Has(Mods.Sealed);

    private static string InheritanceModifierName(Node m)
    {
        if (m.Has(Mods.Override)) return "OverrideMember";
        if (m.Has(Mods.Virtual)) return "VirtualMember";
        if (m.Has(Mods.Abstract)) return "AbstractMember";
        if (m.Has(Mods.Sealed)) return "SealedMember";
        if (m.Has(Mods.Protected)) return "ProtectedMember";
        return "";
    }

    // Operator overloads are only binary + - * / % and unary -
    private static bool IsSupportedOperator(string op, int arity)
    {
        if (arity == 2) return op == "+" || op == "-" || op == "*" || op == "/" || op == "%";
        return arity == 1 && op == "-";
    }

    private void Attributes(Node? holder)
    {
        if (holder == null || holder.Kind != NodeKind.Attribute || holder.List == null) return;
        foreach (var a in holder.List)
        {
            string name = SimpleAttributeName(a.Text);
            if (name == "Conditional") Report(Refusal.Syntax("ConditionalAttribute", Reason.Semantic), a);
        }
    }

    // System.Diagnostics.ConditionalAttribute → Conditional
    private static string SimpleAttributeName(string text)
    {
        var parts = text.Split('.');
        string last = parts[parts.Length - 1];
        if (last.EndsWith("Attribute") && last != "Attribute")
        {
            var b = new Utf8Bytes(last);
            last = b.Slice(0, b.Length - 9).ToString();
        }
        return last;
    }

    private void Params(Node m, bool outAllowed)
    {
        if (m.List == null) return;
        foreach (var p in m.List)
        {
            if (p.D != null && p.D.List != null)
            {
                foreach (var a in p.D.List)
                {
                    string name = SimpleAttributeName(a.Text);
                    if (CallerInfoNames.Contains(name)) Report(Refusal.Syntax("CallerInfoAttribute(" + name + ")", Reason.Semantic), a);
                }
            }
            if (p.Has(Mods.Out) && !outAllowed) Report(Refusal.Syntax("OutParameter", Reason.Semantic), p);
            LocalName(p.Text, p);
            if (p.B != null) Walk(p.B);
        }
    }

    private void Body(Node m)
    {
        if (m.A != null && m.A.Kind != NodeKind.TypeName && m.A.Kind != NodeKind.PredefType && m.A.Kind != NodeKind.ArrayType
            && m.A.Kind != NodeKind.NullableType && m.A.Kind != NodeKind.TupleType) Walk(m.A);
        if (m.B != null) Walk(m.B);
        if (m.C != null) Walk(m.C);
    }

    // ---- Names ----

    // Rule common to all declarations (names starting with `__`). The lexer reports non-ASCII names.
    // Runtime: the names the compiler makes in IL and C (`__add`, `__copy`, `__tcs_*`) start with `__`, in the name space of user names
    private static string IdentifierRule(string name)
    {
        if (name.StartsWith("__")) return "DoubleUnderscoreIdentifier(" + name + ")";
        return "";
    }

    // field, property, method, enum member, record positional parameter
    private void MemberName(string name, Node at)
    {
        string common = IdentifierRule(name);
        if (common != "") Report(Refusal.Syntax(common, Reason.Runtime), at);
        else if (ReservedClassKeys.Contains(name)) Report(Refusal.Syntax("ReservedClassKey(" + name + ")", Reason.Runtime), at);
        else if (name == "self") Report(Refusal.Syntax("ReservedIdentifier(self)", Reason.Runtime), at);
    }

    // local, parameter, foreach variable, pattern variable
    private void LocalName(string name, Node at)
    {
        if (name == "") return;
        string common = IdentifierRule(name);
        if (common != "") Report(Refusal.Syntax(common, Reason.Runtime), at);
        else if (name == "self") Report(Refusal.Syntax("ReservedIdentifier(self)", Reason.Runtime), at);
    }

    private void Initializer(Node init)
    {
        // `int[] a = { 1, 2 }` (array initializer without new)
        if (init.Kind == NodeKind.ArrayInit) Report(Refusal.Syntax("expression: ArrayInitializerExpression", Reason.Semantic), init);
        Walk(init);
    }

    // ---- Statements and expressions ----

    private void Walk(Node? n)
    {
        if (n == null) return;
        switch (n.Kind)
        {
            case NodeKind.LocalDecl:
                if (n.List != null)
                {
                    foreach (var v in n.List)
                    {
                        LocalName(v.Text, v);
                        if (v.A != null) Initializer(v.A);
                    }
                }
                return;
            case NodeKind.Foreach:
                LocalName(n.Text, n);
                break;
            case NodeKind.PatDecl:
            case NodeKind.PatProp:
                LocalName(n.Text, n);
                break;
            case NodeKind.Lambda:
                if (n.List != null)
                {
                    foreach (var p in n.List)
                    {
                        if (p.Has(Mods.Out)) Report(Refusal.Syntax("OutParameter", Reason.Semantic), p);
                        LocalName(p.Text, p);
                    }
                }
                Walk(n.A);
                Walk(n.B);
                return;
            case NodeKind.TypeDecl:
                return;
            case NodeKind.Tuple:
                if (n.Count > 7) Report(Refusal.Syntax("TupleArity", Reason.Semantic), n);
                break;
        }
        Walk(n.A);
        Walk(n.B);
        Walk(n.C);
        Walk(n.D);
        if (n.List != null)
        {
            foreach (var x in n.List) Walk(x);
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2) Walk(x);
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3) Walk(x);
        }
    }
}
