using System.Text.Encodings.Web;
using System.Text.Json;
using Common;
using Syntax;

namespace LubGen;

// web/gen/lub-api-docs.json: every declaration with its text, which web/scripts/gen-api-docs.mjs makes into the pages of the site.
// A static class is a page. A type belongs to the first page whose functions reach it, the rest to the page of the game itself.
sealed class Docs
{
    sealed record Entry(string Kind, string Path, string Name, string Module, string File, string Doc, List<Member> Members, bool? IsEnum);
    sealed record Member(string Name, string Kind, string Signature, string Doc);
    sealed record Module(string Name, string File, List<Entry> Types);

    readonly Api api;
    readonly byte[][] texts; // a Place counts bytes
    readonly Dictionary<string, (Declaration Declaration, int File)> declared = [];

    Docs(Api api, byte[][] texts)
    {
        this.api = api;
        this.texts = texts;
        for (var i = 0; i < api.Files.Count; i++)
            foreach (var type in api.Files[i].Syntax.Types) declared[Head(type).Name.Text] = (type, i);
    }

    public static string Write(Api api, byte[][] texts) => new Docs(api, texts).Write();

    string Write()
    {
        var pages = declared.Values.Where(one => one.Declaration is ClassDeclaration { IsStatic: true }).ToList();
        var modules = new List<Module>();
        var taken = new HashSet<string>();
        foreach (var (page, file) in pages)
        {
            var name = Head(page).Name.Text;
            var module = $"{api.Files[file].Syntax.Namespace?.Text}.{name}";
            taken.Add(name);
            modules.Add(new Module(name, Where(page, file), [Of(page, file, module)]));
        }
        var all = new List<(string Name, string Module)>();
        foreach (var (page, i) in pages.Select((page, i) => (page, i)))
        {
            var module = modules[i].Types[0].Module;
            var waiting = new Queue<string>(Reached(page.Declaration));
            while (waiting.TryDequeue(out var name))
            {
                if (!declared.TryGetValue(name, out var found) || !taken.Add(name)) continue;
                modules[i].Types.Add(Of(found.Declaration, found.File, module));
                foreach (var next in Reached(found.Declaration)) waiting.Enqueue(next);
            }
        }
        var rest = declared.Where(one => !taken.Contains(one.Key)).Select(one => Of(one.Value.Declaration, one.Value.File, "Lub")).ToList();
        modules.Insert(0, new Module("Lub", rest[0].File, rest));
        foreach (var module in modules)
        {
            // In the order in which they are declared, behind the page itself
            var order = declared.Keys.Select((name, i) => (name, i)).ToDictionary(one => one.name, one => one.i);
            var first = module.Name == "Lub" ? 0 : 1;
            module.Types.Sort(first, module.Types.Count - first, Comparer<Entry>.Create((a, b) => order[a.Name].CompareTo(order[b.Name])));
        }
        var json = new
        {
            source = api.Files[0].Path,
            packages = new[]
            {
                new
                {
                    name = "lub",
                    modules = modules.Select(module => new { module = module.Types[0].Module, package = "lub", name = module.Name, file = module.File, types = module.Types }),
                },
            },
        };
        return JsonSerializer.Serialize(json, new JsonSerializerOptions
        {
            WriteIndented = true, IndentSize = 2, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, NewLine = "\n",
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        }) + "\n";
    }

    static Heading Head(Declaration declaration) => declaration switch
    {
        ClassDeclaration x => x.Heading,
        ValueDeclaration x => x.Heading,
        UnionDeclaration x => x.Heading,
        EnumDeclaration x => x.Heading,
        InterfaceDeclaration x => x.Heading,
    };

    string Where(Declaration declaration, int file) => $"{api.Files[file].Path}#L{Api.Line(api.Files[file].Lines, Head(declaration).Name.At)}";

