using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TinyCs.Tests.SpecConformance;

internal sealed record SpecDotnetRun(bool Ok, string Output, string? Error);

/// <summary>
/// Differential oracle that runs examples in memory on real .NET to get stdout (C2), on DotnetOracle.
/// The expected values come from a real C# implementation and do not depend on handwritten expected values.
/// </summary>
internal sealed class SpecDotnetExecutor
{
    private static readonly TimeSpan ExecutionTimeout = TimeSpan.FromSeconds(10);

    // As in the classifier, supply the equivalent of SDK ImplicitUsings (assuming the template csproj).
    private const string ImplicitUsingsSource = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    public SpecDotnetRun Run(IReadOnlyList<SpecSourceFile> sources,
        string assemblyName)
    {
        // The examples use the collections of System, so only TinySystem.Linq is added
        var trees = sources
            .Select(source => CSharpSyntaxTree.ParseText(source.Code))
            .Append(CSharpSyntaxTree.ParseText(ImplicitUsingsSource))
            .Append(DotnetOracle.Linq.Value);
        var result = DotnetOracle.Run(trees, SpecConformanceClassifier.FullReferences.Value, OutputKind.ConsoleApplication,
            DotnetOracle.CallEntryPoint, ExecutionTimeout, assemblyName);
        return result.Failure switch
        {
            DotnetOracle.Failure.Compile => new SpecDotnetRun(false, "", $"dotnet emit failed: {string.Join("; ", result.Errors)}"),
            DotnetOracle.Failure.Timeout => new SpecDotnetRun(false, "", $"dotnet execution timed out ({ExecutionTimeout})"),
            DotnetOracle.Failure.Threw => new SpecDotnetRun(false, "", $"dotnet execution threw: {result.Thrown!.GetType().Name}: {result.Thrown.Message}"),
            _ => new SpecDotnetRun(true, result.Output, null),
        };
    }
}
