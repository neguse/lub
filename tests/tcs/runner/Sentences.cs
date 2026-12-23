using System.Collections.Concurrent;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Parse;

namespace TcsTests;

// The grammar in docs/tcs/language.md, and what it says of the files that tcs reads.
sealed class Sentences
{
    // The tokens for which the grammar has a rule in place of a word.
    static readonly Dictionary<TokenKind, string> Classes = new()
    {
        [TokenKind.Name] = "name",
        [TokenKind.IntegerLiteral] = "integer",
        [TokenKind.RealLiteral] = "real",
        [TokenKind.CharacterLiteral] = "character",
        [TokenKind.InterpolationText] = "text",
    };

    // The names that a rule of the grammar asks for.
    static readonly string[] Known = ["Exception", "Initial"];

    // What the document says in words and not in its rules: a part of the error, and what stands in the document.
    static readonly (string Error, string Said)[] InWords =
    [
        ("there is no type parameter ", "`where` に書くのは、そのメソッドの型引数の名前"),
        ("a where stands behind a method", "型の宣言には書けない"),
        (" has a where already", "1 つの型引数に `where` は 1 つまで"),
        ("a partial method stands in a partial type", "は `partial` の型の中に書く"),
        ("in a switch with statements the rest is written default:", "文の `case _:` は error"),
        ("this number does not fit into a ", "表せる範囲より大きければ error"),
        ("there is no character with this number", "`\\uD83D` のような、文字ではない番号は error である"),
        ("a line of this string begins with the same spaces and tabs", "同じ空白で始まらない行は error"),
        ("ends on the line where it begins", "行の終わりと `//` の注釈は書けない"),
        ("C# reads this < as the beginning of type arguments", "タプルの要素では、`>` の次が名前で、その次が `,` のときも、`<` から `>` までは型引数である"),
        ("C# reads this `or` as a name", "名前、型、`( )` のすぐ後ろには、`or -1` と書けない"),
    ];

    readonly string language;
    readonly Grammar letters; // of chapter 3
    readonly Grammar game;
    readonly Grammar library;
    // The same, but none of the known names is a name in them. Only what is written with them says what was meant.
    readonly Grammar gameWritten;
    readonly Grammar libraryWritten;
    readonly ConcurrentDictionary<(string Rule, string Token), bool> derived = [];
    readonly HashSet<string> kept; // the words that are no names

    public Sentences(string language)
    {
        this.language = language;
        var chapters = language.Split("\n## ").ToDictionary(chapter => chapter.Split('.')[0], RulesIn);
        letters = new Grammar(chapters["3"], isOfLetters: true);
        var rules = chapters["2"] + chapters["3"];
        var classes = string.Concat(Classes.Values.Append("string").Append("raw_string").Select(name => $"{name} : '<{name}>' ;\n"));
        var known = $"name : '<name>' | {string.Join(" | ", Known.Select(name => $"'{name}'"))} ;";
        game = new Grammar(rules, classes + known);
        library = new Grammar(rules, chapters["18"] + classes + known);
        gameWritten = new Grammar(rules, classes);
        libraryWritten = new Grammar(rules, chapters["18"] + classes);
        var named = language.Split("- 名前に使えないのは")[1].Split(" である。")[0].Split('`').Where((_, i) => i % 2 == 1);
        kept = [.. SyntaxFacts.GetReservedKeywordKinds().Select(SyntaxFacts.GetText), .. named, "_"];
    }

    // All words that mean something somewhere in C#.
    public static IEnumerable<string> Keywords => SyntaxFacts.GetKeywordKinds().Select(SyntaxFacts.GetText).Where(word => word.All(char.IsLower));

    static string RulesIn(string chapter) => string.Join("\n", chapter.Split("```antlr\n").Skip(1).Select(rest => rest.Split("```")[0]));

    // ---- Reading

    // What in the file the grammar does not derive, or null.
    public string? Strange(SourceText file)
    {
        var words = new List<string>();
        foreach (var (word, rule) in WordsOf(file.Text))
        {
            words.Add(rule == null || rule == "name" && Known.Contains(word) ? word : $"<{rule}>");
            if (rule != null && !Derives(rule, word)) return $"no {rule} for the grammar: {word}";
        }
        var (read, isAll) = (file.IsLibrary ? library : game).Reads("file", words);
        return isAll ? null : $"the grammar does not derive it: {string.Join(" ", words.Take(read).TakeLast(12))} >>>{words.ElementAtOrDefault(read)}<<<";
    }

    public bool Derives(string rule, string token) =>
        derived.GetOrAdd((rule, token), one => letters.Reads(one.Rule, [.. one.Token.Select(c => c.ToString())]).IsAll);

