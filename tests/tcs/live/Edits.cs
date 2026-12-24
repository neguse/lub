using Parse;
using Syntax;

namespace LiveTests;

// Random edits, as a writer makes them, and as nobody would. Each takes the files as they are now and gives them as they are after it, or null
// where it finds nothing to take hold of.
sealed class Edits(Random random, Doc[] first)
{
    delegate Doc[]? Edit(Doc[] now);

    // The files as they once were, for whoever takes an edit back.
    readonly List<Doc[]> before = [first];
    string what = "";

    // Names that nobody has yet, and with luck come up again later.
    static readonly string[] fresh = ["Extra", "More", "Fresh", "Zz", "Other", "Spare", "Added", "Twin"];
    static readonly string[] types = ["int", "float", "bool", "string", "byte", "long", "double", "int?", "string?", "List<int>", "List<string>"];
    static readonly string[] operators = ["+", "-", "*", "/", "%", "==", "!=", "<", ">", "<=", ">=", "&&", "||", "&", "|", "??", "=", "+="];

    public (string What, Doc[] Files) Next(Doc[] now)
    {
        while (true)
        {
            var edit = Pick(choices);
            what = edit.Name;
            if (edit.Make(this)(now) is not { } made) continue;
            before.Add(made);
            if (before.Count > 40) before.RemoveAt(random.Next(1, before.Count));
            return (what, made);
        }
    }

    // How often each comes up. What more than one step of Bind has to notice comes up most.
    static readonly (string Name, int Weight, Func<Edits, Edit> Make)[] choices = [
        ("a blank line", 6, x => x.BlankLine),
        ("a comment", 5, x => x.Comment),
        ("saved again", 1, x => x.Again),
        ("a statement away", 6, x => x.DeleteStatement),
        ("a statement twice", 4, x => x.RepeatStatement),
        ("a statement moved", 4, x => x.MoveStatement),
        ("a statement in an if", 2, x => x.WrapStatement),
        ("another literal", 10, x => x.ChangeLiteral),
        ("another expression", 3, x => x.ReplaceExpression),
        ("a call on something else", 8, x => x.ReplaceInCall),
        ("another name", 4, x => x.ReplaceName),
        ("another sign", 2, x => x.ReplaceSign),
        ("a token away", 2, x => x.DeleteToken),
        ("a token twice", 1, x => x.RepeatToken),
        ("a member away", 6, x => x.DeleteMember),
        ("a member twice", 3, x => x.CopyMember),
        ("a member moved", 5, x => x.MoveMember),
        ("a new member", 8, x => x.AddMember),
        ("the same mistake twice", 4, x => x.MistakeTwice),
        ("a new member away", 7, x => x.DeleteNew),
        ("a static moved", 5, x => x.MoveStatic),
        ("a value from another static", 7, x => x.ValueFromAnother),
        ("a circle of values", 5, x => x.Circle),
        ("another access", 6, x => x.ChangeAccess),
        ("another const", 8, x => x.ChangeConst),
        ("a parameter or part more", 8, x => x.AddParameter),
        ("a parameter or part less", 5, x => x.DeleteParameter),
        ("parameters or parts swapped", 3, x => x.SwapParameters),
        ("another default", 6, x => x.ChangeDefault),
        ("another type of something", 7, x => x.ChangeType),
        ("a case or a name more", 6, x => x.AddCase),
        ("a case or a name less", 6, x => x.DeleteCase),
        ("an interface more or less", 6, x => x.ChangeInterfaces),
        ("a T more or less", 3, x => x.ChangeVariables),
        ("another kind of type", 2, x => x.ChangeKind),
        ("a type away", 4, x => x.DeleteType),
        ("a type twice", 4, x => x.CopyType),
        ("a type moved", 5, x => x.MoveType),
        ("a type with a name of the library", 4, x => x.AddLikeLibrary),
        ("a type with a name of the library away", 4, x => x.DeleteLikeLibrary),
        ("a file away", 2, x => x.DeleteFile),
        ("a new file", 2, x => x.AddFile),
        ("another namespace", 4, x => x.ChangeNamespace),
        ("a using more or less", 5, x => x.ChangeUsing),
        ("another name everywhere", 10, x => x.RenameEverywhere),
        ("another name in one file", 3, x => x.RenameInFile),
        ("another name in one place", 3, x => x.RenameOnce),
        ("everything as it was before", 4, x => x.Undo),
        ("a file as it was before", 5, x => x.UndoFile)];

    static readonly int weight = choices.Sum(choice => choice.Weight);

    (string Name, int Weight, Func<Edits, Edit> Make) Pick((string, int, Func<Edits, Edit>)[] all)
    {
        var at = random.Next(weight);
        foreach (var choice in choices)
            if ((at -= choice.Weight) < 0) return choice;
        return choices[0];
    }

