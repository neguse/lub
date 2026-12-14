using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Compliance checks decided by syntax alone (TCS1001). Only this compiler holds the compliance rules, and the IDE analyzer (src/tcs-analyzers) also
// runs this compiler to report the same diagnostics. Names appear as `unsupported syntax: <name>` (matched to Roslyn syntax kind names).
// --ref declarations and the libraries tcs ships are excluded
public sealed class Compliance
{
    private readonly Diagnostics _diags;
    private SyntaxFile? _file;
    // Walk as a delegate, made once: a walk gives it each child
    private readonly System.Action<Syntax> _walk;

    private static readonly List<string> CallerInfoNames = SplitWords("CallerArgumentExpression CallerMemberName CallerLineNumber CallerFilePath");

    public Compliance(Diagnostics diags)
    {
        _diags = diags;
        _walk = c => Walk(c);
    }

    private static List<string> SplitWords(string s)
    {
        var result = new List<string>();
        foreach (var w in s.Split(' ')) result.Add(w);
        return result;
    }

    public void CheckUnit(SyntaxFile file)
    {
        _file = file;
        if (file.Root.Members != null)
        {
            foreach (var n in file.Root.Members) Declaration(n, null, false);
        }
        if (file.Root.Statements != null)
        {
            foreach (var st in file.Root.Statements) Walk(st);
        }
    }

    private void Report(Refusal r, Syntax at)
    {
        _diags.Refuse(r, _file!.Source, _file.Pos(at));
    }

    // ---- Declarations ----

    private void Declaration(MemberSyntax n, TypeDeclSyntax? owner, bool inGeneric)
    {
        if (n is NamespaceSyntax ns)
        {
            if (ns.Members != null)
            {
                foreach (var m in ns.Members) Declaration(m, null, false);
            }
        }
        else if (n is TypeDeclSyntax t) TypeDecl(t, owner, inGeneric);
    }