    // What stands in the source from one place to another, on one line.
    string Written(Place from, Place to) => string.Join(' ', System.Text.Encoding.UTF8.GetString(texts[from.File][from.Start..to.End]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace("( ", "(");

    Entry Of(Declaration declaration, int file, string module)
    {
        var head = Head(declaration);
        var members = new List<Member>();
        var kind = "class";
        switch (declaration)
        {
            case EnumDeclaration x:
                kind = "enum";
                var number = 0;
                foreach (var one in x.Members)
                {
                    if (one.Number is { } written && int.TryParse(Written(written.At, written.At), out var given)) number = given;
                    members.Add(new Member(one.Name.Text, "ctor", $"{one.Name.Text} = {number++}", one.Doc));
                }
                break;
            case UnionDeclaration x:
                kind = "union";
                foreach (var one in x.Cases) members.Add(new Member(Type(one), "ctor", Type(one), ""));
                Rest(members, x.Fields, x.Methods);
                break;
            case ValueDeclaration x:
                kind = "struct";
                foreach (var part in x.Parts) members.Add(new Member(part.Name.Text, "field", Parameter(part), ""));
                Rest(members, x.Fields, x.Methods);
                break;
            case ClassDeclaration x: Rest(members, x.Fields, x.Methods); break;
            case InterfaceDeclaration x:
                kind = "interface";
                foreach (var one in x.Methods) members.Add(new Member(one.Name.Text, "method", Method(one, false), one.Doc));
                break;
        }
        var space = api.Files[file].Syntax.Namespace?.Text;
        return new Entry(kind, declaration is ClassDeclaration { IsStatic: true } ? $"{space}.{head.Name.Text}" : head.Name.Text, head.Name.Text, module, Where(declaration, file), head.Doc,
            members, declaration is EnumDeclaration ? true : null);
    }

    void Rest(List<Member> members, TinySystem.List<FieldDeclaration> fields, TinySystem.List<MethodDeclaration> methods)
    {
        foreach (var field in fields)
        {
            if (field.Access != Access.Public) continue;
            var before = field.Kind switch { FieldKind.Const => "const ", FieldKind.Static or FieldKind.StaticReadonly => "static ", _ => field.Initial is null ? "required " : "" };
            var after = field.Initial is { } initial ? $" = {Written(initial.At, initial.At)}" : "";
            members.Add(new Member(field.Name.Text, field.Kind == FieldKind.Instance ? "field" : "var", $"{before}{Type(field.Type)} {field.Name.Text}{after}", field.Doc));
        }
        foreach (var method in methods)
        {
            if (method.Access != Access.Public || method.Kind == MethodKind.Operator) continue;
            members.Add(new Member(method.Signature.Name.Text, "method", Method(method.Signature, method.Kind != MethodKind.Instance), method.Signature.Doc));
        }
    }

    string Method(Signature method, bool isStatic)
    {
        var generic = method.TypeParameters.Count == 0 ? "" : $"<{method.TypeParameters[0].Name.Text}>";
        var parameters = new List<string>();
        foreach (var one in method.Parameters) parameters.Add(Parameter(one));
        return $"{(isStatic ? "static " : "")}{(method.Result is { } result ? Type(result) : "void")} {method.Name.Text}{generic}({string.Join(", ", parameters)})";
    }

    string Parameter(ParameterSyntax parameter) =>
        $"{Type(parameter.Type)} {parameter.Name.Text}{(parameter.Default is { } value ? $" = {Written(value.At, value.At)}" : "")}";

    static string Type(TypeSyntax type)
    {
        switch (type.Form)
        {
            case MaybeType x: return Type(x.Of) + "?";
            case NamedType x:
                var arguments = new List<string>();
                foreach (var one in x.Arguments) arguments.Add(Type(one));
                return arguments.Count == 0 ? x.Name : $"{x.Name}<{string.Join(", ", arguments)}>";
            case TupleType x:
                var elements = new List<string>();
                foreach (var one in x.Elements) elements.Add($"{Type(one.Type)} {one.Name.Text}");
                return $"({string.Join(", ", elements)})";
            default: throw new Mistake("this is not a type");
        }
    }

    // The names of the types that a declaration speaks of.
    static IEnumerable<string> Reached(Declaration declaration)
    {
        var types = new List<TypeSyntax>();
        void Fields(TinySystem.List<FieldDeclaration> fields) { foreach (var one in fields) types.Add(one.Type); }
        void Parameters(TinySystem.List<ParameterSyntax> parameters) { foreach (var one in parameters) types.Add(one.Type); }
        void Methods(TinySystem.List<MethodDeclaration> methods)
        {
            foreach (var one in methods)
            {
                Parameters(one.Signature.Parameters);
                if (one.Signature.Result is { } result) types.Add(result);
            }
        }
        switch (declaration)
        {
            case ClassDeclaration x: Fields(x.Fields); Methods(x.Methods); break;
            case ValueDeclaration x: Parameters(x.Parts); Methods(x.Methods); break;
            case UnionDeclaration x: foreach (var one in x.Cases) types.Add(one); break;
        }
        var names = new List<string>();
        void Add(TypeSyntax type)
        {
            switch (type.Form)
            {
                case MaybeType x: Add(x.Of); break;
                case TupleType x: foreach (var one in x.Elements) Add(one.Type); break;
                case NamedType x:
                    names.Add(x.Name);
                    foreach (var one in x.Arguments) Add(one);
                    break;
            }
        }
        foreach (var type in types) Add(type);
        return names;
    }
}
