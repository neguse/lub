using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TcsTests;

namespace RandomTests;

// Takes away from a program whatever it does not need to show what it shows.
//
// First whole groups go: the bodies of methods, statements, declarations. Then every single thing that can be left out or written shorter is
// tried. Nobody asks first whether a shorter program is still right: the compilers do. After some minutes it takes what it has.
sealed class Shorter(Trial trial)
{
    const int Most = 60;
    const int MostCharacters = 1_500_000;
    const int Seconds = 1;
    static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    readonly Stopwatch clock = new();

    // What is written somewhere else instead of what stands there. An edit has several when both ends of something go away.
    sealed record Edit(IReadOnlyList<TextChange> Changes)
    {
        public int Gain => Changes.Sum(change => change.Span.Length - change.NewText!.Length);
        public bool Meets(Edit other) => Changes.Any(change => other.Changes.Any(one => one.Span.IntersectsWith(change.Span)));
    }

    readonly record struct Read(string Text, SyntaxNode Root, SemanticModel Model);

    public Find Shorten(Find find)
    {
        clock.Restart();
        var text = find.Source.Text;
        Read Of(string text)
        {
            var tree = CSharp.Read(text, find.Source.Path);
            return new(text, tree.GetRoot(), trial.ModelOf(tree));
        }
        while (true)
        {
            var before = text.Length;
            text = Without(find, text, [.. Stubs(Of(text))]);
            for (var depth = 0; depth < 6; depth++) text = Without(find, text, [.. Statements(Of(text), depth)]);
            text = Without(find, text, [.. Members(Of(text))]);
            if (text.Length * 10 > before * 9) break;
        }
        while (true)
        {
            var before = text.Length;
            text = OneByOne(find, text, now => [.. Singles(Of(now))]);
            if (text.Length == before) break;
        }
        Find? Shown(string text) => trial.Look([find.Source with { Text = text }], WaysOf(find), Most, Seconds, find).SingleOrDefault();
        // With the lines as one writes them, unless it needs those that it has.
        return Shown(Of(text).Root.NormalizeWhitespace(eol: "\n").ToFullString()) ?? Shown(text) ?? find;
    }

    static string[] WaysOf(Find find) => find.Way is { } way ? [way] : [];

    // Leaves out as many as it can, half of them at once first.
    string Without(Find find, string text, IReadOnlyList<Edit> edits)
    {
        List<Edit> gone = [];
        var left = Apart(edits);
        for (var size = left.Count; size > 0; size /= 2)
        {
            var groups = left.Chunk(size).ToArray();
            var works = Works(find, text, [.. groups.Select(group => (IReadOnlyList<Edit>)[.. gone, .. group])]);
            Edit[][] good = [.. groups.Where((_, number) => works[number])];
            gone = Together(find, text, gone, good);
            left = [.. left.Except(gone)];
        }
        return With(text, gone);
    }

    // What worked alone does not always work together: then a half of it, and so on.
    List<Edit> Together(Find find, string text, List<Edit> gone, IReadOnlyList<IReadOnlyList<Edit>> good)
    {
        if (good.Count == 0) return gone;
        if (good.Count == 1) return [.. gone, .. good[0].Where(edit => !gone.Any(edit.Meets))];
        List<Edit> all = [.. gone];
        foreach (var edit in good.SelectMany(group => group))
            if (!all.Any(edit.Meets)) all.Add(edit);
        if (Works(find, text, [all])[0]) return all;
        gone = Together(find, text, gone, [.. good.Take(good.Count / 2)]);
        IReadOnlyList<Edit>[] others = [.. good.Skip(good.Count / 2)];
        var works = Works(find, text, [.. others.Select(group => (IReadOnlyList<Edit>)[.. gone, .. group.Where(edit => !gone.Any(edit.Meets))])]);
        return Together(find, text, gone, [.. others.Where((_, number) => works[number])]);
    }