    private void TypeDecl(TypeDeclSyntax n, TypeDeclSyntax? owner, bool inGeneric)
    {
        if (n.Name == "") return;
        if (inGeneric) Report(Refusal.Declaration("NestedTypeInGenericType", Reason.Semantic), n);
        // Parameters of delegate declarations (out can only be written in method declarations)
        if ((n.Mods & Mods.Delegate) != 0)
        {
            if (n.DelegateParams != null) Params(n.DelegateParams.Params, false);
            return;
        }
        bool generic = inGeneric || n.TypeParams != null && n.TypeParams.Count > 0;
        // An empty primary parameter list of a record struct is a parameterless struct constructor, which tcs does not run (`new R()` is the zero value)
        if (n.Kind == DeclKinds.RecordStruct && n.Positional != null && (n.Positional.Params == null || n.Positional.Params.Count == 0)) Report(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), n);
        if (n.Members == null) return;
        foreach (var m in n.Members) Member(m, n, generic);
    }

    private void Member(MemberSyntax m, TypeDeclSyntax owner, bool inGeneric)
    {
        if (m is TypeDeclSyntax nested)
        {
            TypeDecl(nested, owner, inGeneric);
            return;
        }
        if (m is EnumMemberSyntax) return;
        bool isClass = owner.Kind == DeclKinds.Class || owner.Kind == DeclKinds.RecordClass;
        bool isStruct = owner.Kind == DeclKinds.Struct || owner.Kind == DeclKinds.RecordStruct;
        int mods = Modifiers(m);
        if ((mods & Mods.New) != 0) Report(Refusal.Syntax("NewMemberHiding", Reason.Semantic), m);
        else if ((isClass || isStruct) && !IsToStringOverride(m))
        {
            string inherit = InheritanceModifierName(mods);
            if (inherit != "") Report(Refusal.Syntax(inherit, Reason.Semantic), m);
        }
        if (isStruct && m is CtorSyntax c && (mods & Mods.Static) == 0 && c.Params == null) Report(Refusal.Syntax("StructMember(ConstructorDeclaration)", Reason.Semantic), m);
        // Reject interface fields
        if (owner.Kind == DeclKinds.Interface && m is FieldSyntax) Report(Refusal.Syntax("InterfaceField", Reason.Semantic), m);
        switch (m)
        {
            case FieldSyntax field:
                Attributes(field.Attrs);
                foreach (var v in field.Vars) Walk(v.Init);
                return;
            case PropertySyntax property:
                // Reject interface members with an implementation (default implementations)
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(property)) Report(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), m);
                Walk(property.Get);
                Walk(property.Set);
                Walk(property.Init);
                return;
            case MethodSyntax method:
                Attributes(method.Attrs);
                if (owner.Kind == DeclKinds.Interface && IsDefaultImplementation(method)) Report(Refusal.Syntax("InterfaceDefaultMember", Reason.Semantic), m);
                Params(method.Params, true);
                Walk(method.Body);
                return;
            case CtorSyntax ctor:
                if (ctor.Init != null && ctor.Init.Keyword == "this") Report(Refusal.Syntax("ThisConstructorInitializer", Reason.Semantic), ctor.Init);
                Params(ctor.Params, false);
                Walk(ctor.Body);
                return;
            case OperatorSyntax op:
                if (owner.Kind == DeclKinds.Interface) Report(Refusal.Declaration("InterfaceOperatorDeclaration", Reason.Semantic), m);
                else if (!IsSupportedOperator(op.Op, op.Params == null ? 0 : op.Params.Count)) Report(Refusal.Declaration("OperatorDeclaration(" + op.Op + ")", Reason.Semantic), m);
                Params(op.Params, true);
                Walk(op.Body);
                return;
        }
    }

    // The modifiers written on a member of a type
    private static int Modifiers(MemberSyntax m)
    {
        switch (m)
        {
            case FieldSyntax field: return field.Mods;
            case PropertySyntax property: return property.Mods;
            case MethodSyntax method: return method.Mods;
            case CtorSyntax ctor: return ctor.Mods;
            case OperatorSyntax op: return op.Mods;
        }
        return 0;
    }

    private static bool IsAutoAccessor(AccessorSyntax? acc) => acc == null || acc.Body == null;

    /// <summary>interface の method か property の宣言 m が本体を持つ (既定の実装)。実装する型はそれを実装しなくてよい。</summary>
    public static bool IsDefaultImplementation(Syntax m)
    {
        if (m is MethodSyntax method) return method.Body != null;
        if (m is PropertySyntax property) return !IsAutoAccessor(property.Get) || !IsAutoAccessor(property.Set) || property.Init != null;
        return false;
    }

    // `public override string ToString()` (sealed is an inheritance keyword, so it is not allowed)
    private static bool IsToStringOverride(MemberSyntax m) =>
        m is MethodSyntax method && method.Name == "ToString" && method.Params == null && (method.Mods & Mods.Override) != 0 && (method.Mods & Mods.Sealed) == 0;

    private static string InheritanceModifierName(int mods)
    {
        if ((mods & Mods.Override) != 0) return "OverrideMember";
        if ((mods & Mods.Virtual) != 0) return "VirtualMember";
        if ((mods & Mods.Abstract) != 0) return "AbstractMember";
        if ((mods & Mods.Sealed) != 0) return "SealedMember";
        if ((mods & Mods.Protected) != 0) return "ProtectedMember";
        return "";
    }

    // Operator overloads are only binary + - * / % and unary -
    private static bool IsSupportedOperator(string op, int arity)
    {
        if (arity == 2) return op == "+" || op == "-" || op == "*" || op == "/" || op == "%";
        return arity == 1 && op == "-";
    }

    private void Attributes(List<AttributeSyntax>? attrs)
    {
        if (attrs == null) return;
        foreach (var a in attrs)
        {
            string name = SimpleAttributeName(a.Name);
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

    private void Params(List<ParamSyntax>? ps, bool outAllowed)
    {
        if (ps == null) return;
        foreach (var p in ps)
        {
            if (p.Attrs != null)
            {
                foreach (var a in p.Attrs)
                {
                    string name = SimpleAttributeName(a.Name);
                    if (CallerInfoNames.Contains(name)) Report(Refusal.Syntax("CallerInfoAttribute(" + name + ")", Reason.Semantic), a);
                }
            }
            if ((p.Mods & Mods.Out) != 0 && !outAllowed) Report(Refusal.Syntax("OutParameter", Reason.Semantic), p);
            Walk(p.Default);
        }
    }

    // ---- Statements and expressions ----

    private void Walk(Syntax? n)
    {
        if (n == null) return;
        switch (n)
        {
            case LocalDeclSyntax local:
                foreach (var v in local.Vars) Walk(v.Init);
                return;
            case LambdaSyntax lambda:
                if (lambda.Params != null)
                {
                    foreach (var p in lambda.Params)
                    {
                        if ((p.Mods & Mods.Out) != 0) Report(Refusal.Syntax("OutParameter", Reason.Semantic), p);
                    }
                }
                Walk(lambda.Expr);
                Walk(lambda.Block);
                return;
            case TupleSyntax tuple:
                if (tuple.Elems.Count > 7) Report(Refusal.Syntax("TupleArity", Reason.Semantic), tuple);
                break;
        }
        SyntaxNodes.Each(n, _walk);
    }
}
