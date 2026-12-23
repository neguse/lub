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

    // Where the nodes of this kind stand, in bytes: each place once.
    public static IEnumerable<Span> PlacesOf<T>(string text) where T : SyntaxNode =>
        Read(text).GetRoot().DescendantNodes().OfType<T>().Select(node => node.Span).Distinct().Select(at => InBytes(text, at));

    // Each statement with each value in it that stands in none of the statements inside.
    public static IEnumerable<(Span Statement, Span Value)> ValuesInStatements(string text) =>
        from value in Read(text).GetRoot().DescendantNodes().OfType<ExpressionSyntax>()
        let statement = value.FirstAncestorOrSelf<StatementSyntax>()
        where statement != null && value is not TypeSyntax
        select (InBytes(text, statement.Span), InBytes(text, value.Span));

    static Span InBytes(string text, Microsoft.CodeAnalysis.Text.TextSpan at) => new(Encoding.UTF8.GetByteCount(text.AsSpan(0, at.Start)), Encoding.UTF8.GetByteCount(text.AsSpan(0, at.End)));

    // Whether it has a cast to a tuple, an array or a pointer.
    public static bool CastsToNoName(SyntaxTree tree) =>
        tree.GetRoot().DescendantNodes().OfType<CastExpressionSyntax>().Any(cast => cast.Type is TupleTypeSyntax or ArrayTypeSyntax or PointerTypeSyntax);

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
