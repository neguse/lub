using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// All members of one type, seen together: what each name means in it, and what is wrong because of another one.
class Members
{
    public required TypeTable Table;
    public required DeclaredType Type;
    public required TypeHead Head;
    public List<Error> Errors = [];
    public Dictionary<string, Member> ByName = [];
    public List<InstanceField> Fields = [];
    public List<string> Required = [];
    public List<StaticNumber> Statics = [];
    public List<Method> Asked = []; // of an interface
    public List<string> Extensions = [];
    public bool HasOperators = false;
    Dictionary<string, List<DeclaredMethod>> methods = [];

    public static Members Of(TypeTable table, DeclaredType type, TypeHead head)
    {
        var members = new Members { Table = table, Type = type, Head = head };
        foreach (var error in type.Misfits) members.Errors.Add(error);
        switch (type.Content)
        {
            case ValueContent x:
                for (var i = 0; i < x.Parts.Count; i++) members.Add(type.PartNames[i], new PartMember(i, x.Parts[i].Type));
                break;
            case EnumContent x:
                foreach (var name in x.Names) members.ByName[name.Name] = new EnumNameMember(name.Number);
                break;
            default: break;
        }
        foreach (var field in type.Fields) members.AddField(field);
        foreach (var method in type.Methods)
            if (method.Method is { } made) members.AddMethod(method, made);
        foreach (var method in type.Methods) members.AskVariables(method.Syntax.Signature.TypeParameters);
        return members;
    }

    // In the method C# would find the type parameter under that name, and never the member.
    void AskVariables(List<TypeParameter> variables)
    {
        var type = Table.NameOf(Type.Number);
        foreach (var variable in variables)
        {
            var name = variable.Name.Text;
            if (name == type) Wrong(variable.Name.At, $"{name} is the name of the type itself");
            else if (ByName.ContainsKey(name)) Wrong(variable.Name.At, $"{name} is a member of {type}");
        }
    }

    void Wrong(Place at, string text)
    {
        Errors.Add(new Error(at, text));
    }

    void Add(Name name, Member member)
    {
        var type = Table.NameOf(Type.Number);
        if (Reserved.IsMember(name.Text, Head.Kind)) Wrong(name.At, $"{name.Text} is a name that C# gives by itself; take another one");
        else if (name.Text == type) Wrong(name.At, $"{name.Text} is the name of the type itself");
        else if (ByName.ContainsKey(name.Text) || Head.Variables.Any(variable => Table.Show(variable) == name.Text)) Wrong(name.At, $"there is already {Words.A(name.Text)} in {type}");
        else ByName[name.Text] = member;
    }

    // ---- Fields

    void AddField(DeclaredField field)
    {
        var syntax = field.Syntax;
        if (syntax.Kind == FieldKind.Instance)
        {
            var number = NumberOf(field);
            Add(syntax.Name, new FieldMember(number, field.Type, syntax.Access));
            Fields.Add(new InstanceField(syntax.Name.Text, number, field.Type, syntax.Access, syntax.Initial == null));
            if (syntax.Initial == null) Required.Add(syntax.Name.Text);
            return;
        }
        // Parse has said that something is missing.
        if (syntax.Initial == null) return;
        if (syntax.Kind == FieldKind.Const)
        {
            if (field.Value is { } value) Add(syntax.Name, new ConstMember(value.Number, field.Type, syntax.Access));
            return;
        }
        if (field.Static is not { } one) return;
        Add(syntax.Name, new StaticMember(one, field.Type, syntax.Access, syntax.Kind == FieldKind.StaticReadonly));
        Statics.Add(one);
    }

    // A field keeps its number, and that of one that is gone is given to nobody else.
    int NumberOf(DeclaredField field)
    {
        if (field.Number < 0)
        {
            field.Number = Type.FieldCount;
            Type.FieldCount++;
        }
        return field.Number;
    }

    // ---- Methods. In the library several can have one name, when they need no object and only a kind of number differs

