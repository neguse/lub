using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsTests;

// The C# compiler of the SDK that runs this, as it compiles a program written in TinyC# (src/tcs-system/tcs-system.props).
sealed class CSharp
{
    // What the compiler misses in a file of a library that stands alone: the other part of a partial method, and the classes of the attributes.
    static bool IsElsewhere(Diagnostic diagnostic, SyntaxTree tree) =>
        diagnostic.Id == "CS8795" || diagnostic.Id == "CS0246" && tree.GetRoot().FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<AttributeListSyntax>() != null;

    static readonly CSharpParseOptions ParseOptions = new(
        LanguageVersionFacts.TryParse("15", out var version) ? version : LanguageVersion.Default, DocumentationMode.Parse);

    readonly CSharpCompilation library;

    public CSharp(string system)
    {
        var props = XDocument.Load(Path.Combine(system, "tcs-system.props"));
        var silent = props.Descendants("NoWarn").Single().Value.Split(';').Where(name => name.StartsWith("CS"));
        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, warningLevel: 9999,
            generalDiagnosticOption: ReportDiagnostic.Error, specificDiagnosticOptions: silent.ToDictionary(name => name, _ => ReportDiagnostic.Suppress));
        var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(path => Path.GetDirectoryName(path) == runtime);
        library = CSharpCompilation.Create("program",
            Directory.GetFiles(system, "*.cs").Concat(Directory.GetFiles(Path.Combine(system, "dotnet"), "*.cs")).Select(path => Read(File.ReadAllText(path), path)),
            assemblies.Select(path => MetadataReference.CreateFromFile(path)), options);
    }

    public static SyntaxTree Read(string text, string path = "") => CSharpSyntaxTree.ParseText(text, ParseOptions, path);

    public static string? FirstSyntaxError(SyntaxTree tree) =>
        tree.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) is { } error ? Show(error) : null;

    // The program of these files and the library.
    public CSharpCompilation With(params IEnumerable<SyntaxTree> trees) => library.AddSyntaxTrees(trees);

    // What the compiler says about one file of a program.
    public static IEnumerable<string> Mistakes(CSharpCompilation program, SyntaxTree tree, bool isLibrary) =>
        program.GetSemanticModel(tree).GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning && !diagnostic.IsSuppressed && !(isLibrary && IsElsewhere(diagnostic, tree)))
            .Select(Show);

    static string Show(Diagnostic diagnostic) => $"line {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}: {diagnostic.Id} {diagnostic.GetMessage()}";
}