    // Each alone, the ones that take most away first.
    string OneByOne(Find find, string text, Func<string, IReadOnlyList<Edit>> read)
    {
        var done = 0;
        while (true)
        {
            var edits = read(text).Where(edit => edit.Gain > 0).OrderByDescending(edit => edit.Gain).ToArray();
            var isShorter = false;
            while (done < edits.Length && !isShorter)
            {
                var some = edits.Skip(done).Take(Math.Clamp(MostCharacters / text.Length, 5, Most * 4)).ToArray();
                var works = Works(find, text, [.. some.Select(edit => (IReadOnlyList<Edit>)[edit])]);
                Edit[] good = [.. some.Where((_, number) => works[number])];
                if (good.Length == 0) done += some.Length;
                else
                {
                    var together = Together(find, text, [], [.. Apart(good).Select(edit => (IReadOnlyList<Edit>)[edit])]);
                    text = With(text, together);
                    isShorter = true;
                    // The others may work now.
                    done = Math.Max(0, done - some.Length);
                }
            }
            if (!isShorter) return text;
        }
    }

    static List<Edit> Apart(IEnumerable<Edit> edits)
    {
        List<Edit> all = [];
        foreach (var edit in edits)
            if (!all.Any(edit.Meets)) all.Add(edit);
        return all;
    }

    static string With(string text, IReadOnlyList<Edit> edits) =>
        Microsoft.CodeAnalysis.Text.SourceText.From(text).WithChanges(edits.SelectMany(edit => edit.Changes).OrderBy(change => change.Span.Start)).ToString();

    bool[] Works(Find find, string text, IReadOnlyList<IReadOnlyList<Edit>> sets)
    {
        // Then nothing more works, and everything here comes to its end.
        if (clock.Elapsed > Longest) return new bool[sets.Count];
        var name = find.Source.Name;
        Source[] sources = [.. sets.Select((set, number) => new Source($"{name}_{number}", With(text, set).Replace($"namespace {name};", $"namespace {name}_{number};")))];
        HashSet<string> shown = [];
        foreach (var some in sources.Chunk(Math.Clamp(MostCharacters / text.Length, 5, Most)))
            shown.UnionWith(trial.Look(some, WaysOf(find), Most, Seconds, find).Where(one => one.Kind == find.Kind).Select(one => one.Source.Name));
        return [.. sources.Select(source => shown.Contains(source.Name))];
    }

    // ---- What can go

    // What sees to it that a method that calls itself comes to an end: the author names it `deep`. .NET could not stop one that does not.
    static bool IsEnd(SyntaxNode node) => node switch
    {
        IfStatementSyntax { Condition: var condition } => IsEnd(condition),
        BinaryExpressionSyntax { Left: IdentifierNameSyntax { Identifier.Text: "deep" } } => true,
        ConditionalExpressionSyntax { Condition: var condition } => IsEnd(condition),
        _ => false,
    };

    static Edit Out(TextSpan span) => new([new(span, "")]);
    static Edit To(SyntaxNode node, string shorter) => new([new(node.Span, shorter)]);

    static IEnumerable<Edit> Stubs(Read read)
    {
        foreach (var method in read.Root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var isVoid = method.ReturnType.ToString() == "void";
            var value = Shorts(read.Model.GetTypeInfo(method.ReturnType).Type).FirstOrDefault() ?? "throw new Exception(\"\")";
            if (method.Body is { Statements.Count: > 0 } body) yield return To(body, isVoid ? "{ }" : $"=> {value};");
            if (method.ExpressionBody is { } short_) yield return isVoid ? new([new(TextSpan.FromBounds(short_.SpanStart, method.Span.End), "{ }")]) : To(short_, $"=> {value}");
        }
    }

    // The statements that stand inside of so many others.
    static IEnumerable<Edit> Statements(Read read, int depth) => read.Root.DescendantNodes().OfType<StatementSyntax>()
        .Where(one => one.Parent is BlockSyntax or SwitchSectionSyntax && one is not BlockSyntax && !IsEnd(one) && one.Ancestors().Count(outer => outer is StatementSyntax and not BlockSyntax) == depth)
        .Select(one => Out(one.FullSpan));

    static IEnumerable<Edit> Members(Read read) => read.Root.DescendantNodes().OfType<MemberDeclarationSyntax>()
        .Where(one => one is not (BaseNamespaceDeclarationSyntax or EnumMemberDeclarationSyntax) && one.Parent is not BaseNamespaceDeclarationSyntax).Select(one => Out(one.FullSpan))
        .Concat(read.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(one => Out(one.FullSpan)));

