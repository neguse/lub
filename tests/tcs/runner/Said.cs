using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsTests;

// Every text of an error in Parse and Bind stands in an error that a test expects. One that no test gives is a rule that docs/tcs/language.md may have
// left out, or a branch that nothing reaches: what can not come there is a `throw`.
sealed class Said
{
    readonly ConcurrentDictionary<string, bool> errors = [];

    public void Add(string error) => errors.TryAdd(error, true);

    // Where the files have a text that no error had in it.
    public IEnumerable<string> Missing(IEnumerable<SourceText> files)
    {
        var all = string.Join('\n', errors.Keys);
        bool IsSaid(string text) => Regex.IsMatch(all, text, RegexOptions.Multiline);
        foreach (var file in files)
        {
            var tree = CSharp.Read(file.Text);
            foreach (var node in tree.GetRoot().DescendantNodes(node => !IsNoError(node)))
            {
                var pieces = node switch
                {
                    LiteralExpressionSyntax text when text.IsKind(SyntaxKind.StringLiteralExpression) => [text.Token.ValueText],
                    InterpolatedStringExpressionSyntax text => PiecesOf(text),
                    _ => [],
                };
                // A text without a space in it is a name or a sign.
                if (!string.Concat(pieces).Trim().Contains(' ')) continue;
                var written = string.Join(".*", pieces.Select(Regex.Escape));
                if (IsSaid(IsWhole(node) ? $"^{written}$" : written)) continue;
                yield return $"{Path.GetFileName(file.Path)}:{tree.GetLineSpan(node.Span).StartLinePosition.Line + 1}: {string.Join("...", pieces)}";
            }
        }
    }

    // What stops the compiler, and what a program says when it runs.
    static bool IsNoError(SyntaxNode node) =>
        node is ThrowStatementSyntax or ThrowExpressionSyntax or ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax { Identifier.Text: "StringLiteral" } };

    // Whether it is all that the error says, and not a part of it.
    static bool IsWhole(SyntaxNode node) => node.Parent is ArgumentSyntax { Parent.Parent: var call } && call switch
    {
        InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "Wrong" or "Fail" or "Refuse" } } => true,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "Wrong" or "Fail" or "Refuse" } } => true,
        ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax { Identifier.Text: "Error" } } => true,
        _ => false,
    };

    // What stands between the { } of a $"...", and before and behind them.
    static string[] PiecesOf(InterpolatedStringExpressionSyntax text)
    {
        var pieces = new List<string> { "" };
        foreach (var content in text.Contents)
            if (content is InterpolatedStringTextSyntax plain) pieces[^1] += plain.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}");
            else pieces.Add("");
        return [.. pieces];
    }
}
