using Common;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// The first step: which types there are, and which one a name means in a file. It looks at the heads of the declarations only.
class Names
{
    public required TypeTable Table;
    public required Facts Facts;
    public List<FileNames> Files = [];
    public List<DeclaredType?> Types = []; // by TypeNumber; null for one that only somebody has asked for
    public List<DeclaredType> InOrder = []; // those that are there now, in the order of the text
    public bool HasOtherTypes = false; // whether this time one has come, gone or changed its place among the others
    public bool HasOtherHeads = false; // whether one that was in the program has gone or is declared in another way
    public List<Error> Errors = [];
    // By namespace and by name. The namespace "" holds the types that stand outside of any.
    Dictionary<string, Dictionary<string, TypeNumber>> spaces = [];
    Dictionary<string, FileScope> scopes = [];
    HashSet<string> others = []; // the names that can mean something else since the last time

    // Takes the files over. `touched` gets every type of which something may be different: its source stands in a file that was read again, or it
    // is there no more.
    public void Update(List<Parsed> files, List<DeclaredType> touched)
    {
        HasOtherTypes = false;
        HasOtherHeads = false;
        List<int> changed = [];
        for (var i = 0; i < files.Count; i++)
            if (i >= Files.Count || Files[i].Parsed.Syntax != files[i].Syntax) changed.Add(i);
        var isSame = Errors.Count == 0 && changed.All(i => i < Files.Count && HasSameHeads(Files[i].Parsed, files[i]));
        foreach (var i in changed)
        {
            if (i < Files.Count) Files[i].Take(files[i]);
            else Files.Add(new FileNames { Parsed = files[i], Before = "", Scope = ScopeOf(files[i]) });
        }
        foreach (var i in changed) Touch(Files[i].Types, touched);
        if (isSame) return;
        // One type away or a new one can change what a name means in any file.
        HasOtherTypes = true;
        var before = Types.Select(type => type is { } one ? one.Sources : []);
        Declare();
        foreach (var i in changed) Touch(Files[i].Types, touched);
        for (var i = 0; i < Types.Count; i++)
            if (Types[i] is { } type && !Alike.All(i < before.Count ? before[i] : [], type.Sources, (one, other) => one.File == other.File)) Touch([type], touched);
        foreach (var (_, scope) in scopes.Pairs()) scope.Refresh(others);
    }

    // The declarations have been compared with what stood in the files before.
    public void Settle()
    {
        foreach (var file in Files) file.Settle();
    }

    static void Touch(List<DeclaredType?> types, List<DeclaredType> touched)
    {
        foreach (var type in types)
            if (type is { } one && !one.IsTouched)
            {
                one.IsTouched = true;
                touched.Add(one);
            }
    }

    static bool HasSameHeads(Parsed one, Parsed other) =>
        one.IsLibrary == other.IsLibrary && SpaceOf(one) == SpaceOf(other) && Alike.All(one.Syntax.Usings, other.Syntax.Usings, (a, b) => a.Text == b.Text)
        && Alike.All(one.Syntax.Types, other.Syntax.Types, (a, b) => IsSameHead(a, b));

    static bool IsSameHead(Declaration one, Declaration other)
    {
        var a = HeadingOf(one);
        var b = HeadingOf(other);
        return a.Name.Text == b.Name.Text && KindOf(one) == KindOf(other) && IsStatic(one) == IsStatic(other) && IsPart(one) == IsPart(other)
            && a.IsInternal == b.IsInternal && a.IsForInitial == b.IsForInitial
            && Alike.All(a.Parameters, b.Parameters, (x, y) => x.Name.Text == y.Name.Text && x.Constraint == y.Constraint);
    }

    public static string SpaceOf(Parsed file) => file.Syntax.Namespace is { } own ? own.Text : "";

    // ---- All types anew

    void Declare()
    {
        Errors = [];
        others = [];
        var before = spaces;
        spaces = [("", [])];
        foreach (var type in InOrder) type.Sources = [];
        InOrder = [];
        foreach (var file in Files)
        {
            var space = SpaceOf(file.Parsed);
            if (!spaces.ContainsKey(space)) spaces[space] = [];
            file.SetScope(ScopeOf(file.Parsed));
        }
        for (var i = 0; i < Files.Count; i++) DeclareFile(i);
        AskNamespaces();
        foreach (var type in Types)
            if (type is { } one) SetHead(one);
        AddOthers(before, spaces);
        AddOthers(spaces, before);
    }

