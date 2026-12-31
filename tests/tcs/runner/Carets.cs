using System.Text;
using System.Text.RegularExpressions;
using Bind;
using Common;
using Layers;
using Live;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Parse;

namespace TcsTests;

// The names that tcs offers at a place of a program, as an editor asks for them.
//
// In the cases of caret/ a line that begins with `//` and a `^` asks about the line above it that is no such line: at the letter above the ^, or at the last word
// of that line when the ^ stands behind its end. One line is written at a time: the others that are asked about are not there. Behind the ^ stands what the
// answer has to be:
//   ^= A B        these names in this order, and no other. `...` at the end: and then others
//   ^ A B -C      these are among them, and C is not
//   ^ A: method (int x) bool, line 3: Doc    what is told of the one name. What is left out at the end can be anything
//   ^! text       no names, and why
//   ^> A B        the likely ones are in front in this order, as an editor gets them (Draft)
//   ^* A B        these, in the order of the Draft and no other, are what is worth seeing before anything is typed. Nothing behind the *: there are none
//   ^+ A( B_=_    these are among them, and that is what has to stand behind each
//   ^( F(int a, [int b]): Doc    the call that the place is in, and the argument. The Doc can be left out. Nothing behind the ( where it is in none
// A _ stands for a space within a name.
// Lines are counted from the title of the case, and in a file of several from the line behind its name.
static partial class Carets
{
    [GeneratedRegex(@"^\s*//\s*\^")] private static partial Regex Question { get; }
    [GeneratedRegex(@"^(\S+?): ((local|field|const|part|enum name|method|argument|class|static class|record struct|union|enum|interface|built in|type parameter|namespace|loop)\b.*)$")] private static partial Regex Told { get; }

    // `Line` is the one that is asked about. Lines are counted from 0.
    readonly record struct Asked(int File, int Line, int Number, string Text);

    // What is wrong with the answers in one case.
    public static IEnumerable<string> Wrong(Case one, Tcs tcs)
    {
        var files = one.Files();
        if (files.Length == 0) files = [new("", one.Text, false)];
        var lines = files.Select(file => file.Text.Split('\n')).ToArray();
        var questions = new List<Asked>();
        for (var i = 0; i < files.Length; i++)
        {
            var above = 0;
            for (var number = 0; number < lines[i].Length; number++)
                if (Question.IsMatch(lines[i][number])) questions.Add(new(i, above, number, lines[i][number]));
                else above = number;
        }
        if (questions.Count == 0) yield return "it asks nothing";
        var finder = Finder.Make();
        foreach (var asked in questions)
        {
            bool IsThere(int file, int line) => file == asked.File && line == asked.Line || !questions.Any(other => other.File == file && other.Line == line);
            var texts = lines.Select((own, file) => own.Select((line, number) => IsThere(file, number) ? line : "").ToArray()).ToArray();
            var program = tcs.With(files.Select((file, i) => file with { Text = string.Join('\n', texts[i]) }));
            var (above, column) = (texts[asked.File][asked.Line], asked.Text.IndexOf('^'));
            var before = string.Concat(texts[asked.File].Take(asked.Line).Select(line => $"{line}\n")) + above[..(column <= above.Length ? column : Regex.Match(above, @"\w*$").Index)];
            var (file, at) = (tcs.Count + asked.File, Encoding.UTF8.GetByteCount(before));
            var expected = asked.Text[(column + 1)..].TrimEnd();
            var isDraft = expected.StartsWith('>') || expected.StartsWith('*');
            var answer = isDraft ? new Draft { Files = new Files { All = program } }.NamesAt(file, at) : Ask(finder, program, file, at);
            if (Difference(answer, expected.StartsWith('>') ? $"={expected[1..]} ..." : expected, program, file) is { } difference) yield return $"line {asked.Number + 1}: {difference}";
        }
    }

