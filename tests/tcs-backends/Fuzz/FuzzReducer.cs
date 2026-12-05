using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TinyCs.Backends.Tests;

internal static class FuzzReducer
{
    // Only remove whole Main statements and declarations. Editing loop internals can turn
    // a bounded generated loop into a nonterminating program in the in-process .NET oracle.
    public static string Reduce(string source, Func<string, bool> preservesFailure, int budget)
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var declarations in new[] { false, true })
            {
                var root = CSharpSyntaxTree.ParseText(source).GetRoot();
                var nodes = Candidates(root, declarations);
                for (int size = Math.Max(1, (nodes.Length + 1) / 2); size >= 1 && budget > 0; size /= 2)
                {
                    for (int start = 0; start < nodes.Length && budget > 0; start += size)
                    {
                        var candidate = root.RemoveNodes(nodes.Skip(start).Take(size), SyntaxRemoveOptions.KeepNoTrivia)!.ToFullString();
                        budget--;
                        if (!preservesFailure(candidate)) continue;
                        source = candidate;
                        changed = true;
                        root = CSharpSyntaxTree.ParseText(source).GetRoot();
                        nodes = Candidates(root, declarations);
                        start = -size;
                    }
                }
            }
        } while (changed && budget > 0);
        return source;
    }

    private static SyntaxNode[] Candidates(SyntaxNode root, bool declarations)
    {
        var program = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(c => c.Identifier.ValueText == "Program");
        if (program == null) return [];
        if (!declarations)
            return program.Members.OfType<MethodDeclarationSyntax>()
                .Where(m => m.Identifier.ValueText == "Main" && m.Body != null)
                .SelectMany(m => m.Body!.Statements).Cast<SyntaxNode>().ToArray();
        return root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Where(t => t.Parent is CompilationUnitSyntax && t != program).Cast<SyntaxNode>()
            .Concat(program.Members.Where(m => m is not MethodDeclarationSyntax method || method.Identifier.ValueText != "Main"))
            .ToArray();
    }
}