    static IEnumerable<Edit> Singles(Read read)
    {
        var (text, root, model) = read;

        // The place of one item, with the comma that belongs to it.
        static TextSpan ItemOf<T>(SeparatedSyntaxList<T> list, int number) where T : SyntaxNode =>
            number > 0 ? TextSpan.FromBounds(list[number - 1].Span.End, list[number].Span.End)
            : list.Count > 1 ? TextSpan.FromBounds(list[0].SpanStart, list[1].SpanStart) : list[0].Span;

        IEnumerable<Edit> Items<T>(SeparatedSyntaxList<T> list) where T : SyntaxNode
        {
            if (list.Count > 3)
            {
                yield return Out(TextSpan.FromBounds(list[0].SpanStart, list[list.Count / 2].SpanStart));
                yield return Out(TextSpan.FromBounds(list[list.Count / 2 - 1].Span.End, list[^1].Span.End));
            }
            for (var i = 0; i < list.Count; i++) yield return Out(ItemOf(list, i));
        }

        // A parameter with all that is handed over for it.
        IEnumerable<Edit> WithArguments(SyntaxNode owner, ParameterListSyntax parameters)
        {
            var calls = root.DescendantNodes().OfType<ArgumentListSyntax>()
                .Where(list => Origin(model.GetSymbolInfo(list.Parent!).Symbol) is { } called && (called.DeclaringSyntaxReferences.Any(one => one.Span == owner.Span)
                    || owner is not MethodDeclarationSyntax && called is IMethodSymbol { MethodKind: Microsoft.CodeAnalysis.MethodKind.Constructor } && called.ContainingType.DeclaringSyntaxReferences.Any(one => one.Span == owner.Span)))
                .ToArray();
            for (var i = 0; i < parameters.Parameters.Count; i++)
            {
                var name = parameters.Parameters[i].Identifier.Text;
                if (name == "deep") continue;
                List<TextChange> changes = [new(ItemOf(parameters.Parameters, i), "")];
                foreach (var call in calls)
                {
                    var isExtended = parameters.Parameters[0].Modifiers.Any(SyntaxKind.ThisKeyword) && call.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax at } && model.GetSymbolInfo(at.Expression).Symbol is not INamedTypeSymbol;
                    var number = call.Arguments.IndexOf(argument => argument.NameColon?.Name.Identifier.Text == name);
                    if (number < 0 && i - (isExtended ? 1 : 0) is var place && place < call.Arguments.Count && place >= 0 && call.Arguments[place].NameColon == null) number = place;
                    if (number >= 0) changes.Add(new(ItemOf(call.Arguments, number), ""));
                }
                if (owner is RecordDeclarationSyntax)
                    foreach (var part in root.DescendantNodes().OfType<InitializerExpressionSyntax>().Where(one => one.IsKind(SyntaxKind.WithInitializerExpression)))
                        for (var at = 0; at < part.Expressions.Count; at++)
                            if (part.Expressions[at] is AssignmentExpressionSyntax set && Origin(model.GetSymbolInfo(set.Left).Symbol)?.DeclaringSyntaxReferences.Any(one => one.Span == parameters.Parameters[i].Span) == true) changes.Add(new(ItemOf(part.Expressions, at), ""));
                // One call inside another one that goes away as well.
                changes.RemoveAll(change => changes.Any(other => other != change && other.Span.Contains(change.Span)));
                yield return new(changes);
            }
        }