    // What is wrong where the names of a program stand that both compilers take. Each one that is looked up has to be among the names that can stand there, as
    // the thing that the C# compiler finds. Where a new one is made there are none. The place is in the call and at the parameter that the C# compiler finds. One
    // in `every` is asked about.
    public static IEnumerable<string> Missing(SourceText[] files, SourceText[] beside, int every, Tcs tcs, CSharp csharp)
    {
        var program = tcs.With(files);
        var trees = files.Select(file => CSharp.Read(file.Text, file.Path)).ToArray();
        var known = csharp.With([.. trees, .. beside.Select(file => CSharp.Read(file.Text, file.Path))]);
        var starts = files.Select(file => SourceText.StartsOf(file.Text)).ToArray();
        var finder = Finder.Make();
        for (var i = 0; i < files.Length; i++)
        {
            var model = known.GetSemanticModel(trees[i]);
            foreach (var token in Program.Some(trees[i].GetRoot().DescendantTokens().Where(IsName), every))
            {
                var answer = Ask(finder, program, tcs.Count + i, starts[i][token.SpanStart]);
                var line = token.GetLocation().GetLineSpan().StartLinePosition;
                var place = $"{Path.GetFileName(files[i].Path)} line {line.Line + 1}: `{files[i].Text.Split('\n')[line.Line][..line.Character].TrimStart()}|{token.Text}`";
                if (OtherCall(answer.Call, token) is { } other) yield return $"{place} {other}";
                if (Lack(answer, token) is not { } lack) continue;
                var names = answer.Names.Select(one => one.Name).ToArray();
                yield return $"{place} {lack} {string.Join(" ", names.Take(12))}{(names.Length > 12 ? " ..." : "")}{(answer.Why == "" ? "" : $" ({answer.Why})")}";
            }

            string? OtherCall(CallAt? call, SyntaxToken token)
            {
                var argument = token.Parent!.AncestorsAndSelf().OfType<ArgumentSyntax>().FirstOrDefault(one => one.Parent is ArgumentListSyntax);
                var found = call is { } known ? $"in {Text(known)}" : "in no call";
                if (argument is not { Parent: ArgumentListSyntax { Parent: { } caller } all }) return call == null ? null : $"is in no call, and to tcs it is {found}";
                if (model.GetSymbolInfo(caller).Symbol is not IMethodSymbol method) return $"is in a call that C# does not know, and to tcs it is {found}";
                if (method.ContainingType.Name == "Exception") return null;
                var name = method.MethodKind switch
                {
                    MethodKind.Constructor => $"new {method.ContainingType.Name}",
                    MethodKind.DelegateInvoke => caller.GetFirstToken().Text,
                    _ => method.Name,
                };
                // Who writes has not said yet that a name stands there, and not a value.
                var named = argument.NameColon is { } colon && !colon.Span.Contains(token.Span) ? colon.Name.Identifier.ValueText : null;
                var at = named == null ? all.Arguments.IndexOf(argument) : method.Parameters.First(one => one.Name == named).Ordinal;
                var isOurs = method.MethodKind != MethodKind.DelegateInvoke && method.Locations.Any(place => place.IsInSource);
                if (call is { } there && there.Name.Split('<')[0] == name && there.At == at && there.Parameters.Count == method.Parameters.Length
                    && (!isOurs || there.Parameters.Select(one => one.Split(" = ")[0].Split(' ')[^1]).SequenceEqual(method.Parameters.Select(one => one.Name)))) return null;
                return $"is argument {at} of {name}({string.Join(", ", method.Parameters.Select(one => one.Name))}), and to tcs it is {found}";
            }

            string? Lack(Candidates answer, SyntaxToken token)
            {
                var node = token.Parent!;
                var isNew = node is not TypeSyntax && model.GetDeclaredSymbol(node) != null || node.Parent is BaseNamespaceDeclarationSyntax;
                // As far as the name, the parameter of a lambda is a value.
                if (isNew) return answer.Names.Count == 0 || node.FirstAncestorOrSelf<ParameterSyntax>() is { Type: null } ? null : "is new, and there are";
                if (IsUnclear(node, model)) return null;
                var name = node.Parent is NameColonSyntax ? $"{token.ValueText}:" : token.ValueText;
                // A case of a union has its types behind it.
                var found = answer.Names.Where(one => one.Name == name || one.Name.EndsWith($".{name}") || one.Name.StartsWith($"{name}<")).ToArray();
                // What a pattern gives is not there where it does not fit, but it can be set there.
                if (found.Length == 0 && node.Parent is AssignmentExpressionSyntax assignment && assignment.Left == node && model.GetSymbolInfo(node).Symbol is ILocalSymbol) return null;
                if (found.Length == 0) return "is not among";
                if (CSharp.NamedBy(token, model) is not { } thing) return null;
                // Before the values are known, a parameter is that of the first of the methods with one name.
                ISymbol[] things = thing is IParameterSymbol { ContainingSymbol: IMethodSymbol { ContainingType: { } home } of } ? [.. home.GetMembers(of.Name).OfType<IMethodSymbol>().SelectMany(other => other.Parameters).Where(other => other.Name == thing.Name)] : [thing];
                var places = things.SelectMany(one => one.Locations).Where(place => trees.Contains(place.SourceTree)).Select(place => (File: tcs.Count + Array.IndexOf(trees, place.SourceTree), Start: starts[Array.IndexOf(trees, place.SourceTree)][place.SourceSpan.Start])).ToArray();
                if (places.Length == 0 || found.Any(one => one.At is not { } at || places.Contains((at.File, at.Start)))) return null;
                return "stands for something else among";
            }
        }
    }

