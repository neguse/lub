using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace TcsSpec;

// A program of tests/tcs: a file of accept/, or a case of a file of refuse/ or standard/. A program of a library may use the forms that only a
// library may.
record Example(string Name, string Text, bool IsLibrary)
{
    // As tests/tcs/runner takes a case: with a line that says which error it gives, it is refused.
    public bool IsRefused => Text.Contains("//!");
    public string Title => Name[(Name.IndexOf(": ") + 2)..];
}

// What a program uses of the lists of the C# compiler.
record Uses(HashSet<string> SyntaxKinds, HashSet<string> Features, HashSet<string> ConversionKinds, HashSet<string> BoundKinds)
{
    public Uses() : this([], [], [], []) { }
}

// The same for several programs, each item with the first one that uses it.
record Users(Dictionary<string, string> SyntaxKinds, Dictionary<string, string> Features, Dictionary<string, string> ConversionKinds, Dictionary<string, string> BoundKinds);

// The examples of tests/tcs, compiled together with src/tcs-system as a game is compiled.
sealed class Examples
{
    const string CaseMark = "//----";
    const string Program = "example";

    // A partial method of a library has its body in a file that is not here.
    const string NoBody = "CS8795";

    static readonly LanguageVersion Current = LanguageVersion.CSharp15;
    const int Threads = 4;

    readonly string system;
    // The sources of the library, as a game has them. A program compiled with these is compiled as a game is.
    readonly CSharpCompilation library;
    // The library as an assembly, once for all versions: the older ones do not read its sources, and only what they say of the program counts.
    readonly CSharpCompilation withLibrary;
    // A feature is seen where the compiler of the version before it says that it is missing.
    readonly LanguageVersion[] versions = [.. Compiler.Features.Values.Select(Before).Distinct()];