        foreach (var node in root.DescendantNodes())
        {
            if (IsEnd(node) || node.Parent is BinaryExpressionSyntax or IfStatementSyntax && IsEnd(node.Parent)) continue;
            switch (node)
            {
                case MethodDeclarationSyntax method:
                    yield return Out(method.FullSpan);
                    foreach (var edit in WithArguments(method, method.ParameterList)) yield return edit;
                    if (method.Body != null && ShortOf(model.GetTypeInfo(method.ReturnType).Type) is { } nothing) yield return To(method.Body, method.ReturnType.ToString() == "void" ? "{ }" : $"=> {nothing};");
                    if (method.Body is { Statements: [ReturnStatementSyntax { Expression: { } only }] }) yield return To(method.Body, $"=> {only};");
                    break;
                case RecordDeclarationSyntax { ParameterList: { } parts } record:
                    yield return Out(record.FullSpan);
                    foreach (var edit in WithArguments(record, parts)) yield return edit;
                    break;
                case EnumMemberDeclarationSyntax:
                    break;
                case EnumDeclarationSyntax names:
                    yield return Out(names.FullSpan);
                    foreach (var edit in Items(names.Members)) yield return edit;
                    break;
                case FieldDeclarationSyntax field:
                    // With what other places write into it.
                    var symbol = model.GetDeclaredSymbol(field.Declaration.Variables[0]);
                    List<TextChange> all = [new(field.FullSpan, "")];
                    foreach (var made in root.DescendantNodes().OfType<InitializerExpressionSyntax>())
                        for (var at = 0; at < made.Expressions.Count; at++)
                            if (made.Expressions[at] is AssignmentExpressionSyntax set && SymbolEqualityComparer.Default.Equals(Origin(model.GetSymbolInfo(set.Left).Symbol), symbol)) all.Add(new(ItemOf(made.Expressions, at), ""));
                    all.RemoveAll(change => all.Any(other => other != change && other.Span.Contains(change.Span)));
                    yield return new(all);
                    break;
                case BaseNamespaceDeclarationSyntax:
                    break;
                case MemberDeclarationSyntax member:
                    yield return Out(member.FullSpan);
                    if (member is TypeDeclarationSyntax { ParameterList: { } cases }) foreach (var edit in Items(cases.Parameters)) yield return edit;
                    if (member is TypeDeclarationSyntax { BaseList: { } bases }) yield return Out(bases.FullSpan);
                    if (member is TypeDeclarationSyntax { TypeParameterList: { } variables }) foreach (var edit in Items(variables.Parameters)) yield return edit;
                    break;
                case BlockSyntax { Parent: BlockSyntax or SwitchSectionSyntax } block:
                    yield return Out(block.FullSpan);
                    yield return To(block, text[block.OpenBraceToken.Span.End..block.CloseBraceToken.SpanStart]);
                    break;
                case BlockSyntax block:
                    if (block.Statements.Count > 3)
                    {
                        var half = block.Statements[block.Statements.Count / 2].FullSpan.Start;
                        yield return Out(TextSpan.FromBounds(block.Statements[0].FullSpan.Start, half));
                        yield return Out(TextSpan.FromBounds(half, block.Statements[^1].FullSpan.End));
                    }
                    break;
                case StatementSyntax statement:
                    if (statement.Parent is BlockSyntax or SwitchSectionSyntax) yield return Out(statement.FullSpan);
                    else if (statement is not BlockSyntax) yield return To(statement, "{ }");
                    switch (statement)
                    {
                        case IfStatementSyntax branch:
                            yield return To(branch, branch.Statement.ToString());
                            yield return To(branch, $"_ = {branch.Condition};");
                            if (branch.Else is { } other)
                            {
                                yield return To(branch, other.Statement.ToString());
                                yield return Out(other.FullSpan);
                            }
                            break;
                        case WhileStatementSyntax loop: yield return To(loop, loop.Statement.ToString()); break;
                        case ForStatementSyntax loop: yield return To(loop, $"{{ {loop.Declaration}; {loop.Statement} }}"); break;
                        case ForEachStatementSyntax loop: yield return To(loop, loop.Statement.ToString()); break;
                        case LabeledStatementSyntax named: yield return To(named, named.Statement.ToString()); break;
                        case SwitchStatementSyntax ways:
                            yield return To(ways, $"_ = {ways.Expression};");
                            foreach (var section in ways.Sections) yield return To(ways, $"{{ {string.Join("\n", section.Statements.Where(one => one is not BreakStatementSyntax))} }}");
                            foreach (var section in ways.Sections) yield return Out(section.FullSpan);
                            break;
                    }
                    break;
                case SwitchExpressionSyntax choice:
                    foreach (var edit in Items(choice.Arms)) yield return edit;
                    break;
                case CollectionExpressionSyntax list:
                    foreach (var edit in Items(list.Elements)) yield return edit;
                    break;
                case TypeArgumentListSyntax { Parent.Parent: InvocationExpressionSyntax or MemberAccessExpressionSyntax } types:
                    yield return Out(types.Span);
                    break;
                case BinaryPatternSyntax either:
                    yield return To(either, either.Left.ToString());
                    yield return To(either, either.Right.ToString());
                    break;
                case PatternSyntax pattern and not DiscardPatternSyntax:
                    yield return To(pattern, "_");
                    break;
                case ParenthesizedExpressionSyntax inner:
                    yield return To(inner, inner.Expression.ToString());
                    break;
                case InterpolatedStringExpressionSyntax said:
                    foreach (var content in said.Contents) yield return Out(content.Span);
                    break;
                case InterpolationSyntax hole:
                    if (hole.FormatClause != null) yield return Out(hole.FormatClause.Span);
                    foreach (var inner in hole.Expression.DescendantNodes().OfType<ExpressionSyntax>()) yield return To(hole.Expression, $"({inner})");
                    break;
            }
            if (node is not ExpressionSyntax expression || node is ParenthesizedExpressionSyntax || node is TypeSyntax && node is not IdentifierNameSyntax || node.Parent is TypeSyntax) continue;
            if (model.GetTypeInfo(expression) is not { ConvertedType: { SpecialType: not SpecialType.System_Void } type } known) continue;
            foreach (var simple in Shorts(type).Concat(Shorts(known.Type))) yield return To(expression, simple);
            // A part of the expression that can stand for all of it.
            foreach (var inner in expression.DescendantNodes(one => one == expression || one is not (LambdaExpressionSyntax or TypeSyntax)).OfType<ExpressionSyntax>().Where(one => one is not TypeSyntax || one is IdentifierNameSyntax))
                if (inner.Span.Length < expression.Span.Length && model.GetTypeInfo(inner).Type is { } of && (SymbolEqualityComparer.Default.Equals(of, type) || SymbolEqualityComparer.Default.Equals(of, known.Type)))
                    yield return To(expression, inner is ConditionalExpressionSyntax or BinaryExpressionSyntax or ThrowExpressionSyntax or CastExpressionSyntax or PrefixUnaryExpressionSyntax or SwitchExpressionSyntax or WithExpressionSyntax ? $"({inner})" : inner.ToString());
        }
    }

    static ISymbol? Origin(ISymbol? symbol) => symbol is IMethodSymbol { ReducedFrom: { } extension } ? extension.OriginalDefinition : symbol?.OriginalDefinition;

    static string? ShortOf(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_Void ? "" : Shorts(type).FirstOrDefault();

    // The shortest values of a type.
    static IEnumerable<string> Shorts(ITypeSymbol? type)
    {
        if (type == null) return [];
        if (type.NullableAnnotation == NullableAnnotation.Annotated || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) return ["null"];
        return type.SpecialType switch
        {
            SpecialType.System_Boolean => ["true", "false"],
            SpecialType.System_Byte or SpecialType.System_Int32 => ["0", "1", "2"],
            SpecialType.System_Int64 => ["0L", "1L"],
            SpecialType.System_Single => ["0f", "1f"],
            SpecialType.System_Double => ["0.0", "1.0"],
            SpecialType.System_String => ["\"\""],
            _ => type switch
            {
                { TypeKind: TypeKind.Enum } => type.GetMembers().OfType<IFieldSymbol>().Take(1).Select(field => $"{type.Name}.{field.Name}"),
                { Name: "List" or "Dictionary" or "HashSet" or "Queue" } => ["[]"],
                { TypeKind: TypeKind.Struct, IsRecord: true } when type.GetMembers().OfType<IMethodSymbol>().Where(one => one.MethodKind == Microsoft.CodeAnalysis.MethodKind.Constructor).All(one => one.Parameters.Length == 0) => [$"new {type.Name}()"],
                _ => [],
            },
        };
    }
}