    // What is wrong with the names at the places of a program that tcs takes, seen from the other side: where one is not offered it is a mistake to write it, and tcs
    // knows each one that is. One place in `every` is looked at, with some of the names of the program and of `others`.
    public static IEnumerable<string> Untrue(string title, SourceText[] files, IReadOnlyList<string> others, int every, Tcs tcs, Tcs tcsOfEdits)
    {
        const string Nobody = "Nowhere9";
        var program = tcs.With(files);
        var trees = files.Select(file => CSharp.Read(file.Text, file.Path)).ToArray();
        var own = trees.SelectMany(NamesIn).Distinct().ToArray();
        var ofPatterns = trees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<SingleVariableDesignationSyntax>()).Select(one => one.Identifier.ValueText).ToHashSet();
        var finder = Finder.Make();
        var turn = title.Sum(letter => letter);
        for (var i = 0; i < files.Length; i++)
        {
            var bytes = Encoding.UTF8.GetBytes(files[i].Text);
            var starts = SourceText.StartsOf(files[i].Text);
            foreach (var token in trees[i].GetRoot().DescendantTokens().Where(IsName))
            {
                if (++turn % every != 0) continue;
                var start = starts[token.SpanStart];
                var offers = Ask(finder, program, tcs.Count + i, start).Names;
                // Where a new one is made.
                if (offers.Count == 0 || token.Parent is ParameterSyntax) continue;
                // A constant can stand behind its enum, and an argument in front of its colon.
                var offered = offers.SelectMany(one => new[] { one.Name, one.Name.Split('.')[^1], one.Name.TrimEnd(':') }).Append(token.Text).ToHashSet();
                var line = token.GetLocation().GetLineSpan().StartLinePosition;
                var place = $"{Path.GetFileName(files[i].Path)} line {line.Line + 1}: `{files[i].Text.Split('\n')[line.Line][..line.Character].TrimStart()}|{token.Text}`";
                var kindOfNobody = token.Parent!.FirstAncestorOrSelf<TypeArgumentListSyntax>() == null ? CandidateKind.Local : CandidateKind.Class;
                if (Refused(Nobody, kindOfNobody).Count == 0) yield return $"{place} can be {Nobody}, and tcs says {string.Join(" | ", Write(InPlaceOf(token, Nobody, kindOfNobody)).Select(mistake => mistake.Text))}";
                // What a pattern gives is not there where it does not fit, but it can be set there.
                if (token.Parent!.Parent is AssignmentExpressionSyntax assignment && assignment.Left == token.Parent) offered.UnionWith(ofPatterns);
                foreach (var name in Pick(own.Where(name => !offered.Contains(name)).ToArray(), 4).Concat(Pick(others.Where(name => !offered.Contains(name)).ToArray(), 1)))
                    if (Write((token.Span.End, name)).Count == 0) yield return $"{place} can be {name}, which is not among {string.Join(" ", offers.Take(12).Select(one => one.Name))}";
                foreach (var one in Pick(offers.ToArray(), 3))
                    foreach (var mistake in Refused(one.Name, one.Kind)) yield return $"{place} is offered {one.Name}, and tcs says {mistake.Text}";

                IReadOnlyList<Mistake> Write((int End, string Text) written)
                {
                    var (end, text) = written;
                    var changed = Encoding.UTF8.GetString([.. bytes.AsSpan(0, start), .. Encoding.UTF8.GetBytes(text), .. bytes.AsSpan(starts[end])]);
                    return tcsOfEdits.Look(tcsOfEdits.With(files.Select((file, k) => k == i ? file with { Text = changed } : file)), _ => { });
                }

                // What tcs has against the name itself, or against asking for it behind a value that can be null.
                IReadOnlyList<Mistake> Refused(string name, CandidateKind kind)
                {
                    var written = InPlaceOf(token, name, kind);
                    var end = start + Encoding.UTF8.GetByteCount(written.Text);
                    var last = name.TrimEnd(':').Split('.')[^1];
                    bool IsOfMaybe(Mistake mistake) => token.GetPreviousToken().IsKind(SyntaxKind.DotToken) && (mistake.At.End == start - 1 || mistake.At.Start == start) && mistake.Text.StartsWith("this may be null");
                    return [.. Write(written).Where(mistake => IsOfMaybe(mistake) || mistake.At.End > start && mistake.At.Start < end && IsUnknown(mistake, last, IsType(kind)))];
                }

                IEnumerable<T> Pick<T>(T[] all, int some) => Enumerable.Range(0, Math.Min(some, all.Length)).Select(number => all[(turn / every * some + number) % all.Length]);
            }
        }
    }

    public static IEnumerable<string> NamesIn(SyntaxTree tree) =>
        tree.GetRoot().DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is not ("" or "_" or "var" or "record" or "partial")).Select(token => token.Text);

    // Whether tcs says that no such name can stand there. Where a variable has the name of a type, both are looked for.
    static bool IsUnknown(Mistake mistake, string name, bool isType) =>
        Regex.IsMatch(mistake.Text, $@"(there is no|has no) (new for an? |\w+ )?{name}\b|^{name} (belongs to|stands (only|further)|is a static class|is no )|is named {name}$")
        || !isType && Regex.IsMatch(mistake.Text, $"^{name} (has no value|is not set)") || mistake.Text == Lookup.OnlyValues && name is not ("Enum" or "GetValues");

    static bool IsType(CandidateKind kind) => kind is CandidateKind.StaticClass or CandidateKind.Class or CandidateKind.Value or CandidateKind.Union or CandidateKind.Enum or CandidateKind.Interface or CandidateKind.BuiltIn or CandidateKind.TypeParameter;

    // How a name is written in the place of the one that stands there, with all that was asked of that one, and where this ends. What comes behind the name goes with
    // its kind, so that tcs reads on as far as to look for it.
    static (int End, string Text) InPlaceOf(SyntaxToken token, string name, CandidateKind kind)
    {
        var node = token.Parent!;
        var call = kind == CandidateKind.Method ? $"{name}()" : $"{name}.Nowhere()";
        var value = kind == CandidateKind.Method ? call : IsType(kind) ? $"{name}.Nowhere" : name;
        // In front of a value stands the name of the argument, or none.
        if (node.Parent is NameColonSyntax colon) return kind == CandidateKind.Argument ? (colon.Span.End, name) : (colon.Parent!.Span.End, value);
        if (kind == CandidateKind.Argument) return (node.FirstAncestorOrSelf<ArgumentSyntax>()!.Span.End, $"{name} 1");
        if (node is TypeSyntax type && SyntaxFacts.IsInTypeOnlyContext(type))
        {
            // Where a cast or a statement begins with a type, a value can begin as well.
            var before = token.GetPreviousToken();
            if (node.FirstAncestorOrSelf<CastExpressionSyntax>() is { } cast && cast.OpenParenToken == before) return (cast.Span.End, $"{value})");
            var statement = node.FirstAncestorOrSelf<LocalDeclarationStatementSyntax>();
            if (statement?.GetFirstToken() == token) return (statement.Span.End, $"{call};");
            if (statement?.GetFirstToken() == before) return (statement.Span.End, $"{value}).Nowhere();");
            // Behind a value the < can also ask which one of two is less.
            if (!IsType(kind) && node.FirstAncestorOrSelf<TypeArgumentListSyntax>() is { Parent: TypeSyntax generic } types && types.LessThanToken == before && !SyntaxFacts.IsInTypeOnlyContext(generic))
                return (AllOf(generic).Span.End, value);
            return (node.Span.End, name);
        }
        node = AllOf(node);
        if (node.Parent is AssignmentExpressionSyntax { Parent: not InitializerExpressionSyntax } assignment && assignment.Left == node) node = assignment;
        // C# reads a name alone in ( ) as a type.
        var isCall = node.Parent is ExpressionStatementSyntax or ParenthesizedExpressionSyntax || node.Parent is ForStatementSyntax loop && loop.Incrementors.Any(step => step == node)
            || node.Parent is ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax { ReturnType: PredefinedTypeSyntax { Keyword: var gives } } } && gives.IsKind(SyntaxKind.VoidKeyword);
        return (node.Span.End, isCall ? call : value);

        static SyntaxNode AllOf(SyntaxNode node)
        {
            if (node.Parent is MemberAccessExpressionSyntax access && access.Name == node) node = access;
            while (node.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax or PostfixUnaryExpressionSyntax && node.Parent.SpanStart == node.SpanStart) node = node.Parent;
            return node;
        }
    }

    // What is wrong when a file changes again and again and somebody asks close behind each change: who has seen the other texts has to say the same as who sees
    // only this one.
    public static IEnumerable<string> Forgetful(SourceText[] files, int number, IEnumerable<Edit> edits, Tcs tcs)
    {
        var program = tcs.With(files);
        var kept = Finder.Make();
        foreach (var edit in edits)
        {
            var text = edit.In(files[number]).Text;
            program[tcs.Count + number] = Tcs.Read(text, files[number].IsLibrary, tcs.Count + number);
            var tokens = Tcs.TokensOf(text);
            var first = tokens.TakeWhile(token => token.Start < edit.At.Start).Count();
            var other = Finder.Make();
            foreach (var place in tokens.Skip(first - 1).Take(4))
                if (Show(Ask(kept, program, tcs.Count + number, place.Start)) is var told && Show(Ask(other, program, tcs.Count + number, place.Start)) is var wanted && told != wanted)
                    yield return $"{edit.Of(files[number])}, at byte {place.Start}: {told}\n  and one that has seen no other text: {wanted}";
        }

        static string Show(Candidates answer) => $"{string.Join(" ", answer.Names.Select(one => $"{one.Name}{one.Parameters}:{one.Type}@{one.At?.File}:{one.At?.Start}{one.Then}{(one.Fits ? "!" : "")}"))} ({answer.Why}) {(answer.OnlyNames ? "only names" : "")} {(answer.Call is { } call ? Text(call) : "")}";
    }

    // Only the types that the call writes say which one of two interfaces of a class the method extends, and there are none of them yet.
    static bool IsUnclear(SyntaxNode node, SemanticModel model) => node is GenericNameSyntax && node.Parent is MemberAccessExpressionSyntax access
        && model.GetTypeInfo(access.Expression).Type is { } type && type.AllInterfaces.GroupBy(one => one.OriginalDefinition, SymbolEqualityComparer.Default).Any(same => same.Count() > 1);

    // Whether tcs looks the name up, or makes it there.
    static bool IsName(SyntaxToken token)
    {
        if (token.Parent is PredefinedTypeSyntax) return !token.IsKind(SyntaxKind.VoidKeyword);
        if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText is "" or "_" or "var") return false;
        // A game has what is in these without a using, or not at all.
        if (token.ValueText is "TinyInside" or "TinySystem" && !token.SyntaxTree!.FilePath.EndsWith(".ref.cs")) return false;
        // A loop gets its name where a statement can begin.
        if (token.Parent is LabeledStatementSyntax) return false;
        // Only a library says what a type parameter has to be.
        if (token.Parent!.FirstAncestorOrSelf<TypeParameterConstraintClauseSyntax>() != null) return false;
        return token.Parent.FirstAncestorOrSelf<AttributeSyntax>() == null && !(token.ValueText == "Exception" && token.Parent.Parent is ObjectCreationExpressionSyntax { Parent: ThrowStatementSyntax or ThrowExpressionSyntax });
    }

    public static Candidates Ask(Finder finder, TinySystem.List<Parsed> program, int file, int at) =>
        Parser.ParseUpTo(program[file], at) is { } cut ? finder.Find(program, cut, at) : new([], "", false, null);

    static string? Difference(Candidates answer, string expected, TinySystem.List<Parsed> program, int file)
    {
        var names = answer.Names.Select(one => one.Name).ToArray();
        var all = $"{string.Join(" ", names.Take(40))}{(names.Length > 40 ? " ..." : "")}{(answer.Why == "" ? "" : $" ({answer.Why})")}";
        if (expected.StartsWith('!')) return names.Length == 0 && answer.Why == expected[1..].Trim() ? null : $"not `{expected[1..].Trim()}` but {all}";
        if (expected.StartsWith('='))
        {
            var wanted = expected[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var isOpen = wanted.LastOrDefault() == "...";
            if (isOpen) wanted = wanted[..^1];
            return (isOpen ? names.Take(wanted.Length) : names).SequenceEqual(wanted) ? null : $"not `{string.Join(" ", wanted)}` but {all}";
        }
        if (expected.StartsWith('*'))
        {
            var seen = string.Join(" ", answer.OnlyNames ? answer.Names.Where(one => one.Fits).Select(one => one.Name.Replace(' ', '_')) : []);
            return seen == expected[1..].Trim() ? null : $"not `{expected[1..].Trim()}` but `{seen}` before anything is typed{(answer.OnlyNames ? "" : ", as other things can stand there")}";
        }
        if (expected.StartsWith('('))
        {
            var call = answer.Call is { } known ? Text(known) : "";
            return call == expected[1..].Trim() || expected.Length > 1 && call.StartsWith($"{expected[1..].Trim()}: ") ? null : $"not in the call `{expected[1..].Trim()}` but in `{call}`";
        }
        if (expected.StartsWith('+'))
        {
            var whole = answer.Names.Select(one => $"{one.Name}{one.Then}".Replace(' ', '_')).ToArray();
            var lack = expected[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(whole).ToArray();
            return lack.Length == 0 ? null : $"no {string.Join(" ", lack)} in {string.Join(" ", whole.Take(40))}";
        }
        expected = expected.Trim();
        if (Told.Match(expected) is { Success: true } told)
        {
            var (name, text) = (told.Groups[1].Value, told.Groups[2].Value);
            var found = answer.Names.Where(one => one.Name.TrimEnd(':') == name).Select(one => Text(one, program, file)).ToArray();
            return found.Any(one => one == text || one.StartsWith($"{text},") || one.StartsWith($"{text}:")) ? null : $"{name} is not `{text}` but {(found.Length == 0 ? $"not among {all}" : string.Join(" and ", found))}";
        }
        var words = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var missing = words.Where(word => !word.StartsWith('-') && !names.Contains(word)).ToArray();
        var wrong = words.Where(word => word.StartsWith('-') && names.Contains(word[1..])).ToArray();
        return missing.Length + wrong.Length == 0 ? null : $"{(missing.Length > 0 ? $"no {string.Join(" ", missing)}, " : "")}{(wrong.Length > 0 ? $"but {string.Join(" ", wrong.Select(word => word[1..]))}, " : "")}in {all}";
    }

    static string Text(CallAt call)
    {
        var parameters = call.Parameters.Select((one, i) => i == call.At ? $"[{one}]" : one);
        return $"{call.Name}({string.Join(", ", parameters)}){(call.Others == 0 ? "" : $" +{call.Others}")}{(call.Doc == "" ? "" : $": {call.Doc.Replace("\n", "\\n")}")}";
    }

    static string Text(Candidate one, TinySystem.List<Parsed> program, int file)
    {
        var text = string.Join(" ", new[] { Cli.NamesAt.WordFor(one.Kind), one.Parameters, one.Type }.Where(part => part != ""));
        if (one.At is { } at) text += $", {(at.File == file ? "" : $"{Path.GetFileName(program[at.File].File.Path)} ")}line {LineOf(program[at.File], at.Start)}";
        return one.Doc == "" ? text : $"{text}: {one.Doc.Replace("\n", "\\n")}";
    }

    // Counted from the first line of the case that has something in it, so that a case can move in its file.
    static int LineOf(Parsed file, int at)
    {
        var first = file.Text.Split('\n').TakeWhile(line => line == "").Count();
        return Lines.At(file.File.LineStarts, at) + 1 - first;
    }

}
