using Common;
using Layers;
using Syntax;

namespace Bind;

// The first step: which types there are, and which one a name means in a file. It looks at the heads of the declarations only.
class Names
{
    public required List<DeclaredType> Types;
    // By namespace and by name. The namespace "" holds the types that stand outside of any.
    public required Dictionary<string, Dictionary<string, TypeNumber>> Namespaces;
    public required List<FileNames> Files;
    public required LibraryTypes Library;
}

// The types of the library that the language treats in a way of its own.
record struct LibraryTypes(TypeNumber? List, TypeNumber? Dictionary, TypeNumber? HashSet, TypeNumber? Queue, TypeNumber? Grid);

// A declared type, by its place in Names.Types.
record struct TypeNumber(int Number);

// Sources: where it is written. Only a static class of the library stands in several files.
record struct DeclaredType(string Name, string WholeName, Heading Heading, Declaration Declaration, List<DeclaredAt> Sources, bool IsLibrary);
record struct DeclaredAt(int File, Declaration Declaration);

// The namespace of a file and the ones it uses. A game always uses TinySystem.
// IsClosed: a library file with a namespace. It does not look outside of any namespace, where the types of a game stand.
record struct FileNames(string Namespace, List<string> Uses, bool IsLibrary)
{
    public bool IsClosed() => IsLibrary && Namespace != "";
}

// What a name means as a type.
union TypeByName(TypeNumber, NoType, UnclearType);
record struct NoType();
record struct UnclearType(string Why);

static class NameTable
{
    public const string Library = "TinySystem";

    public static Names Make(List<Parsed> files, List<Error> errors)
    {
        var names = new Names { Types = [], Namespaces = [("", [])], Files = [], Library = new LibraryTypes(null, null, null, null, null) };
        foreach (var file in files)
        {
            var space = file.Syntax.Namespace is { } own ? own.Text : "";
            if (!names.Namespaces.ContainsKey(space)) names.Namespaces[space] = [];
            names.Files.Add(new FileNames(space, UsesOf(file.Syntax, file.IsLibrary && space != ""), file.IsLibrary));
        }
        foreach (var file in files)
        {
            if (!file.IsLibrary && file.Syntax.Namespace is { } own && WhyNotNamespace(names, own.Text) is { } why) errors.Add(new Error(own.At, why));
            foreach (var use in file.Syntax.Usings)
                if (!names.Namespaces.ContainsKey(use.Text)) errors.Add(new Error(use.At, $"there is no namespace {use.Text}"));
            foreach (var declaration in file.Syntax.Types) Declare(names, file, declaration, errors);
        }
        AskNamespaces(names, files, errors);
        names.Library = new LibraryTypes(
            InNamespace(names, Library, "List"), InNamespace(names, Library, "Dictionary"), InNamespace(names, Library, "HashSet"),
            InNamespace(names, Library, "Queue"), InNamespace(names, Library, "Grid"));
        return names;
    }

    // A namespace and a type of one name would stand in each other's way.
    static void AskNamespaces(Names names, List<Parsed> files, List<Error> errors)
    {
        HashSet<string> types = [];
        foreach (var type in names.Types) types.Add(type.Name);
        HashSet<string> said = [];
        foreach (var file in files)
            if (file.Syntax.Namespace is { } own && types.Contains(own.Text) && !said.Contains(own.Text))
            {
                said.Add(own.Text);
                errors.Add(new Error(own.At, $"there is a type {own.Text} too; give the namespace or the type another name"));
            }
    }

    static string? WhyNotNamespace(Names names, string name)
    {
        if (IsOfNet(name)) return $"{name} belongs to .NET; give the namespace another name";
        for (var i = 0; i < names.Files.Count; i++)
            if (names.Files[i].IsLibrary && names.Files[i].Namespace == name) return $"{name} is the namespace of a library; give this one another name";
        return null;
    }