    T? Any<T>(IReadOnlyList<T> all) where T : class => all.Count == 0 ? null : all[random.Next(all.Count)];
    T? AnyOf<T>(IReadOnlyList<T> all) where T : struct => all.Count == 0 ? null : all[random.Next(all.Count)];
    bool Chance(double p) => random.NextDouble() < p;

    // A file of the program itself, now and then one of its library.
    Doc? File(Doc[] now)
    {
        var isLibrary = Chance(0.08);
        return Any([.. now.Where(doc => doc.IsLibrary == isLibrary && doc.Text != "")]) ?? Any([.. now.Where(doc => doc.Text != "")]);
    }

    static Doc[] With(Doc[] now, params Doc[] changed)
    {
        var after = now.ToArray();
        foreach (var doc in changed) after[doc.Number] = doc;
        return after;
    }

    string NewName(Doc[] now)
    {
        if (Chance(0.6)) return fresh[random.Next(fresh.Length)];
        return File(now) is { } file && AnyOf([.. file.Outline.Tokens.Where(token => token.Kind == TokenKind.Name)]) is { } token ? token.Text : "Extra";
    }

    string NewType(Doc[] now)
    {
        if (Chance(0.5)) return types[random.Next(types.Length)];
        if (File(now) is { } file && Any(file.Outline.Types) is { } type) return Chance(0.2) ? $"{type.At.Name}?" : type.At.Name;
        return "int";
    }

    static T? Any<T>(Random random, IReadOnlyList<T> all) where T : struct => all.Count == 0 ? null : all[random.Next(all.Count)];
    (Declaration Type, Piece At)? Any(IReadOnlyList<(Declaration Type, Piece At)> all) => Any(random, all);
    (int Type, bool IsField, Piece At)? Any(IReadOnlyList<(int Type, bool IsField, Piece At)> all) => Any(random, all);

    // ---- What says nothing