    void AddMethod(DeclaredMethod declared, Method method)
    {
        var name = declared.Syntax.Signature.Name;
        if (method.Asked != null) Asked.Add(method);
        if (method.Kind == MethodKind.Extension && method.Parameters.Count > 0 && !Extensions.Contains(method.Name)) Extensions.Add(method.Name);
        if (!methods.ContainsKey(method.Name)) methods[method.Name] = [];
        var before = methods[method.Name];
        if (method.Kind == MethodKind.Operator)
        {
            HasOperators = true;
            if (before.Any(other => HasSameTypes(other, declared))) Wrong(name.At, $"there is already a {method.Name} for these types");
            before.Add(declared);
            // The sign of an operator is no name that anything else can have.
            ByName[method.Name] = new MethodMember(MethodsOf(before));
            return;
        }
        if (Head.IsLibrary && before.Count > 0 && ByName.GetOrNull(method.Name) is MethodMember && before.All(other => other.Method is { } made && AreForNumbers(made, method)))
        {
            Insert(before, declared, method);
            ByName[method.Name] = new MethodMember(MethodsOf(before));
            return;
        }
        Add(name, new MethodMember([method]));
        if (before.Count == 0) before.Add(declared);
    }

    static List<Method> MethodsOf(List<DeclaredMethod> declared)
    {
        List<Method> methods = [];
        foreach (var one in declared)
            if (one.Method is { } method) methods.Add(method);
        return methods;
    }

    static bool HasSameTypes(DeclaredMethod one, DeclaredMethod other) => Alike.Types(one.BareTypes, other.BareTypes);

    // Whether the second is the first with one kind of number in the place of another. Then the first of them that takes the arguments is the one
    // that C# takes too, whatever the call: with two kinds that change in different ways, neither would be the narrower one.
    bool AreForNumbers(Method one, Method other)
    {
        if (one.Kind == MethodKind.Instance || one.Kind != other.Kind || one.Access != other.Access) return false;
        if (one.OwnVariables != other.OwnVariables || one.Parameters.Count != other.Parameters.Count) return false;
        NumberKind? kind = null;
        NumberKind? otherKind = null;
        for (var i = 0; i < one.Parameters.Count; i++)
        {
            var a = one.Parameters[i];
            var b = other.Parameters[i];
            if (a.Name != b.Name || (a.Default == null) != (b.Default == null)) return false;
            if (a.Type == b.Type) continue;
            // What stands in front of the point does not change into another kind.
            if (one.Kind == MethodKind.Extension && i == 0) return false;
            if (KindOf(a.Type) is not { } x || KindOf(b.Type) is not { } y || !HasSameBesides(a.Type, b.Type)) return false;
            if (kind is { } before && before != x || otherKind is { } otherBefore && otherBefore != y) return false;
            kind = x;
            otherKind = y;
        }
        return kind != null;
    }

    // The kind of number that a parameter takes, or that its Func gives. Not byte: C# reads the 1 of F(1) as an int also where a byte would do.
    NumberKind? KindOf(TypeId type)
    {
        var number = Table.Of(type) is Callable func ? func.Result : type;
        return Numbers.KindOf(number) is { } kind && kind != NumberKind.Byte ? kind : null;
    }

    bool HasSameBesides(TypeId one, TypeId other) =>
        Table.Of(one) is Callable a ? Table.Of(other) is Callable b && Alike.Types(a.Parameters, b.Parameters) : Table.Of(other) is not Callable;

    // The narrower kinds come first.
    void Insert(List<DeclaredMethod> before, DeclaredMethod declared, Method method)
    {
        var at = 0;
        while (at < before.Count && before[at].Method is { } other && IsWider(method, other)) at++;
        before.Insert(at, declared);
    }

    bool IsWider(Method one, Method other)
    {
        for (var i = 0; i < one.Parameters.Count; i++)
            if (KindOf(one.Parameters[i].Type) is { } kind && KindOf(other.Parameters[i].Type) is { } otherKind && kind != otherKind) return kind > otherKind;
        return false;
    }
}