    // The names in `ones` that are not there in `rest` or stand for another type. A namespace is a name too.
    void AddOthers(Dictionary<string, Dictionary<string, TypeNumber>> ones, Dictionary<string, Dictionary<string, TypeNumber>> rest)
    {
        foreach (var (space, types) in ones.Pairs())
        {
            var there = rest.GetOrNull(space) ?? [];
            if (!rest.ContainsKey(space)) others.Add(space);
            foreach (var (name, type) in types.Pairs())
                if (there.GetOrNull(name) != type) others.Add(name);
        }
    }

    void DeclareFile(int number)
    {
        var file = Files[number];
        var syntax = file.Parsed.Syntax;
        if (syntax.Namespace is { } own && WhyNotNamespace(own.Text, file.Parsed.IsLibrary) is { } why) Errors.Add(new Error(own.At, why));
        HashSet<string> used = [];
        foreach (var use in syntax.Usings)
        {
            if (!spaces.ContainsKey(use.Text)) Errors.Add(new Error(use.At, $"there is no namespace {use.Text}"));
            else if (used.Contains(use.Text)) Errors.Add(new Error(use.At, $"there is already a using {use.Text}"));
            used.Add(use.Text);
        }
        file.Types = [];
        for (var i = 0; i < syntax.Types.Count; i++) file.Types.Add(DeclaredOrNull(file, new DeclaredAt(number, i)));
    }

    DeclaredType? DeclaredOrNull(FileNames file, DeclaredAt at)
    {
        var declaration = file.Parsed.Syntax.Types[at.Index];
        var heading = HeadingOf(declaration);
        var name = heading.Name.Text;
        var space = file.Scope.Namespace;
        if (Reserved.IsType(name)) return Refused(heading.Name.At, $"{name} is a name that C# gives by itself; give the type another one");
        if (spaces[space].GetOrNull(name) is { } there && Types[there.Number] is { } first)
        {
            var other = DeclarationOf(first.Sources[0]);
            if (!IsPart(declaration) || !IsPart(other)) return Refused(heading.Name.At, $"there is already a type {name}");
            if (heading.IsInternal != HeadingOf(other).IsInternal) return Refused(heading.Name.At, $"one part of {name} is internal, so all of them are");
            first.Sources.Add(at);
            return first;
        }
        if (IsOfNet(name)) return Refused(heading.Name.At, $"{name} is a namespace of .NET; give the type another name");
        var type = TypeOf(Table.Named(space, name, heading.Parameters.Count), space);
        spaces[space][name] = type.Number;
        type.Sources = [at];
        InOrder.Add(type);
        return type;
    }

    DeclaredType? Refused(Place at, string text)
    {
        Errors.Add(new Error(at, text));
        return null;
    }

    // A type that comes back is the one that it was.
    DeclaredType TypeOf(TypeNumber number, string space)
    {
        while (Types.Count <= number.Number) Types.Add(null);
        if (Types[number.Number] is { } known) return known;
        var type = new DeclaredType { Number = number, Space = space, Facts = Facts.Of(number) };
        Types[number.Number] = type;
        return type;
    }

    void SetHead(DeclaredType type)
    {
        var before = type.Head;
        type.Head = type.Sources.Count == 0 ? null : HeadOf(type);
        if (!type.Facts.Head.Set(type.Head)) return;
        others.Add(Table.NameOf(type.Number));
        if (before != null && type.IsUsed) HasOtherHeads = true;
    }

    TypeHead HeadOf(DeclaredType type)
    {
        var declaration = DeclarationOf(type.Sources[0]);
        var heading = HeadingOf(declaration);
        List<TypeId> variables = [];
        foreach (var parameter in heading.Parameters) variables.Add(Table.MakeVariable(variables.Count, parameter.Name.Text, parameter.Constraint));
        return new TypeHead(KindOf(declaration), IsStatic(declaration), Files[type.Sources[0].File].Parsed.IsLibrary, heading.IsInternal,
            type.Sources.Any(source => HeadingOf(DeclarationOf(source)).IsForInitial), Table.MakeDeclared(type.Number, variables), variables);
    }

