using Common;
using Parse;
using Syntax;

namespace LubGen;

// The declarations as the outputs need them: every type name looked up, and only what crosses to C.

abstract record Use; // a type where it is used
sealed record NumberUse(string Name) : Use; // bool, byte, int, long, float, double
sealed record StringUse : Use;
sealed record NamedUse(ApiType Type) : Use;
sealed record MaybeUse(Use Of) : Use;
sealed record ListUse(Use Of) : Use;
sealed record FuncUse(IReadOnlyList<Use> Parameters, Use Result) : Use;
sealed record TupleUse(IReadOnlyList<ApiMember> Elements) : Use;
sealed record GenericUse(string Name) : Use; // the T of a method

sealed record ApiMember(string Name, Use Type);

enum Kind { Enum, Value, Class, Union }

sealed class ApiType(string name, string space, Kind kind)
{
    public string Name => name;
    public string Space => space;
    public Kind Kind => kind;
    public List<ApiMember> Members = []; // the parts, the fields or the cases
    public List<(string Name, int Number)> Numbers = []; // of an enum

    // A value made of numbers alone lies in memory the same way in C, in the VM and on .NET, so it goes across as it is.
    public bool IsPlain => kind == Kind.Enum || kind == Kind.Value && Members.All(member => Api.IsPlain(member.Type));
}

sealed record ApiFunction(string Space, string Owner, string Name, ApiType? Self, IReadOnlyList<ApiMember> Parameters, Use? Result, string? TypeParameter,
    Signature Written)
{
    public string Where => $"{Owner}.{Name}";
}

sealed class Api
{
    public List<ApiType> Types = []; // each behind the ones it is made of
    public List<ApiFunction> Functions = [];
    public List<(string Path, FileSyntax Syntax, TinySystem.List<int> Lines)> Files = [];

    public static bool IsPlain(Use use) => use is NumberUse || use is NamedUse { Type.IsPlain: true };

    public static Api Read(IEnumerable<(string Path, string Shown)> files)
    {
        var api = new Api();
        var errors = new List<string>();
        foreach (var (path, shown) in files)
        {
            var parsed = Parser.Parse(api.Files.Count, new SourceFile(shown, File.ReadAllText(path), true));
            foreach (var error in parsed.Errors) errors.Add($"{shown}({Line(parsed.File.LineStarts, error.At)}): {error.Text}");
            api.Files.Add((shown, parsed.Syntax, parsed.File.LineStarts));
        }
        if (errors.Count > 0) throw new Mistake(string.Join("\n", errors));
        new Reader(api).Read();
        return api;
    }

    public static int Line(TinySystem.List<int> starts, Place at)
    {
        var line = 0;
        while (line < starts.Count && starts[line] <= at.Start) line++;
        return line;
    }
}

sealed class Mistake(string text) : System.Exception(text);

// Looks the names up. Only the types that a function takes or gives are kept.
sealed class Reader(Api api)
{
    readonly Dictionary<string, (string Space, Declaration Declaration)> declared = [];
    readonly Dictionary<string, ApiType> made = [];

    public void Read()
    {
        foreach (var (_, file, _) in api.Files)
            foreach (var type in file.Types)
                declared[Head(type).Name.Text] = (file.Namespace is { } space ? space.Text : "", type);
        foreach (var (space, type) in declared.Values.ToList())
        {
            var (methods, self) = type switch
            {
                ClassDeclaration { IsStatic: true } x => (x.Methods, false),
                ValueDeclaration x => (x.Methods, true),
                _ => ([], false),
            };
            foreach (var method in methods)
                if (method.Body is NoBody) api.Functions.Add(Function(space, Head(type).Name.Text, self && method.Kind != MethodKind.Static, method.Signature));
        }
        foreach (var function in api.Functions)
            foreach (var parameter in function.Parameters)
                if (parameter.Type is MaybeUse { Of: ListUse }) throw new Mistake($"{function.Where}: a list is empty, not missing");
    }

