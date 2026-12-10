using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace TinyCs.Analyzers.Tests;

// Projects that put host stubs in Compile for IDE type checking mark them TinyCsRef="true" and expose that metadata,
// so the analyzer reads them as --ref declarations (the same input as `tcs check`) instead of user source
public partial class TinyCsComplianceAnalyzerTests
{
    [Fact]
    public async Task CsTestsProject_MarksStubAsRefAndReportsNoTcsDiagnostics()
    {
        var root = RepoRoot();
        var propsPath = Path.Combine(root, "tests", "cs", "Directory.Build.props");
        var refPaths = ReadCompileRefPaths(propsPath, Path.Combine(root, "tests", "cs"), root);

        Assert.Contains(Path.GetFullPath(Path.Combine(root, "cs-lib", "lub_stub.cs")), refPaths);

        var sources = Directory.GetFiles(Path.Combine(root, "tests", "cs"), "*.cs")
            .Concat(Directory.GetFiles(Path.Combine(root, "cs-lib"), "*.cs", SearchOption.AllDirectories))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var diagnostics = await AnalyzeProjectTreesAsync(sources, refPaths);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task LiderProject_MarksStubsAsRefAndReportsNoTcsDiagnostics()
    {
        var root = RepoRoot();
        var liderDir = Path.Combine(root, "lider", "src");
        var csprojPath = Path.Combine(liderDir, "Lider.csproj");
        var refPaths = ReadCompileRefPaths(csprojPath, liderDir, root);

        Assert.Contains(Path.GetFullPath(Path.Combine(root, "cs-lib", "lub_stub.cs")), refPaths);
        foreach (var refFile in Directory.GetFiles(liderDir, "*.ref.cs", SearchOption.AllDirectories))
            Assert.Contains(Path.GetFullPath(refFile), refPaths);

        var sources = Directory.GetFiles(liderDir, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Concat(Directory.GetFiles(Path.Combine(root, "cs-lib"), "*.cs", SearchOption.AllDirectories))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var diagnostics = await AnalyzeProjectTreesAsync(sources, refPaths);
        Assert.Empty(diagnostics);
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "tcs.slnx")))
            dir = Path.GetDirectoryName(dir)
                ?? throw new InvalidOperationException("tcs.slnx not found");
        return dir;
    }

    private static HashSet<string> ReadCompileRefPaths(string projectFile, string projectDir, string lubRoot)
    {
        var doc = XDocument.Load(projectFile);
        bool visible = doc.Descendants("CompilerVisibleItemMetadata").Any(e =>
            string.Equals((string?)e.Attribute("Include"), "Compile", StringComparison.Ordinal)
            && string.Equals((string?)e.Attribute("MetadataName"), "TinyCsRef", StringComparison.Ordinal));
        if (!visible)
            return [];

        var refs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var compile in doc.Descendants("Compile"))
        {
            if (!string.Equals((string?)compile.Attribute("TinyCsRef"), "true", StringComparison.OrdinalIgnoreCase))
                continue;
            var spec = (string?)compile.Attribute("Include") ?? (string?)compile.Attribute("Update");
            if (string.IsNullOrEmpty(spec))
                continue;
            var expanded = spec
                .Replace("$(LubRoot)", lubRoot, StringComparison.Ordinal)
                .Replace("$(MSBuildThisFileDirectory)", projectDir + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                .Replace('/', Path.DirectorySeparatorChar);
            if (expanded == "**" + Path.DirectorySeparatorChar + "*.ref.cs")
            {
                foreach (var f in Directory.GetFiles(projectDir, "*.ref.cs", SearchOption.AllDirectories))
                    refs.Add(Path.GetFullPath(f));
            }
            else if (expanded == "*.ref.cs")
            {
                foreach (var f in Directory.GetFiles(projectDir, "*.ref.cs", SearchOption.TopDirectoryOnly))
                    refs.Add(Path.GetFullPath(f));
            }
            else
            {
                refs.Add(Path.GetFullPath(Path.Combine(projectDir, expanded)));
            }
        }
        return refs;
    }

    private static readonly Lazy<MetadataReference> TinySystemReference = new(() =>
    {
        var root = RepoRoot();
        var sysDir = Path.Combine(root, "src", "tcs-system");
        var excluded = new HashSet<string>(StringComparer.Ordinal) { "Collections.cs", "Linq.cs", "ValueTuple.cs" };
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var trees = Directory.GetFiles(sysDir, "*.cs")
            .Where(p => !excluded.Contains(Path.GetFileName(p)))
            .Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), parseOptions, path: p))
            .Append(CSharpSyntaxTree.ParseText("global using System;\n", parseOptions));
        var trusted = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(
            "tcs-system-test",
            trees,
            trusted,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        return MetadataReference.CreateFromImage(ms.ToArray());
    });

    private static async Task<IReadOnlyList<Diagnostic>> AnalyzeProjectTreesAsync(
        IEnumerable<string> sourcePaths,
        HashSet<string> refPaths)
    {
        var root = RepoRoot();
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var trees = new List<SyntaxTree>();
        var refTrees = new HashSet<SyntaxTree>();
        foreach (var path in sourcePaths)
        {
            var tree = CSharpSyntaxTree.ParseText(await File.ReadAllTextAsync(path), parseOptions, path: path);
            trees.Add(tree);
            if (refPaths.Contains(path))
                refTrees.Add(tree);
        }
        trees.Add(LinqTree.Value.WithRootAndOptions(LinqTree.Value.GetRoot(), parseOptions));
        var collectionsPath = Path.Combine(root, "src", "tcs-system", "Collections.cs");
        trees.Add(CSharpSyntaxTree.ParseText(await File.ReadAllTextAsync(collectionsPath), parseOptions, path: collectionsPath));
        // tcs-system.props maps Math / MathF to TinySystem.Math
        trees.Add(CSharpSyntaxTree.ParseText(
            "global using Math = global::TinySystem.Math;\nglobal using MathF = global::TinySystem.Math;\n",
            parseOptions, path: "tcs-system.GlobalUsings.g.cs"));

        var trusted = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .Append(TinySystemReference.Value);
        var compilation = CSharpCompilation.Create(
            "ProjectAnalyzerCheck",
            trees,
            trusted,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TinyCsComplianceAnalyzer());
        var options = new AnalyzerOptions([], new CompileRefOptions(refTrees));
        return (await compilation.WithAnalyzers(analyzers, options).GetAnalyzerDiagnosticsAsync())
            .OrderBy(d => d.Location.SourceTree?.FilePath, StringComparer.Ordinal)
            .ThenBy(d => d.Location.GetLineSpan().StartLinePosition.Line)
            .ToArray();
    }

    private sealed class CompileRefOptions(HashSet<SyntaxTree> refTrees) : AnalyzerConfigOptionsProvider
    {
        private static readonly Values CompileRef = new(new() { ["build_metadata.Compile.TinyCsRef"] = "true" });

        public override AnalyzerConfigOptions GlobalOptions => Values.Empty;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) =>
            refTrees.Contains(tree) ? CompileRef : Values.Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Values.Empty;
    }
}