    public Declaration DeclarationOf(DeclaredAt at) => Files[at.File].Parsed.Syntax.Types[at.Index];

    // The text of a declaration from its name on, up to the name of the next one. What stands in front of its name is in its head.
    public Place PlaceOf(DeclaredAt at)
    {
        var file = Files[at.File].Parsed;
        var types = file.Syntax.Types;
        var end = at.Index + 1 < types.Count ? HeadingOf(types[at.Index + 1]).Name.At.Start : file.Text.ByteCount();
        return new Place(at.File, HeadingOf(types[at.Index]).Name.At.Start, end);
    }

    // A namespace and a type of one name would stand in each other's way. The writer of a game can change only what is not of a library.
    void AskNamespaces()
    {
        Dictionary<string, DeclaredType> types = [];
        foreach (var type in InOrder) types[Table.NameOf(type.Number)] = type;
        HashSet<string> said = [];
        foreach (var file in Files)
            if (file.Parsed.Syntax.Namespace is { } own && types.GetOrNull(own.Text) is { } type && !said.Contains(own.Text))
            {
                said.Add(own.Text);
                Errors.Add(file.Parsed.IsLibrary && !Files[type.Sources[0].File].Parsed.IsLibrary
                    ? new Error(HeadingOf(DeclarationOf(type.Sources[0])).Name.At, $"there is a namespace {own.Text} too; give the type another name")
                    : new Error(own.At, $"there is a type {own.Text} too; give the namespace or the type another name"));
            }
    }

    string? WhyNotNamespace(string name, bool isOfLibrary)
    {
        if (IsOfNet(name)) return $"{name} belongs to .NET; give the namespace another name";
        return !isOfLibrary && Files.Any(file => file.Parsed.IsLibrary && SpaceOf(file.Parsed) == name) ? $"{name} is the namespace of a library; give this one another name" : null;
    }

    static bool IsStatic(Declaration declaration) => declaration is ClassDeclaration d && d.IsStatic;
    static bool IsPart(Declaration declaration) => declaration is ClassDeclaration d && d.IsPart;

    public static Heading HeadingOf(Declaration declaration) => declaration switch
    {
        ClassDeclaration d => d.Heading,
        ValueDeclaration d => d.Heading,
        UnionDeclaration d => d.Heading,
        EnumDeclaration d => d.Heading,
        InterfaceDeclaration d => d.Heading,
    };

    static TypeKind KindOf(Declaration declaration) => declaration switch
    {
        ClassDeclaration => TypeKind.Class,
        ValueDeclaration => TypeKind.Value,
        UnionDeclaration => TypeKind.Union,
        EnumDeclaration => TypeKind.Enum,
        InterfaceDeclaration => TypeKind.Interface,
    };

    // ---- What a name means

    // Files with the same namespace and the same usings have one.
    FileScope ScopeOf(Parsed file)
    {
        var isClosed = file.IsLibrary && SpaceOf(file) != "";
        List<string> uses = isClosed ? [] : [Known.Library];
        foreach (var use in file.Syntax.Usings)
            if (!uses.Contains(use.Text)) uses.Add(use.Text);
        var key = $"{(file.IsLibrary ? "library " : "")}{SpaceOf(file)}:{uses.Join(",")}";
        if (scopes.GetOrNull(key) is { } known) return known;
        var scope = FileScope.Make(this, SpaceOf(file), uses, file.IsLibrary);
        scopes[key] = scope;
        return scope;
    }

    bool IsNamespace(string name) => name != "" && spaces.ContainsKey(name) || IsOfNet(name);
    // The namespaces that .NET brings, which every program can see.
    static bool IsOfNet(string name) => name == "System" || name == "Microsoft";

    public TypeByName Find(FileScope from, string name)
    {
        var found = FindAny(from, name);
        return found is TypeNumber type && Types[type.Number] is { } declared && declared.Head is { } head && head.IsInternal && !from.IsLibrary
            ? new UnclearType($"{name} is a name that only the library uses; take another one")
            : found;
    }