    static Heading Head(Declaration declaration) => declaration switch
    {
        ClassDeclaration x => x.Heading,
        ValueDeclaration x => x.Heading,
        UnionDeclaration x => x.Heading,
        EnumDeclaration x => x.Heading,
        InterfaceDeclaration x => x.Heading,
    };

    ApiFunction Function(string space, string owner, bool isInstance, Signature signature)
    {
        var generic = signature.TypeParameters.Count > 0 ? signature.TypeParameters[0].Name.Text : null;
        return new ApiFunction(space, owner, signature.Name.Text, isInstance ? Type(owner) : null,
            [.. Each(signature.Parameters).Select(parameter => new ApiMember(parameter.Name.Text, Look(parameter.Type, generic)))],
            signature.Result is { } result ? Look(result, generic) : null, generic, signature);
    }

    static IEnumerable<T> Each<T>(TinySystem.List<T> items)
    {
        foreach (var item in items) yield return item;
    }

    Use Look(TypeSyntax type, string? generic) => type.Form switch
    {
        MaybeType x => new MaybeUse(Look(x.Of, generic)),
        TupleType x => new TupleUse([.. Each(x.Elements).Select(element => new ApiMember(element.Name.Text, Look(element.Type, generic)))]),
        NamedType { Name: "bool" or "byte" or "int" or "long" or "float" or "double" } x => new NumberUse(x.Name),
        NamedType { Name: "string" } => new StringUse(),
        NamedType { Name: "List" } x => new ListUse(Look(x.Arguments[0], generic)),
        NamedType { Name: "Func" } x => new FuncUse([.. Each(x.Arguments).SkipLast(1).Select(one => Look(one, generic))], Look(x.Arguments[x.Arguments.Count - 1], generic)),
        NamedType x when x.Name == generic => new GenericUse(x.Name),
        NamedType x => new NamedUse(Type(x.Name)),
    };

    ApiType Type(string name)
    {
        if (made.TryGetValue(name, out var known)) return api.Types.Contains(known) ? known : throw new Mistake($"{name} is made of itself, which C can not hold");
        if (!declared.TryGetValue(name, out var found)) throw new Mistake($"there is no type {name}");
        var type = new ApiType(name, found.Space, found.Declaration switch
        {
            EnumDeclaration => Kind.Enum,
            ValueDeclaration => Kind.Value,
            ClassDeclaration => Kind.Class,
            UnionDeclaration => Kind.Union,
            InterfaceDeclaration => throw new Mistake($"{name}: an interface does not cross to C"),
        });
        made[name] = type;
        switch (found.Declaration)
        {
            case EnumDeclaration x:
                var next = 0;
                foreach (var member in x.Members)
                {
                    if (member.Number is { } number) next = Number(number);
                    type.Numbers.Add((member.Name.Text, next++));
                }
                break;
            case ValueDeclaration x:
                foreach (var part in x.Parts) type.Members.Add(new ApiMember(part.Name.Text, Look(part.Type, null)));
                break;
            case ClassDeclaration x:
                foreach (var field in x.Fields)
                    if (field.Kind == FieldKind.Instance) type.Members.Add(new ApiMember(field.Name.Text, Look(field.Type, null)));
                break;
            case UnionDeclaration x:
                foreach (var one in x.Cases)
                {
                    var use = Look(one, null);
                    type.Members.Add(new ApiMember(CaseName(use), use));
                }
                break;
        }
        api.Types.Add(type);
        return type;
    }

    static string CaseName(Use use) => use switch
    {
        NumberUse x => char.ToUpperInvariant(x.Name[0]) + x.Name[1..],
        NamedUse x => x.Type.Name,
        StringUse => "String",
        ListUse x => CaseName(x.Of) + "List",
        _ => throw new Mistake("this type can not be a case"),
    };

    static int Number(ExpressionSyntax expression) => expression.Form switch
    {
        NumberSyntax x => x.Text.StartsWith("0x") ? Convert.ToInt32(x.Text, 16) : int.Parse(x.Text),
        UnarySyntax { Operator: UnaryOperator.Minus } x => -Number(x.Of),
        _ => throw new Mistake("the number of a name in an enum is written as a number"),
    };
}
