using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TinyCs.Backends.Tests;

// The generators of the fuzz sweeps: the sweep over every path is FuzzDifferentialTests, and the hot reload sweep is in VmReloadTests
public class FuzzGeneratorTests
{
    [Fact]
    public void Generator_ProducesSwitchExpressionsAndStructCallsInsideExpressions()
    {
        var roots = Enumerable.Range(0, 500)
            .Select(seed => CSharpSyntaxTree.ParseText(new FuzzGenerator(seed).Generate()).GetRoot())
            .ToArray();
        Assert.True(roots.Any(root => root.DescendantNodes().OfType<SwitchExpressionSyntax>()
            .Any(s => s.Arms.Any(a => a.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NumericLiteralExpression)))),
            "No integer switch expression was generated.");
        Assert.True(roots.Any(root =>
        {
            var methods = root.DescendantNodes().OfType<StructDeclarationSyntax>()
                .SelectMany(s => s.Members.OfType<MethodDeclarationSyntax>())
                .Select(m => m.Identifier.ValueText).ToHashSet();
            return root.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
                call.Expression is MemberAccessExpressionSyntax member && methods.Contains(member.Name.Identifier.ValueText)
                && call.Ancestors().Any(n => n is BinaryExpressionSyntax or ConditionalExpressionSyntax));
        }), "No struct method call inside a compound expression was generated.");
    }

    [Fact]
    public void Generator_IsDeterministicPerSeed()
    {
        var first = new FuzzGenerator(42).Generate();
        var second = new FuzzGenerator(42).Generate();
        var different = new FuzzGenerator(43).Generate();

        Assert.Equal(first, second);
        Assert.NotEqual(first, different);
    }

    // Safety net that detects dead grammar branches (never generated from any seed)
    [Fact]
    public void Generator_CoversExtendedGrammar()
    {
        var corpus = string.Join("\n", Enumerable.Range(0, 200)
            .Select(seed => new FuzzGenerator(seed).Generate()));

        Assert.Contains(".RuneSubstring(", corpus);
        Assert.Contains(".ToUpper()", corpus);
        Assert.Contains(".Contains(", corpus);
        Assert.Contains(".IndexOf(", corpus);
        Assert.Contains(".Length", corpus);
        Assert.Contains("$\"", corpus);
        Assert.Contains("static int F", corpus);
        Assert.Contains("static string F", corpus);
        Assert.Contains("static bool F", corpus);
        Assert.Contains("while (", corpus);
        Assert.Contains("switch", corpus);
        Assert.Contains("foreach (var ", corpus);
        Assert.Contains("break;", corpus);
        Assert.Contains("continue;", corpus);
        Assert.Contains("Dictionary<", corpus);
        Assert.Contains(".ContainsKey(", corpus);
        Assert.Contains(".TryGetValue(", corpus);
        Assert.Contains(".Sort()", corpus);
        Assert.Contains(".RemoveAt(", corpus);
        Assert.Contains("public class C", corpus);
        Assert.Contains("public record R", corpus);
        Assert.Contains("{ get; set; }", corpus);
        Assert.Contains(" with { ", corpus);
        Assert.Contains(" is C", corpus);
        Assert.Contains("object v", corpus);
        Assert.DoesNotContain(" : C0", corpus);
        Assert.DoesNotContain("override ", corpus);
        Assert.Contains(".Where(", corpus);
        Assert.Contains(".Sum()", corpus);
        Assert.Contains(".Any(", corpus);
        Assert.Contains(".All(", corpus);
        Assert.Contains(".OrderBy", corpus);
        Assert.Contains(".FirstOrDefault(", corpus);
        Assert.Contains(".Select(", corpus);
        Assert.Contains("string.Join(", corpus);
        Assert.Contains(".Split(", corpus);
        Assert.Contains("string.IsNullOrEmpty(", corpus);
        Assert.Contains("public struct FS", corpus);
        Assert.Contains("public record struct FR", corpus);
        Assert.Contains("readonly record struct", corpus);
    }

    // The generator does not generate helper overloads (static method overloads are
    // covered by DifferentialTests.StaticOverload)
    [Fact]
    public void Generator_NeverProducesOverloadedHelpers()
    {
        foreach (var seed in Enumerable.Range(0, 80))
        {
            var source = new FuzzGenerator(seed).Generate();
            var names = System.Text.RegularExpressions.Regex
                .Matches(source, @"static (?:int|bool|string) (F\d+)\(")
                .Select(match => match.Groups[1].Value).ToList();
            Assert.Equal(names.Distinct().Count(), names.Count);
        }
    }

    // Generator invariant: the generated code is inside the subset (a diagnostic means a generator bug).
    // A lightweight gate verified by transpiling only, without running
    [Fact]
    public void Generator_StaysInsideSubset()
    {
        foreach (var seed in Enumerable.Range(200, 30))
        {
            var source = new FuzzGenerator(seed).Generate();
            var result = Checker.Check([source]);
            Assert.True(result.Errors.Count == 0,
                $"seed {seed} produced invalid C#:\n"
                + string.Join("\n", result.Errors) + "\n" + source);
            var violations = result.Warnings
                .Where(w => w.Contains("TCS100")).ToList();
            Assert.True(violations.Count == 0,
                $"seed {seed} produced diagnosed source:\n"
                + string.Join("\n", violations) + "\n" + source);
        }
    }

    [Fact]
    public void ReloadGenerator_IsDeterministicPerSeed()
    {
        var first = new FuzzReloadGenerator(42).Generate();
        var second = new FuzzReloadGenerator(42).Generate();
        var different = new FuzzReloadGenerator(43).Generate();

        Assert.Equal(first, second);
        Assert.NotEqual(first, different);
    }
}