    // The tokens of the text, cut as the grammar does it, and the rule for those that have one.
    static IEnumerable<(string Word, string? Rule)> WordsOf(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Token? before = null;
        foreach (var token in Lexer.Read(text).Tokens)
        {
            if (token.Kind == TokenKind.End) break;
            var word = Encoding.UTF8.GetString(bytes[token.Start..token.End]);
            var isJoined = before is { Kind: TokenKind.Greater } last && last.End == token.Start && word[0] == '>';
            before = token;
            if (token.Kind == TokenKind.HoleFormat)
                foreach (var letter in word) yield return (letter.ToString(), null);
            else yield return (isJoined ? Grammar.Joined + word : word, RuleOf(token.Kind, word));
        }
    }

    static string? RuleOf(TokenKind kind, string word) =>
        kind == TokenKind.StringLiteral ? word.StartsWith("\"\"\"") ? "raw_string" : "string" : Classes.GetValueOrDefault(kind);

    // ---- One token

    static readonly string[] Rules = ["name", "integer", "real", "character", "string", "raw_string"];

    // Why the grammar and the lexer do not say the same of this text, as one token, or null.
    public string? DifferentToken(string text)
    {
        var derived = Rules.Where(rule => Derives(rule, text) && !kept.Contains(text)).ToArray();
        var lexed = Lexer.Read(text);
        if (lexed.Mistakes.Count > 0 && lexed.Mistakes.All(mistake => IsSaid(mistake.Text))) return null;
        var read = lexed.Mistakes.Count == 0 && lexed.Tokens.Count == 2 && lexed.Tokens[0] is { Start: 0 } token && token.End == Encoding.UTF8.GetByteCount(text) ? RuleOf(token.Kind, text) : null;
        if (derived.Length == (read == null ? 0 : 1) && (read == null || derived[0] == read)) return null;
        return $"the grammar says {string.Join(" and ", derived)}, tcs {read} {(lexed.Mistakes.Count > 0 ? lexed.Mistakes[0].Text : "")} {string.Join(" ", lexed.Tokens.Select(token => token.Kind))}";
    }

    // ---- Writing

    static readonly string[] Names = ["Bat", "Cave", "Kind", "Hp", "x1", "isTo", "_a", "Get"];

    // A file that the grammar derives, most of it from one of these rules.
    public SourceText Write(int seed)
    {
        var random = new Random(seed);
        var isLibrary = random.Next(4) == 0;
        var text = random.Next(5) switch
        {
            0 => Of("file"),
            1 => $"class Bat {{ void Get() {{ {Of("statement")} }} }}",
            2 => $"class Bat {{ void Get() {{ _ = {Of("expression")}; }} }}",
            3 => $"class Bat {{ int Get() => {Of("outcome")}; }}",
            _ => $"class Bat {{ void Get() {{ switch (x1) {{ case {Of("pattern")}: break; }} }} }}",
        };
        return new SourceText($"written with {seed}", text, isLibrary);

        string Of(string rule) => TextOf((isLibrary ? libraryWritten : gameWritten).Write(rule, random, random.Next(4, 30)).Select(word => word switch
        {
            "<name>" => Names[random.Next(Names.Length)],
            ['<', _, .., '>'] => string.Concat(letters.Write(word[1..^1], random, 3)),
            _ => word,
        }));
    }

    // Whether the document says in words why there is this error in what its grammar derives.
    public bool IsSaid(string error) => InWords.Any(one => error.Contains(one.Error) && language.Contains(one.Said));

    // The words with a space between them, but not between the pieces of a $"...".
    static string TextOf(IEnumerable<string> words)
    {
        var text = new StringBuilder();
        var holes = new Stack<int>(); // for each $"..." how many brackets are open in its hole, or -1 between two holes
        var isClose = true; // in front of the first word, and from the : of a format on
        foreach (var word in words)
        {
            var isPiece = holes.TryPeek(out var open) && open < 0;
            if (word.StartsWith(Grammar.Joined) && word.Length > 1) text.Append(word[1..]);
            else text.Append(isClose || isPiece ? "" : " ").Append(word);
            isClose = isClose && text.Length > word.Length && word != "}";
            if (word == "$\"") holes.Push(-1);
            else if (isPiece && word == "\"") _ = holes.Pop();
            else if (isPiece && word == "{") holes.Push(holes.Pop() + 1);
            else if (!isPiece && holes.Count > 0)
            {
                if (word is "(" or "[" or "{") holes.Push(holes.Pop() + 1);
                else if (word is ")" or "]" or "}") holes.Push(holes.Pop() - 1);
                else if (word == ":" && open == 0) isClose = true;
            }
        }
        return text.ToString();
    }
}
