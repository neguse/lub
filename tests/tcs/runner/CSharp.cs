using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsTests;

// The C# compiler of the SDK that runs this, as it compiles a program written in TinyC# (src/tcs-system/tcs-system.props).
sealed class CSharp
{
    // What the compiler misses in a file of a library that stands alone: the other part of a partial method.
    const string NoOtherPart = "CS8795";

    static readonly CSharpParseOptions ParseOptions = new(
        LanguageVersionFacts.TryParse("15", out var version) ? version : LanguageVersion.Default, DocumentationMode.Parse);

    readonly CSharpCompilation library;

    CSharp(CSharpCompilation library)
    {
        this.library = library;
    }

    public CSharp(string system)
    {
        var props = XDocument.Load(Path.Combine(system, "tcs-system.props"));
        // What stays a warning, C# gives also to what TinyC# allows.
        var silent = new[] { "NoWarn", "WarningsNotAsErrors" }.SelectMany(kind => props.Descendants(kind).Single().Value.Split(';')).Where(name => name.StartsWith("CS"));
        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, warningLevel: 9999,
            generalDiagnosticOption: ReportDiagnostic.Error, specificDiagnosticOptions: silent.ToDictionary(name => name, _ => ReportDiagnostic.Suppress));
        var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(path => Path.GetDirectoryName(path) == runtime);
        library = CSharpCompilation.Create("program",
            Directory.GetFiles(system, "*.cs").Concat(Directory.GetFiles(Path.Combine(system, "dotnet"), "*.cs")).Select(path => Read(File.ReadAllText(path), path)),
            assemblies.Select(path => MetadataReference.CreateFromFile(path)), options);
    }

    public static SyntaxTree Read(string text, string path = "") => CSharpSyntaxTree.ParseText(text, ParseOptions, path, Encoding.UTF8);

    // Whether it has a cast to a tuple, an array or a pointer.
    public static bool CastsToNoName(SyntaxTree tree) =>
        tree.GetRoot().DescendantNodes().OfType<CastExpressionSyntax>().Any(cast => cast.Type is TupleTypeSyntax or ArrayTypeSyntax or PointerTypeSyntax);

    // Whether the bytes from start to end, all of them and no more, are a cast, one in ( ), or a literal.
    public static bool IsCastOrNumber(string text, int start, int end)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        int Characters(int count) => Encoding.UTF8.GetCharCount(bytes, 0, count);
        var span = Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(Characters(start), Characters(end));
        return Read(text).GetRoot().FindToken(span.Start).Parent!.AncestorsAndSelf()
            .Any(node => node.Span == span && node is CastExpressionSyntax or ParenthesizedExpressionSyntax or LiteralExpressionSyntax or PrefixUnaryExpressionSyntax);
    }

    public static string? FirstSyntaxError(SyntaxTree tree) =>
        tree.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) is { } error ? Show(error) : null;

    // With these files in the library as well. The C# of the engine has pointers in it.
    public CSharp And(IEnumerable<SourceText> files) =>
        new(With(files.Select(file => Read(file.Text, file.Path))).WithOptions(library.Options.WithAllowUnsafe(true)));

    // The program of these files and the library.
    public CSharpCompilation With(params IEnumerable<SyntaxTree> trees) => library.AddSyntaxTrees(trees);

    // What the compiler says about one file of a program.
    public static IEnumerable<string> Mistakes(CSharpCompilation program, SyntaxTree tree, bool isLibrary) =>
        program.GetSemanticModel(tree).GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning && !diagnostic.IsSuppressed && !(isLibrary && diagnostic.Id == NoOtherPart))
            .Select(Show);

    // The errors anywhere in the program of these files and the library.
    public IEnumerable<string> Broken(IEnumerable<SyntaxTree> trees) =>
        With(trees).WithOptions(library.Options.WithAllowUnsafe(true)).GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && !diagnostic.IsWarningAsError)
            .Select(diagnostic => $"{Path.GetFileName(diagnostic.Location.SourceTree?.FilePath)} {Show(diagnostic)}");

    // Each thing that the files declare, with each name that stands beside it somewhere: in a member that names the thing, too.
    public IEnumerable<Namesake> Namesakes(SourceText[] files, SourceText[] beside)
    {
        var trees = files.Select(file => Read(file.Text, file.Path)).ToArray();
        var program = With([.. trees, .. beside.Select(file => Read(file.Text, file.Path))]);
        var places = new Dictionary<ISymbol, List<(int File, SyntaxToken Token)>>(SymbolEqualityComparer.Default);
        var names = new Dictionary<SyntaxNode, HashSet<string>>();
        for (var i = 0; i < trees.Length; i++)
        {
            var model = program.GetSemanticModel(trees[i]);
            foreach (var token in trees[i].GetRoot().DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText != "var" && char.IsLetter(token.ValueText[0])))
            {
                if (!names.TryGetValue(MemberWith(token), out var known)) names[MemberWith(token)] = known = [];
                known.Add(token.ValueText);
                if (NamedBy(token, model) is not { } thing || thing.Name != token.ValueText || !thing.Locations.Any(place => trees.Contains(place.SourceTree))) continue;
                if (!places.TryGetValue(thing, out var own)) places[thing] = own = [];
                own.Add((i, token));
            }
        }
        return from pair in places
               from other in pair.Value.Select(place => MemberWith(place.Token)).Distinct().SelectMany(member => names[member]).Distinct()
               where other != pair.Key.Name
               select new Namesake(pair.Key.Name, other, [.. pair.Value.Select(place => (place.File, place.Token.SpanStart))]);
    }

    // The member that the token stands in: not the type of it, whose own are the names in front of its members.
    static SyntaxNode MemberWith(SyntaxToken token) => token.Parent!.AncestorsAndSelf().First(node => node is MemberDeclarationSyntax or CompilationUnitSyntax);

    // What the name in the tree stands for. null where that is nothing that has a name.
    public static ISymbol? NamedBy(SyntaxToken token, SemanticModel model)
    {
        var node = token.Parent!;
        if (node.Parent is NameEqualsSyntax { Parent: UsingDirectiveSyntax declared }) return model.GetDeclaredSymbol(declared);
        if (node is IdentifierNameSyntax name && model.GetAliasInfo(name) is { } alias) return alias;
        var thing = (model.GetDeclaredSymbol(node) ?? model.GetSymbolInfo(node).Symbol)?.OriginalDefinition;
        if (thing is IMethodSymbol { ReducedFrom: { } extension }) return extension.OriginalDefinition;
        // The part of a record struct is a property, too.
        return thing is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } made }
            && made.ContainingType.GetMembers(thing.Name).OfType<IPropertySymbol>().FirstOrDefault() is { } part ? part : thing;
    }

    // Every name in the texts that can be the one of a type, with the type parameters that it stands with: "" or "<A, B>".
    public static Dictionary<string, string> TypeNames(IEnumerable<string> texts)
    {
        var names = new Dictionary<string, string>();
        foreach (var token in texts.SelectMany(text => Read(text).GetRoot().DescendantTokens()))
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || !char.IsUpper(token.ValueText[0])) continue;
            var count = token.Parent is GenericNameSyntax generic ? generic.TypeArgumentList.Arguments.Count : 0;
            if (count > 0) names[token.ValueText] = $"<{string.Join(", ", Enumerable.Range(0, count).Select(i => $"A{i}"))}>";
            else names.TryAdd(token.ValueText, "");
        }
        return names;
    }

    // The types that the texts declare in the namespace.
    public static string[] DeclaredIn(string space, IEnumerable<string> texts) => texts
        .SelectMany(text => Read(text).GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
        .Where(one => one.Name.ToString() == space)
        .SelectMany(one => one.Members.OfType<BaseTypeDeclarationSyntax>().Select(type => type.Identifier.ValueText))
        .Distinct().ToArray();

    // What has the mark [Initial]: a type by its name, a method as Type.Method.
    public static string[] MarkedInitial(IEnumerable<string> texts) => texts
        .SelectMany(text => Read(text).GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
        .Where(one => one.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => attribute.Name.ToString() == "Initial"))
        .Select(one => one is TypeDeclarationSyntax type ? NameOf(type) : $"{NameOf((TypeDeclarationSyntax)one.Parent!)}.{((MethodDeclarationSyntax)one).Identifier.ValueText}")
        .ToArray();

    static string NameOf(TypeDeclarationSyntax type) => $"{type.Identifier.ValueText}{type.TypeParameterList}";

    static string Show(Diagnostic diagnostic) => $"line {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}: {diagnostic.Id} {diagnostic.GetMessage()}";
}

// A thing of a program, whose name stands at these places (the number of the file, and of the character in it), and a name that something else has.
record Namesake(string Name, string Other, (int File, int At)[] Places)
{
    // The files in which the thing has the other name.
    public SourceText[] In(SourceText[] files) =>
        [.. files.Select((file, number) => file with
        {
            Text = Places.Where(place => place.File == number).OrderByDescending(place => place.At)
                .Aggregate(file.Text, (text, place) => $"{text[..place.At]}{Other}{text[(place.At + Name.Length)..]}")
        })];
}