    public Examples(string root)
    {
        system = Path.Combine(root, "src", "tcs-system");
        var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(path => Path.GetDirectoryName(path) == runtime);
        // What stays a warning, C# gives also to what TinyC# allows.
        var props = XDocument.Load(Path.Combine(system, "tcs-system.props"));
        var silent = new[] { "NoWarn", "WarningsNotAsErrors" }.SelectMany(kind => props.Descendants(kind).Single().Value.Split(';')).Where(id => id.StartsWith("CS"));
        var empty = CSharpCompilation.Create(Program, [], assemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, warningLevel: 9999, allowUnsafe: true, concurrentBuild: false,
            specificDiagnosticOptions: silent.ToDictionary(id => id, _ => ReportDiagnostic.Suppress)));
        library = empty.AddSyntaxTrees(Sources().Select(path => Read(File.ReadAllText(path), path, Current)));
        using var image = new MemoryStream();
        var emitted = library.WithAssemblyName("library").AddSyntaxTrees(Read($"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{Program}\")]", "", Current))
            .Emit(image, options: new EmitOptions(metadataOnly: true));
        if (!emitted.Success) throw new InvalidOperationException($"src/tcs-system does not compile: {emitted.Diagnostics.First(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)}");
        withLibrary = empty.AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
    }

    SemanticModel Compile(SyntaxTree tree, LanguageVersion version) => withLibrary.AddSyntaxTrees(tree, Read("global using TinySystem;", "", version)).GetSemanticModel(tree);

    public static Example[] Accepted(string root) =>
        [.. Files(root, "accept").Select(path => new Example(Path.GetFileName(path), File.ReadAllText(path), path.EndsWith(".ref.cs")))];

    // Only the cases of the specification. The files beside them hold text that is no C#, and on some of it the C# compiler does not come to an end.
    public static Example[] Refused(string root) => [.. Files(root, "refuse").Where(path => Path.GetFileName(path).StartsWith("spec-")).SelectMany(path => Cases(path, File.ReadAllLines(path)))];

    // Those that say with the title which clauses of the standard they show: `12.8.17.2, 15.11: an object is made with { }`.
    public static Example[] OfStandard(string root) => [.. Files(root, "standard").SelectMany(path => Cases(path, File.ReadAllLines(path)))];

    static IEnumerable<string> Files(string root, string folder) => Directory.GetFiles(Path.Combine(root, "tests", "tcs", folder), "*.cs").Order(StringComparer.Ordinal);

    static IEnumerable<Example> Cases(string path, string[] lines)
    {
        var starts = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(CaseMark)).ToArray();
        foreach (var (start, end) in starts.Zip([.. starts.Skip(1), lines.Length]))
            yield return new($"{Path.GetFileName(path)}: {lines[start][CaseMark.Length..].Trim()}", string.Join('\n', lines[start..end]), path.EndsWith(".ref.cs"));
    }

    // Everything that the compiler has to say against the programs.
    public IEnumerable<string> Complaints(Example[] examples) => examples.AsParallel().AsOrdered().WithDegreeOfParallelism(Threads).SelectMany(Complaints);

    IEnumerable<string> Complaints(Example example)
    {
        var tree = Read(example.Text, example.Name, Current);
        return library.AddSyntaxTrees(tree).GetSemanticModel(tree).GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning && !diagnostic.IsSuppressed && !(example.IsLibrary && diagnostic.Id == NoBody))
            .Select(diagnostic => $"{example.Name}({diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}): {diagnostic.Id} {diagnostic.GetMessage()}");
    }

    // What the programs use, all together.
    public Users UsersOf(Example[] examples)
    {
        (Example Example, Uses Uses)[] all = [.. examples.AsParallel().AsOrdered().WithDegreeOfParallelism(Threads).Select(example => (example, UsesOf(example)))];
        return new(First(uses => uses.SyntaxKinds), First(uses => uses.Features), First(uses => uses.ConversionKinds), First(uses => uses.BoundKinds));

        Dictionary<string, string> First(Func<Uses, HashSet<string>> itemsOf)
        {
            var first = new Dictionary<string, string>();
            foreach (var (example, uses) in all)
                foreach (var item in itemsOf(uses)) first.TryAdd(item, example.Name);
            return first;
        }
    }

    Uses UsesOf(Example example)
    {
        var uses = new Uses();
        var trees = versions.Union(Compiler.Features.Values).ToDictionary(version => version, version => Read(example.Text, example.Name, version));
        var current = Compile(trees[Current], Current);
        FindKinds(current, uses);
        var wrong = current.GetDiagnostics().Select(diagnostic => (diagnostic.Id, diagnostic.Location.SourceSpan)).ToHashSet();
        foreach (var version in versions)
            foreach (var diagnostic in Compile(trees[version], version).GetDiagnostics())
                uses.Features.UnionWith(MissingIn(version, diagnostic, trees, wrong));
        return uses;
    }

    // The features that came right behind this version, when the compiler says that one of them is missing here.
    static IEnumerable<string> MissingIn(LanguageVersion version, Diagnostic diagnostic, Dictionary<LanguageVersion, SyntaxTree> trees, HashSet<(string, TextSpan)> wrong)
    {
        var place = diagnostic.Location.SourceSpan;
        var named = Compiler.FeaturesIn(diagnostic).Where(IsNext);
        // An older version reads some of what came later as something else, and then names a feature that nobody used
        foreach (var feature in named)
            if (IsReadAlike(trees[Current], trees[Compiler.Features[feature]], place)) yield return feature;
        if (Compiler.OwnMessages.TryGetValue(diagnostic.Id, out var told) && !wrong.Contains((diagnostic.Id, place)))
            foreach (var feature in told.Where(IsNext)) yield return feature;

        bool IsNext(string feature) => Before(Compiler.Features[feature]) == version;
    }

    static void FindKinds(SemanticModel model, Uses uses)
    {
        foreach (var item in model.SyntaxTree.GetRoot().DescendantNodesAndTokensAndSelf(descendIntoTrivia: true))
        {
            if (!item.IsMissing) uses.SyntaxKinds.Add(item.Kind().ToString());
            if (item.IsToken) foreach (var trivia in item.GetLeadingTrivia().Concat(item.GetTrailingTrivia())) uses.SyntaxKinds.Add(trivia.Kind().ToString());
            if (item.AsNode() is ExpressionSyntax expression) uses.ConversionKinds.Add(Compiler.KindOf(model.GetConversion(expression)));
            // The compiler asks for this feature only when it looks for the start of a program
            if (item.AsNode() is MethodDeclarationSyntax { Identifier.Text: "Main" } start && start.Modifiers.Any(SyntaxKind.AsyncKeyword)) uses.Features.Add("AsyncMain");
        }
        foreach (var node in Compiler.BoundNodes(model))
        {
            uses.BoundKinds.Add(Compiler.KindOf(node));
            if (Compiler.ConversionOf(node) is { } conversion) uses.ConversionKinds.Add(conversion);
        }
        foreach (var (feature, kind) in Compiler.OwnKinds)
            if (uses.SyntaxKinds.Contains(kind) || uses.ConversionKinds.Contains(kind)) uses.Features.Add(feature);
    }

    static bool IsReadAlike(SyntaxTree a, SyntaxTree b, TextSpan place) => Around(a, place).SequenceEqual(Around(b, place));

    static IEnumerable<(SyntaxKind, TextSpan)> Around(SyntaxTree tree, TextSpan place) => tree.GetRoot().FindNode(place).AncestorsAndSelf().Select(node => (node.Kind(), node.Span));

    static LanguageVersion Before(LanguageVersion version) =>
        Enum.GetValues<LanguageVersion>().Where(other => other < version && other != LanguageVersion.Default && other <= Current).DefaultIfEmpty(version).Max();

    IEnumerable<string> Sources() => Directory.GetFiles(system, "*.cs").Concat(Directory.GetFiles(Path.Combine(system, "dotnet"), "*.cs"));

    static SyntaxTree Read(string text, string path, LanguageVersion version) => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(version, DocumentationMode.None), path);
}