    static List<string> UsesOf(FileSyntax file, bool isClosed)
    {
        List<string> uses = isClosed ? [] : [Library];
        foreach (var use in file.Usings)
            if (!uses.Contains(use.Text)) uses.Add(use.Text);
        return uses;
    }

    static void Declare(Names names, Parsed file, Declaration declaration, List<Error> errors)
    {
        var heading = HeadingOf(declaration);
        var name = heading.Name.Text;
        var space = names.Files[file.Syntax.File].Namespace;
        if (Known.IsKnown(name)) errors.Add(new Error(heading.Name.At, $"{name} is a name of the language; give the type another one"));
        else if (names.Namespaces[space].GetOrNull(name) is { } there)
        {
            if (file.IsLibrary && names.Types[there.Number].IsLibrary && IsStatic(declaration) && IsStatic(names.Types[there.Number].Declaration))
                names.Types[there.Number].Sources.Add(new DeclaredAt(file.Syntax.File, declaration));
            else errors.Add(new Error(heading.Name.At, $"there is already a type {name}"));
        }
        else if (IsOfNet(name)) errors.Add(new Error(heading.Name.At, $"{name} is a namespace of .NET; give the type another name"));
        else
        {
            names.Namespaces[space][name] = new TypeNumber(names.Types.Count);
            var whole = space == "" ? name : $"{space}.{name}";
            names.Types.Add(new DeclaredType(name, whole, heading, declaration, [new DeclaredAt(file.Syntax.File, declaration)], file.IsLibrary));
        }
    }

    static bool IsStatic(Declaration declaration) => declaration is ClassDeclaration d && d.IsStatic;

    public static Heading HeadingOf(Declaration declaration) => declaration switch
    {
        ClassDeclaration d => d.Heading,
        ValueDeclaration d => d.Heading,
        UnionDeclaration d => d.Heading,
        EnumDeclaration d => d.Heading,
        InterfaceDeclaration d => d.Heading,
    };

    static bool IsNamespace(Names names, string name) => name != "" && names.Namespaces.ContainsKey(name) || IsOfNet(name);
    // The namespaces that .NET brings, which every program can see.
    static bool IsOfNet(string name) => name == "System" || name == "Microsoft";

    public static TypeByName Find(Names names, int file, string name)
    {
        var from = names.Files[file];
        var found = FindAny(names, from, name);
        return found is TypeNumber type && names.Types[type.Number].Heading.IsInternal && !from.IsLibrary
            ? new UnclearType($"{name} is a name that only the library uses; take another one")
            : found;
    }

    // The order of C#: the own namespace, then outside of any namespace, where also the namespaces themselves are names, then what is used.
    // A using behind the namespace, as in a library file, comes before what is outside; there tcs does not look at all.
    static TypeByName FindAny(Names names, FileNames from, string name)
    {
        if (InNamespace(names, from.Namespace, name) is { } own) return own;
        if (!from.IsClosed())
        {
            if (InNamespace(names, "", name) is { } outside) return outside;
            if (IsNamespace(names, name)) return new UnclearType($"{name} is a namespace, and it hides a type of that name");
        }
        TypeNumber? found = null;
        foreach (var use in from.Uses)
            if (use != from.Namespace && InNamespace(names, use, name) is { } used)
            {
                if (found is { } other) return new UnclearType($"{name} is {names.Types[other.Number].WholeName} or {names.Types[used.Number].WholeName}");
                found = used;
            }
        return found is { } only ? only : new NoType();
    }

    static TypeNumber? InNamespace(Names names, string space, string name) =>
        names.Namespaces.GetOrNull(space) is { } types ? types.GetOrNull(name) : null;
}

// The names that the language knows without a declaration.
static class Known
{
    public const string Exception = "Exception";
    public const string Enum = "Enum";
    public const string Func = "Func";

    public static bool IsKnown(string name) => name == Exception || name == Enum || name == Func;
}