    int LineStart(Doc file)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < file.Bytes.Length; i++)
            if (file.Bytes[i] == '\n') starts.Add(i + 1);
        return starts[random.Next(starts.Count)];
    }

    Doc[]? BlankLine(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var at = LineStart(file);
        return With(now, file.With((at, at, "\n")));
    }

    Doc[]? Comment(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        if (Chance(0.5))
        {
            var line = LineStart(file);
            return With(now, file.With((line, line, Chance(0.3) ? "/// \n" : "// what is this\n")));
        }
        if (AnyOf(file.Outline.Tokens) is not { } token) return null;
        return With(now, file.With((token.Start, token.Start, "/* here */ ")));
    }

    Doc[]? Again(Doc[] now) => File(now) is { } file ? With(now, file.With(file.Text)) : null;

    // ---- Inside of bodies

    (Doc File, TinySystem.List<StatementSyntax> Block, StatementSyntax Statement)? Statement(Doc[] now)
    {
        if (File(now) is not { } file || Any([.. file.Outline.Blocks.Where(block => block.Count > 0)]) is not { } block) return null;
        return (file, block, block[random.Next(block.Count)]);
    }

    Doc[]? DeleteStatement(Doc[] now) => Statement(now) is var (file, _, one) ? With(now, file.With((one.At.Start, one.At.End, ""))) : null;

    Doc[]? RepeatStatement(Doc[] now) => Statement(now) is var (file, _, one) ? With(now, file.With((one.At.End, one.At.End, $" {file.Of(one.At)}"))) : null;

    // Within its block most of the time, otherwise anywhere.
    Doc[]? MoveStatement(Doc[] now)
    {
        if (Statement(now) is not var (file, block, one)) return null;
        if (Chance(0.3) && Statement(now) is var (into, _, there)) return With(now, into.With((there.At.Start, there.At.Start, $"{file.Of(one.At)}\n")));
        var other = block[random.Next(block.Count)];
        return other.At == one.At ? null : With(now, file.With((one.At.Start, one.At.End, file.Of(other.At)), (other.At.Start, other.At.End, file.Of(one.At))));
    }

    Doc[]? WrapStatement(Doc[] now) => Statement(now) is var (file, _, one) ? With(now, file.With((one.At.Start, one.At.Start, "if (true)\n{\n"), (one.At.End, one.At.End, "\n}"))) : null;

    static bool IsLiteral(ExpressionSyntax one) => one.Form is NumberSyntax or StringSyntax or BoolSyntax;

    Doc[]? ChangeLiteral(Doc[] now)
    {
        if (File(now) is not { } file || AnyOf([.. file.Outline.Expressions.Where(IsLiteral)]) is not { } one) return null;
        return With(now, Changed(file, one));
    }

    Doc Changed(Doc file, ExpressionSyntax one)
    {
        // ++ is a 1 that nobody has written.
        if (one.Form is NumberSyntax number && file.Of(one.At) == number.Text) return file.With((one.At.Start, one.At.End, NumberLike(number.Text)));
        if (one.Form is BoolSyntax flag) return file.With((one.At.Start, one.At.End, flag.Value ? "false" : "true"));
        return one.Form is StringSyntax ? file.With((one.At.Start, one.At.End, $"\"{fresh[random.Next(fresh.Length)]}\"")) : file.With(file.Text);
    }

    string NumberLike(string text) => random.Next(6) switch
    {
        0 => $"{random.Next(300)}",
        1 => $"{random.Next(300)}f",
        2 => text.EndsWith('f') || text.EndsWith('L') ? text[..^1] : $"{text}L",
        3 => $"-{text}",
        _ => text.All(char.IsAsciiDigit) && text.Length < 9 ? $"{int.Parse(text) + 1}" : text.EndsWith('f') ? $"{random.Next(9)}.5f" : $"{random.Next(9)}.5",
    };

    Doc[]? ReplaceExpression(Doc[] now)
    {
        if (File(now) is not { } file || AnyOf(file.Outline.Expressions) is not { } one || AnyOf(file.Outline.Expressions) is not { } other) return null;
        return With(now, file.With((one.At.Start, one.At.End, file.Of(other.At))));
    }

    // What a method is called on, or an argument, becomes what stands at such a place elsewhere: that fits more often than any other expression.
    Doc[]? ReplaceInCall(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var ofMethod = Chance(0.6);
        List<ExpressionSyntax> all = [];
        foreach (var expression in file.Outline.Expressions)
            if (expression.Form is InvocationSyntax call)
            {
                if (ofMethod && call.Method.Form is MemberSyntax method) all.Add(method.Of);
                if (ofMethod) continue;
                foreach (var argument in call.Arguments)
                    if (argument.Value is ExpressionSyntax value) all.Add(value);
            }
        return AnyOf(all) is { } one && AnyOf(all) is { } other ? With(now, file.With((one.At.Start, one.At.End, file.Of(other.At)))) : null;
    }

    Doc[]? ReplaceName(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var names = file.Outline.Tokens.Where(token => token.Kind == TokenKind.Name).ToList();
        return AnyOf(names) is { } one && AnyOf(names) is { } other ? With(now, file.With((one.Start, one.End, other.Text))) : null;
    }

    Doc[]? ReplaceSign(Doc[] now)
    {
        if (File(now) is not { } file || AnyOf([.. file.Outline.Tokens.Where(token => operators.Contains(file.Between(token.Start, token.End)))]) is not { } one) return null;
        return With(now, file.With((one.Start, one.End, operators[random.Next(operators.Length)])));
    }

    Doc[]? DeleteToken(Doc[] now) => File(now) is { } file && AnyOf(file.Outline.Tokens) is { } one ? With(now, file.With((one.Start, one.End, ""))) : null;

    Doc[]? RepeatToken(Doc[] now) =>
        File(now) is { } file && AnyOf(file.Outline.Tokens) is { } one ? With(now, file.With((one.Start, one.Start, $"{file.Between(one.Start, one.End)} "))) : null;

    // ---- Members

    (Doc File, int Type, Piece At, bool IsField)? Member(Doc[] now, Func<Doc, Piece, bool> takes)
    {
        if (File(now) is not { } file || Any([.. file.Outline.Members.Where(member => takes(file, member.At))]) is not { } one) return null;
        return (file, one.Type, one.At, one.IsField);
    }

    (Doc File, int Type, Piece At, bool IsField)? Member(Doc[] now) => Member(now, (_, _) => true);

    Doc[]? DeleteMember(Doc[] now) => Member(now) is var (file, _, one, _) ? With(now, file.With((one.Start, one.End, ""))) : null;

    static string Renamed(Doc file, int start, int end, string from, string to)
    {
        var part = file.Outline.Tokens.Where(token => token.Kind == TokenKind.Name && token.Start >= start && token.End <= end && token.Text == from);
        return new Doc(0, "", false, file.Between(start, end)).With([.. part.Select(token => (token.Start - start, token.End - start, to))]).Text;
    }

    Doc[]? CopyMember(Doc[] now)
    {
        if (Member(now) is not var (file, _, one, _)) return null;
        var text = Renamed(file, one.Start, one.End, one.Name, Chance(0.8) ? NewName(now) : one.Name);
        if (Chance(0.7)) return With(now, file.With((one.End, one.End, $"\n    {text}")));
        return Member(now) is var (into, _, there, _) ? With(now, into.With((there.End, there.End, $"\n    {text}"))) : null;
    }

    Doc[]? MoveMember(Doc[] now)
    {
        if (Member(now) is not var (file, type, one, _)) return null;
        var own = file.Outline.Members.Where(member => member.Type == type && member.At != one).ToList();
        if (Chance(0.7) && Any(own) is { } beside)
        {
            var (first, second) = beside.At.Start < one.Start ? (beside.At, one) : (one, beside.At);
            return With(now, file.With((first.Start, first.End, file.Between(second.Start, second.End)), (second.Start, second.End, file.Between(first.Start, first.End))));
        }
        if (Member(now) is not var (into, _, there, _) || there == one) return null;
        var text = file.Between(one.Start, one.End);
        if (into != file) return With(now, file.With((one.Start, one.End, "")), into.With((there.Start, there.Start, $"{text}\n    ")));
        return With(now, file.With((one.Start, one.End, ""), (there.Start, there.Start, $"{text}\n    ")));
    }

    Doc[]? AddMember(Doc[] now)
    {
        var name = NewName(now);
        var type = NewType(now);
        string[] forms = [
            $"public int {name} = 3;", $"int {name} = 4;", $"public required {type} {name};", $"public {type} {name} = [];", $"public {type} {name} = null;",
            $"public const int {name} = {random.Next(4)};", $"const string {name} = \"a\";", $"public static int {name} = 1;", $"public static readonly {type} {name} = new {type} {{ }};",
            $"public static int {name}(int a, int b = 2) => a + b;", $"public int {name}() => 1;", $"public void {name}({type} a)\n    {{\n    }}",
            $"public static string {name}(this {type} a) => \"x\";", $"public static {type} {name}({type} a) => a;", $"public static T {name}<T>(T a) => a;",
            $"public static {type} operator +({type} a, {type} b) => a;", $"static List<{type}> {name} = [];"];
        var text = forms[random.Next(forms.Length)];
        if (Member(now) is var (file, _, one, _) && Chance(0.8)) return With(now, file.With(Chance(0.5) ? (one.Start, one.Start, $"{text}\n    ") : (one.End, one.End, $"\n    {text}")));
        // Behind the { of a type, which may have no member yet.
        if (File(now) is not { } other || Any(other.Outline.Types) is not { } at) return null;
        if (other.Outline.Brackets(other.Outline.TokenAt(at.At.Start), TokenKind.OpenBrace, TokenKind.CloseBrace) is not var (open, _)) return null;
        var end = other.Outline.Tokens[open].End;
        return end > at.At.End ? null : With(now, other.With((end, end, $"\n    {text}")));
    }

    // What is wrong with a type is said where the program first asks for it, so the first of them away has to leave the second.
    Doc[]? MistakeTwice(Doc[] now)
    {
        var type = Chance(0.5) ? "List<int>" : NewType(now);
        string[] forms = [
            "static Dictionary<TYPE, int> NAME = [];", "public static HashSet<TYPE> NAME(HashSet<TYPE> a) => a;", "static bool NAME(List<TYPE> a, TYPE b) => a.Contains(b);",
            "static List<TYPE> NAME(List<TYPE> a) => a.OrderBy(one => one);", "static int NAME(TYPE a) => a.Zz;", "static bool NAME(TYPE a, TYPE b) => a == b;",
            "public TYPE NAME(List<TYPE> a) => a.Max(one => one);"];
        var form = forms[random.Next(forms.Length)].Replace("TYPE", type);
        if (Member(now) is not var (file, _, one, _) || Member(now) is not var (other, _, there, _) || one == there) return null;
        var (first, second) = (form.Replace("NAME", NewName(now)), form.Replace("NAME", NewName(now)));
        return file == other
            ? With(now, file.With((one.End, one.End, $"\n    {first}"), (there.End, there.End, $"\n    {second}")))
            : With(now, file.With((one.End, one.End, $"\n    {first}")), other.With((there.End, there.End, $"\n    {second}")));
    }

    Doc[]? DeleteNew(Doc[] now)
    {
        var all = now.SelectMany(doc => doc.Outline.Members.Where(member => fresh.Contains(member.At.Name)).Select(member => (Doc: doc, member.At))).ToList();
        return Any(random, all) is var (file, one) ? With(now, file.With((one.Start, one.End, ""))) : null;
    }

    static string Head(Doc file, Piece member) => file.Between(member.Start, Math.Min(member.End, member.Start + 60));

    // The statics of a type get their values from top to bottom.
    Doc[]? MoveStatic(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var all = file.Outline.Members.Where(member => member.IsField && Head(file, member.At) is var head && (head.Contains("static ") || head.Contains("const "))).ToList();
        if (Any(all) is not var (type, _, one) || Any([.. all.Where(member => member.Type == type && member.At != one)]) is not var (_, _, other)) return null;
        var (first, second) = one.Start < other.Start ? (one, other) : (other, one);
        return With(now, Chance(0.5)
            ? file.With((first.Start, first.End, file.Between(second.Start, second.End)), (second.Start, second.End, file.Between(first.Start, first.End)))
            : file.With((first.Start, first.End, ""), (second.End, second.End, $"\n    {file.Between(first.Start, first.End)}")));
    }

    // Now and then both ways, so that neither can have a value.
    Doc[]? ValueFromAnother(Doc[] now)
    {
        List<(Doc File, string Name, ExpressionSyntax Value)> all = [];
        var isLibrary = Chance(0.1);
        foreach (var doc in now.Where(doc => doc.IsLibrary == isLibrary))
            foreach (var (type, at) in doc.Outline.Types)
                foreach (var field in type switch { ClassDeclaration x => x.Fields, ValueDeclaration x => x.Fields, UnionDeclaration x => x.Fields, _ => [] })
                    if (field.Kind != FieldKind.Instance && field.Initial is { } value) all.Add((doc, $"{at.Name}.{field.Name.Text}", value));
        if (all.Count < 2) return null;
        var (one, other) = (all[random.Next(all.Count)], all[random.Next(all.Count)]);
        if (one.Name == other.Name) return null;
        (int, int, string) set((Doc File, string Name, ExpressionSyntax Value) to, string from) =>
            (to.Value.At.Start, to.Value.At.End, Chance(0.3) ? $"{from} + 1" : from);
        if (Chance(0.6)) return With(now, one.File.With(set(one, other.Name)));
        return one.File == other.File
            ? With(now, one.File.With(set(one, other.Name), set(other, one.Name)))
            : With(now, one.File.With(set(one, other.Name)), other.File.With(set(other, one.Name)));
    }

    // A union that holds a value that holds the union: such a case lies in a box. Without a union in it, no such value can be.
    Doc[]? Circle(Doc[] now)
    {
        if (Any([.. now.Where(doc => !doc.IsLibrary && doc.Text != "")]) is not { } file) return null;
        var all = file.Outline.Types.Where(type => type.Type is ValueDeclaration or UnionDeclaration).ToList();
        if (Any(all) is not var (first, one) || Any(all) is not var (second, other)) return null;
        (int, int, string)? holds(Declaration type, Piece at, string what)
        {
            if (file.Outline.Brackets(file.Outline.TokenAt(at.Start), TokenKind.OpenParen, TokenKind.CloseParen) is not var (open, close)) return null;
            var end = file.Outline.Tokens[close].Start;
            var comma = close == open + 1 ? "" : ", ";
            return (end, end, type is UnionDeclaration ? $"{comma}{what}" : $"{comma}{what}{(Chance(0.3) ? "?" : "")} {NewName(now)}");
        }
        if (holds(first, one, other.Name) is not { } there) return null;
        if (one == other || Chance(0.4)) return With(now, file.With(there));
        return holds(second, other, one.Name) is { } back ? With(now, file.With(there, back)) : null;
    }

    static readonly (string From, string To)[] accesses = [
        ("public ", ""), ("public ", ""), ("static ", ""), ("readonly ", ""), ("const ", "static readonly "), ("static readonly ", "const "), ("static readonly ", "static "),
        ("const ", "static "), ("required ", ""), ("this ", ""), ("internal ", "public ")];

    Doc[]? ChangeAccess(Doc[] now)
    {
        if (Member(now) is not var (file, _, one, _)) return null;
        var text = file.Between(one.Start, one.End);
        var (from, to) = accesses[random.Next(accesses.Length)];
        if (text.IndexOf(from) is >= 0 and < 60 and var at) return With(now, file.With((one.Start, one.End, $"{text[..at]}{to}{text[(at + from.Length)..]}")));
        return text.StartsWith("public ") ? null : With(now, file.With((one.Start, one.Start, Chance(0.7) ? "public " : "static ")));
    }

    Doc[]? ChangeConst(Doc[] now)
    {
        if (Member(now, (file, member) => file.Between(member.Start, Math.Min(member.End, member.Start + 30)) is var head && (head.Contains("const ") || head.Contains("readonly "))) is not var (file, _, one, _)) return null;
        var inside = file.Outline.Expressions.Where(expression => IsLiteral(expression) && expression.At.Start >= one.Start && expression.At.End <= one.End).ToList();
        return AnyOf(inside) is { } literal ? With(now, Changed(file, literal)) : null;
    }

    // ---- Parameters and parts

    (Doc File, TinySystem.List<ParameterSyntax> List, int Start, int End)? List(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        // Every second time the parts of a value, which there are not many of.
        var heads = file.Outline.Types.Where(type => type.Type is ValueDeclaration).Select(type => Bind.Names.HeadingOf(type.Type).Name.At).ToHashSet();
        var all = file.Outline.Parameters.Where(one => heads.Contains(one.Head)).ToList();
        if (all.Count == 0 || Chance(0.5)) all = file.Outline.Parameters;
        if (Any(random, all) is not var (head, list)) return null;
        if (file.Outline.Brackets(file.Outline.TokenAt(head.End), TokenKind.OpenParen, TokenKind.CloseParen) is not var (open, close)) return null;
        return (file, list, file.Outline.Tokens[open].End, file.Outline.Tokens[close].Start);
    }

    Doc[]? AddParameter(Doc[] now)
    {
        if (List(now) is not var (file, list, start, end)) return null;
        var value = random.Next(4) switch { 0 => "", 1 => " = null", _ => $" = {random.Next(5)}" };
        var text = $"{(value == " = null" ? "int?" : value == "" ? NewType(now) : "int")} {NewName(now)}{value}";
        if (list.Count == 0) return With(now, file.With((start, end, text)));
        return With(now, file.With(Chance(0.8) ? (end, end, $", {text}") : (list[0].Type.At.Start, list[0].Type.At.Start, $"{text}, ")));
    }

    static string Text(Doc file, ParameterSyntax one) => file.Between(one.Type.At.Start, one.Default is { } value ? value.At.End : one.Name.At.End);

    static Doc WithList(Doc file, int start, int end, List<string> texts) => file.With((start, end, string.Join(", ", texts)));

    Doc[]? DeleteParameter(Doc[] now)
    {
        if (List(now) is not var (file, list, start, end) || list.Count == 0) return null;
        var texts = list.Select(one => Text(file, one)).ToList();
        texts.RemoveAt(random.Next(texts.Count));
        return With(now, WithList(file, start, end, texts));
    }

    Doc[]? SwapParameters(Doc[] now)
    {
        if (List(now) is not var (file, list, start, end) || list.Count < 2) return null;
        var texts = list.Select(one => Text(file, one)).ToList();
        var (i, j) = (random.Next(texts.Count), random.Next(texts.Count));
        (texts[i], texts[j]) = (texts[j], texts[i]);
        return i == j ? null : With(now, WithList(file, start, end, texts));
    }

    Doc[]? ChangeDefault(Doc[] now)
    {
        if (List(now) is not var (file, list, _, _) || list.Count == 0) return null;
        var one = list.Where(parameter => parameter.Default != null && Chance(0.8)).Append(list[list.Count - 1]).First();
        if (one.Default is not { } value) return With(now, file.With((one.Name.At.End, one.Name.At.End, Chance(0.7) ? " = 1" : " = null")));
        return With(now, Chance(0.3) ? file.With((one.Name.At.End, value.At.End, "")) : IsLiteral(value) ? Changed(file, value) : file.With((value.At.Start, value.At.End, "2")));
    }

    Doc[]? ChangeType(Doc[] now)
    {
        if (File(now) is not { } file || AnyOf(file.Outline.TypeNames) is not { } one) return null;
        var text = file.Of(one.At);
        return With(now, file.With((one.At.Start, one.At.End, random.Next(5) switch { 0 => $"{text}?", 1 => $"List<{text}>", _ => NewType(now) })));
    }

    // ---- Types

    (Doc File, Declaration Type, Piece At)? Type(Doc[] now, Func<Declaration, bool> takes)
    {
        if (File(now) is not { } file || Any([.. file.Outline.Types.Where(type => takes(type.Type))]) is not { } one) return null;
        return (file, one.Type, one.At);
    }

    // Where the cases of a union or the names of an enum stand, and what they are.
    (Doc File, int Start, int End, List<string> Texts)? Cases(Doc[] now)
    {
        if (Type(now, type => type is UnionDeclaration or EnumDeclaration) is not var (file, type, at)) return null;
        var from = file.Outline.TokenAt(at.Start);
        var texts = type switch
        {
            UnionDeclaration x => x.Cases.Select(one => file.Of(one.At)).ToList(),
            EnumDeclaration x => x.Members.Select(one => file.Between(one.Name.At.Start, one.Number is { } number ? number.At.End : one.Name.At.End)).ToList(),
            _ => [],
        };
        var brackets = type is UnionDeclaration ? file.Outline.Brackets(from, TokenKind.OpenParen, TokenKind.CloseParen) : file.Outline.Brackets(from, TokenKind.OpenBrace, TokenKind.CloseBrace);
        return brackets is var (open, close) ? (file, file.Outline.Tokens[open].End, file.Outline.Tokens[close].Start, texts) : null;
    }

    Doc[]? AddCase(Doc[] now)
    {
        if (Cases(now) is not var (file, start, end, texts)) return null;
        texts.Insert(random.Next(texts.Count + 1), Chance(0.5) ? NewType(now) : NewName(now));
        return With(now, WithList(file, start, end, texts));
    }

    Doc[]? DeleteCase(Doc[] now)
    {
        if (Cases(now) is not var (file, start, end, texts) || texts.Count == 0) return null;
        var i = random.Next(texts.Count);
        if (Chance(0.4)) (texts[0], texts[i]) = (texts[i], texts[0]);
        else texts.RemoveAt(i);
        return With(now, WithList(file, start, end, texts));
    }

    Doc[]? ChangeInterfaces(Doc[] now)
    {
        if (Type(now, type => type is ClassDeclaration x && !x.IsStatic) is not var (file, type, at) || type is not ClassDeclaration made) return null;
        var texts = made.Interfaces.Select(one => file.Of(one.At)).ToList();
        if (texts.Count > 0 && Chance(0.6)) texts.RemoveAt(random.Next(texts.Count));
        else
        {
            var known = now.SelectMany(doc => doc.Outline.Types).Where(one => one.Type is InterfaceDeclaration).Select(one => one.At.Name).Distinct().ToList();
            texts.Add(Any(known) ?? "IExtra");
        }
        return WithInterfaces(file, made, at, texts) is { } edit ? With(now, file.With(edit)) : null;
    }

    // The edit after which a class names these interfaces and no others.
    public static (int Start, int End, string Text)? WithInterfaces(Doc file, ClassDeclaration made, Piece at, List<string> texts)
    {
        if (file.Outline.Brackets(file.Outline.TokenAt(at.Start), TokenKind.OpenBrace, TokenKind.CloseBrace) is not var (open, _)) return null;
        var brace = file.Outline.Tokens[open].Start;
        var start = made.Interfaces.Count > 0 ? file.Outline.Tokens.FindLast(token => token.Kind == TokenKind.Colon && token.End <= made.Interfaces[0].At.Start).Start : brace;
        return (start, brace, $"{(texts.Count == 0 ? "" : $" : {string.Join(", ", texts)}")}\n");
    }

    Doc[]? ChangeVariables(Doc[] now)
    {
        if (Type(now, type => type is not EnumDeclaration) is not var (file, type, at)) return null;
        var heading = Bind.Names.HeadingOf(type);
        if (heading.Parameters.Count == 0) return With(now, file.With((heading.Name.At.End, heading.Name.At.End, "<T>")));
        var last = heading.Parameters[heading.Parameters.Count - 1].Name.At;
        if (Chance(0.5)) return With(now, file.With((last.End, last.End, ", T9")));
        var close = file.Outline.Tokens.Find(token => token.Start >= last.End && token.Kind == TokenKind.Greater);
        return With(now, file.With((heading.Name.At.End, close.End, "")));
    }

    static readonly (string From, string To)[] kinds = [
        ("static class", "class"), ("class", "static class"), ("record struct", "union"), ("union", "record struct"), ("class", "interface"), ("interface", "class"), ("internal ", "")];

    Doc[]? ChangeKind(Doc[] now)
    {
        if (Type(now, _ => true) is not var (file, _, at)) return null;
        var (from, to) = kinds[random.Next(kinds.Length)];
        return file.Between(at.Start, at.End).StartsWith(from) ? With(now, file.With((at.Start, at.Start + from.Length, to))) : null;
    }

    Doc[]? DeleteType(Doc[] now) => Type(now, _ => true) is var (file, _, at) ? With(now, file.With((at.Start, at.End, ""))) : null;

    Doc[]? CopyType(Doc[] now)
    {
        if (Type(now, _ => true) is not var (file, _, at)) return null;
        var text = Renamed(file, at.Start, at.End, at.Name, Chance(0.9) ? NewName(now) : at.Name);
        var into = Chance(0.6) ? file : File(now) ?? file;
        return With(now, into.With((into.Bytes.Length, into.Bytes.Length, $"\n{text}\n")));
    }

    Doc[]? MoveType(Doc[] now)
    {
        if (Type(now, _ => true) is not var (file, _, at)) return null;
        var text = file.Between(at.Start, at.End);
        if (Chance(0.5) && Any(file.Outline.Types) is { } other && other.At != at)
            return With(now, file.With((at.Start, at.End, file.Between(other.At.Start, other.At.End)), (other.At.Start, other.At.End, text)));
        var into = File(now) ?? file;
        return into == file
            ? With(now, file.With((at.Start, at.End, ""), (file.Bytes.Length, file.Bytes.Length, $"\n{text}\n")))
            : With(now, file.With((at.Start, at.End, "")), into.With((into.Bytes.Length, into.Bytes.Length, $"\n{text}\n")));
    }

    // What a library file means stays the same.
    Doc[]? AddLikeLibrary(Doc[] now)
    {
        if (Any([.. now.Where(doc => doc.IsLibrary && doc.Outline.Types.Count > 0)]) is not { } from || Any(from.Outline.Types) is not var (type, at)) return null;
        if (Any([.. now.Where(doc => !doc.IsLibrary && doc.Text != "")]) is not { } into) return null;
        var parameters = Bind.Names.HeadingOf(type).Parameters;
        var name = parameters.Count == 0 ? at.Name : $"{at.Name}<{string.Join(", ", parameters.Select(parameter => parameter.Name.Text))}>";
        var text = Chance(0.5) ? $"class {name} {{ public int Size = 1; public static int Of(int a) => a; }}" : $"record struct {name}(int Size) {{ public static int Of(int a) => a; }}";
        return With(now, into.With((into.Bytes.Length, into.Bytes.Length, $"\n{text}\n")));
    }

    Doc[]? DeleteLikeLibrary(Doc[] now)
    {
        var names = now.Where(doc => doc.IsLibrary).SelectMany(doc => doc.Outline.Types).Select(type => type.At.Name).ToHashSet();
        var all = now.Where(doc => !doc.IsLibrary).SelectMany(doc => doc.Outline.Types.Where(type => names.Contains(type.At.Name)).Select(type => (Doc: doc, type.At))).ToList();
        return Any(random, all) is var (file, one) ? With(now, file.With((one.Start, one.End, ""))) : null;
    }

    // ---- Files

    Doc[]? DeleteFile(Doc[] now) => Any([.. now.Where(doc => !doc.IsLibrary && doc.Text != "")]) is { } file ? With(now, file.With("")) : null;

    Doc[]? AddFile(Doc[] now)
    {
        if (now.Length > first.Length + 6 || Type(now, _ => true) is not var (file, _, at)) return null;
        var head = file.Outline.Types.Count == 0 ? "" : file.Between(0, file.Outline.Types[0].At.Start);
        var name = Chance(0.8) ? NewName(now) : at.Name;
        return [.. now, new Doc(now.Length, $"New{now.Length}.cs", file.IsLibrary, $"{head}{Renamed(file, at.Start, at.End, at.Name, name)}\n")];
    }

    Doc[]? ChangeNamespace(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var spaces = now.Select(doc => doc.Parsed.Syntax.Namespace is { } own ? own.Text : "").Where(name => name != "").Append("Elsewhere").Distinct().ToList();
        var name = Any(spaces) ?? "Elsewhere";
        if (file.Parsed.Syntax.Namespace is { } there)
        {
            if (Chance(0.7)) return With(now, file.With((there.At.Start, there.At.End, name)));
            var word = file.Outline.Tokens.FindLast(token => token.Kind == TokenKind.Namespace);
            return word.End == 0 ? null : With(now, file.With((word.Start, there.At.End + 1, "")));
        }
        var usings = file.Parsed.Syntax.Usings;
        var at = usings.Count == 0 ? 0 : usings[usings.Count - 1].At.End + 1;
        return With(now, file.With((at, at, $"\nnamespace {name};\n")));
    }

    Doc[]? ChangeUsing(Doc[] now)
    {
        if (File(now) is not { } file) return null;
        var usings = file.Parsed.Syntax.Usings;
        if (usings.Count > 0 && Chance(0.6))
        {
            var one = usings[random.Next(usings.Count)];
            var word = file.Outline.Tokens.FindLast(token => token.Kind == TokenKind.Using && token.End <= one.At.Start);
            return With(now, file.With((word.Start, one.At.End + 1, "")));
        }
        var spaces = now.Select(doc => doc.Parsed.Syntax.Namespace is { } own ? own.Text : "").Where(name => name != "").Append("Elsewhere").Distinct().ToList();
        return With(now, file.With((0, 0, $"using {Any(spaces)};\n")));
    }

    // ---- Names

    // The name of something declared in the file.
    string? Declared(Doc file)
    {
        List<string> names = [.. file.Outline.Types.Select(type => type.At.Name), .. file.Outline.Members.Select(member => member.At.Name), .. file.Outline.Parameters.SelectMany(list => list.List.Select(one => one.Name.Text))];
        foreach (var type in file.Outline.Types)
            if (type.Type is EnumDeclaration x) names.AddRange(x.Members.Select(member => member.Name.Text));
        return Any([.. names.Where(name => name != "" && (char.IsLetter(name[0]) || name[0] == '_'))]);
    }

    static Doc Rename(Doc file, string from, string to)
    {
        var tokens = file.Outline.Tokens.Where(token => token.Kind == TokenKind.Name && token.Text == from).Select(token => (token.Start, token.End, to)).ToArray();
        return tokens.Length == 0 ? file : file.With(tokens);
    }

    Doc[]? RenameEverywhere(Doc[] now)
    {
        if (File(now) is not { } file || Declared(file) is not { } from) return null;
        var to = NewName(now);
        return [.. now.Select(doc => doc.IsLibrary == file.IsLibrary || file.IsLibrary ? Rename(doc, from, to) : doc)];
    }

    Doc[]? RenameInFile(Doc[] now) => File(now) is { } file && Declared(file) is { } from ? With(now, Rename(file, from, NewName(now))) : null;

    Doc[]? RenameOnce(Doc[] now)
    {
        if (File(now) is not { } file || Declared(file) is not { } from) return null;
        return AnyOf([.. file.Outline.Tokens.Where(token => token.Kind == TokenKind.Name && token.Text == from)]) is { } one ? With(now, file.With((one.Start, one.End, NewName(now)))) : null;
    }

    // ---- Back

    // A file that came later is empty then: its number stays its own.
    static Doc[] Padded(Doc[] then, Doc[] now) => [.. then, .. now.Skip(then.Length).Select(doc => doc.With(""))];

    Doc[]? Undo(Doc[] now) => Padded(before[random.Next(Math.Max(0, before.Count - 6), before.Count)], now);

    Doc[]? UndoFile(Doc[] now)
    {
        var then = Padded(before[random.Next(before.Count)], now);
        return Any([.. then.Where(doc => doc != now[doc.Number])]) is { } file ? With(now, file) : null;
    }
}