    // The order of C#: the own namespace, then outside of any namespace, where also the namespaces themselves are names, then what is used.
    // A using behind the namespace, as in a library file, comes before what is outside; there tcs does not look at all.
    TypeByName FindAny(FileScope from, string name)
    {
        if (InNamespace(from.Namespace, name) is { } own) return own;
        if (!from.IsClosed())
        {
            if (InNamespace("", name) is { } outside) return outside;
            if (IsNamespace(name)) return new UnclearType($"{name} is a namespace, and it hides a type of that name");
        }
        TypeNumber? found = null;
        foreach (var use in from.Uses)
            if (use != from.Namespace && InNamespace(use, name) is { } used)
            {
                if (found is { } other) return new UnclearType($"{name} is {Table.WholeNameOf(other)} or {Table.WholeNameOf(used)}");
                found = used;
            }
        return found is { } only ? only : new NoType();
    }

    public TypeNumber? InNamespace(string space, string name) => spaces.GetOrNull(space) is { } types ? types.GetOrNull(name) : null;
}

class FileNames
{
    public required Parsed Parsed;
    public required string Before; // the text to which the readings of the declarations belong
    public required FileScope Scope;
    public bool HasOtherScope = false;
    bool hasMistakes = false; // whether there was something in the text, now or before, that could not be read
    public List<DeclaredType?> Types = []; // in the order of the syntax; null for one that can not be

    public void Take(Parsed now)
    {
        Before = Parsed.Text;
        hasMistakes = Parsed.Errors.Count > 0 || now.Errors.Count > 0;
        Parsed = now;
    }

    public void SetScope(FileScope now)
    {
        if (Scope != now) HasOtherScope = true;
        Scope = now;
    }

    public void Settle()
    {
        Before = Parsed.Text;
        HasOtherScope = false;
    }

    // Whether the text at `now` is the one that stood at `before`, and still means the same names. Around a mistake the same text can be read in another way.
    public bool SaysTheSame(Place before, Place now)
    {
        var size = now.End - now.Start;
        return !HasOtherScope && !hasMistakes && before.File == now.File && before.End - before.Start == size && Before.Slice(before.Start, size) == Parsed.Text.Slice(now.Start, size);
    }
}

// What decides which type a name means in a file: its namespace and the ones it uses. A game always uses TinySystem.
class FileScope
{
    public required string Namespace;
    public required List<string> Uses;
    public required bool IsLibrary;
    Names? names = null;
    Dictionary<string, NameFact> found = [];

    public static FileScope Make(Names names, string space, List<string> uses, bool isLibrary)
    {
        var scope = new FileScope { Namespace = space, Uses = uses, IsLibrary = isLibrary };
        scope.names = names;
        return scope;
    }

    public TypeByName Find(string name, Reading reading)
    {
        if (found.GetOrNull(name) is { } known) return known.For(reading);
        var fact = new NameFact { };
        found[name] = fact;
        if (names is { } all) fact.Set(all.Find(this, name));
        return fact.For(reading);
    }

    public void Refresh(HashSet<string> others)
    {
        if (names is not { } all) return;
        foreach (var name in others.Items())
            if (found.GetOrNull(name) is { } fact) fact.Set(all.Find(this, name));
    }

    // A library file with a namespace. It does not look outside of any namespace, where the types of a game stand.
    public bool IsClosed() => IsLibrary && Namespace != "";

    // The namespaces in which an extension method is looked for, one step after the other.
    public List<List<string>> Levels()
    {
        var used = Uses.Where(use => use != Namespace);
        if (IsClosed()) return [[Namespace], used];
        return Namespace == "" ? [[""], used] : [[Namespace], [""], used];
    }
}

// The names that the language knows without a declaration.
static class Known
{
    public const string Library = "TinySystem";
    public const string Inside = "TinyInside"; // what only the library uses
    // The interface of the engine whose classes are games.
    public const string Engine = "Lub";
    public const string Game = "IGame";
    public const string Exception = "Exception";
    public const string Enum = "Enum";
    public const string Func = "Func";

    public static bool IsKnown(string name) => name == Exception || name == Enum || name == Func;
    public static bool IsOfLibrary(string space) => space == Library || space == Inside;
}
