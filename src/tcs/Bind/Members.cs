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
        return members;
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
            var number = NumberOf(syntax.Name.Text);
            field.Number = number;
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
    int NumberOf(string name)
    {
        if (Type.FieldNumbers.GetOrNull(name) is { } known) return known;
        var number = Type.FieldNumbers.Count;
        Type.FieldNumbers[name] = number;
        return number;
    }

    // ---- Methods. In the library several can have one name, when only the kinds of numbers differ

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
        if (before.Count > 0 && ByName.GetOrNull(method.Name) is MethodMember && AreForNumbers(before[0], declared) && !before.Any(other => HasSameTypes(other, declared)))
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

    bool AreForNumbers(DeclaredMethod one, DeclaredMethod other) =>
        Head.IsLibrary && one.Method is { } a && other.Method is { } b && a.Kind == b.Kind && a.OwnVariables == b.OwnVariables
        && Alike.All(a.Parameters, b.Parameters, (x, y) => AreAlike(x.Type, y.Type));

    bool AreAlike(TypeId one, TypeId other)
    {
        if (one == other || Numbers.KindOf(one) != null && Numbers.KindOf(other) != null) return true;
        return Table.Of(one) switch
        {
            Declared a => Table.Of(other) is Declared b && a.Type == b.Type && AreAllAlike(a.Arguments, b.Arguments),
            Maybe a => Table.Of(other) is Maybe b && AreAlike(a.Of, b.Of),
            Callable a => Table.Of(other) is Callable b && AreAlike(a.Result, b.Result) && AreAllAlike(a.Parameters, b.Parameters),
            _ => false,
        };
    }

    bool AreAllAlike(List<TypeId> ones, List<TypeId> others) => Alike.All(ones, others, (one, other) => AreAlike(one, other));

    // The narrower kinds of numbers come first, so that the first method that takes the arguments is the right one.
    void Insert(List<DeclaredMethod> before, DeclaredMethod declared, Method method)
    {
        var width = WidthOf(method);
        var at = 0;
        while (at < before.Count && before[at].Method is { } other && WidthOf(other) <= width) at++;
        before.Insert(at, declared);
    }

    int WidthOf(Method method) => method.Parameters.Sum(parameter => WidthIn(parameter.Type));

    int WidthIn(TypeId type)
    {
        if (Numbers.KindOf(type) is { } kind) return kind switch { NumberKind.Byte => 1, NumberKind.Int => 2, NumberKind.Long => 3, NumberKind.Float => 4, NumberKind.Double => 5 };
        return Table.Of(type) switch
        {
            Declared x => x.Arguments.Sum(argument => WidthIn(argument)),
            Maybe x => WidthIn(x.Of),
            Callable x => WidthIn(x.Result) + x.Parameters.Sum(parameter => WidthIn(parameter)),
            _ => 0,
        };
    }
}
