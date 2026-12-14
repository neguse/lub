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

    private void TypeDecl(Node n, Node? owner, bool inGeneric)
    {
        if (n.Text == "") return;
        if (inGeneric) Report(Refusal.Declaration("NestedTypeInGenericType", Reason.Semantic), n);
        // Parameters of delegate declarations (out can only be written in method declarations)
        if (n.Has(Mods.Delegate))
        {
            if (n.B != null) Params(n.B, false);
            return;
        }
        bool generic = inGeneric || n.Count2 > 0;
        // An empty primary parameter list of a record struct is a parameterless struct constructor, which tcs does not run (`new R()` is the zero value)
        if (n.Value == DeclKinds.RecordStruct && n.A != null && (n.A.List == null || n.A.List.Count == 0)) Report(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), n);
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
        if (m.Kind == NodeKind.EnumMember) return;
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
        Attributes(m.D);
        switch (m.Kind)
        {
            case NodeKind.Field:
                if (m.Has(Mods.Static) && !m.Has(Mods.Const) && inGeneric) Report(Refusal.Syntax("GenericStaticField", Reason.Runtime), m);
                if (m.List != null)
                {
                    foreach (var v in m.List) Walk(v.A);
                }
                return;
            case NodeKind.Property:
                // Reject interface members with an implementation (default implementations)
                if (owner.Value == DeclKinds.Interface && IsDefaultImplementation(m)) Report(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), m);
                if (m.Has(Mods.Static) && inGeneric && IsAutoAccessor(m.B) && IsAutoAccessor(m.C)) Report(Refusal.Syntax("GenericStaticField", Reason.Runtime), m);
                if (m.B != null) Walk(m.B);
                if (m.C != null) Walk(m.C);
                if (m.D != null && m.D.Kind != NodeKind.Attribute) Walk(m.D);
                return;
            case NodeKind.Method:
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

    // ---- Statements and expressions ----

    private void Walk(Node? n)
    {
        if (n == null) return;
        switch (n.Kind)
        {
            case NodeKind.LocalDecl:
                if (n.List != null)
                {
                    foreach (var v in n.List) Walk(v.A);
                }
                return;
            case NodeKind.Lambda:
                if (n.List != null)
                {
                    foreach (var p in n.List)
                    {
                        if (p.Has(Mods.Out)) Report(Refusal.Syntax("OutParameter", Reason.Semantic), p);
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
