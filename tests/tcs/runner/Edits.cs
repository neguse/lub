using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsTests;

// The bytes At of a file become Instead.
record Edit(string What, Span At, byte[] Instead)
{
    public SourceText In(SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        return file with { Text = Encoding.UTF8.GetString([.. bytes.AsSpan(0, At.Start), .. Instead, .. bytes.AsSpan(At.End)]) };
    }

    // Where in the file it is, and what is done there.
    public string Of(SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        return $"line {bytes.Take(At.Start).Count(b => b == '\n') + 1}, {Encoding.UTF8.GetString(bytes[At.Start..At.End])} {What}";
    }
}

static class Edits
{
    public static string TextAt(SourceText file, Span at) => Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(file.Text)[at.Start..at.End]);

    // Each token taken out, doubled, and moved behind the next one.
    public static IEnumerable<Edit> Of(SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        var tokens = Tcs.TokensOf(file.Text);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var word = bytes[token.Start..token.End];
            yield return new("left out", token, []);
            yield return new("twice", token, [.. word, (byte)' ', .. word]);
            if (i + 1 == tokens.Count) continue;
            var next = tokens[i + 1];
            yield return new("the other way round", new(token.Start, next.End), [.. bytes[next.Start..next.End], .. bytes[token.End..next.Start], .. word]);
        }
    }

    // What each value, and each type, is put into. @ stands for it.
    static readonly string[] AroundValues =
    [
        "(@)", "(int)@", "(double)@", "(byte)@", "(float)(@)", "(long)(@)", "(string)@", "-@", "!@", "~@", "-(@)", "!(@)", "@.Count", "@.Value", "@.X", "@[0]", "@()", "@.Items()", "@!", "@?.Count",
        "@ ?? 0", "@ ?? null", "@ ?? @", "null ?? @", "@ is { } q9", "@ is not { } q9", "@ is not { } q9 ? 1 : 2", "@ == null", "null == @", "@ == @", "@ != @", "@ < @", "@ + @", "@ - @", "@ + 1", "1 + @", "@ * 2", "@ + \"\"", "\"\" + @",
        "@ & @", "@ && @", "@ << 1", "1 << @", "@ with { }", "@ with { X = 1 }", "@ switch { _ => 1 }", "@ switch { _ => @ }", "@ switch { { } q9 => 1, _ => 2 }", "@ switch { null => 1, _ => 2 }", "@ switch { var q9 => q9 }",
        "@ ? 1 : 2", "true ? @ : @", "true ? @ : null", "true ? null : @", "false ? @ : 0", "true ? 1 : @", "true ? @ : throw new Exception(\"\")", "true ? (true ? null : @) : null", "[@]", "[@, @]", "[.. @]", "[@, .. [@]]", "[null, @]",
        "(@, 1)", "(1, @)", "(@, @)", "(A: @, B: @)", "$\"{@}\"", "$\"{(@)}\"", "$\"{@:F2}\"", "$\"{@:D3}\"", "$\"{@,3}\"", "x9 => @", "() => @", "(x9, y9) => @", "throw @", "new List<int> { @ }",
        "Lists.Repeat(@, 2)", "Lists.Repeat(1, @)", "Math.Max(@, @)", "Math.Max(@, 1)", "Math.Max(1.5f, @)", "Math.Abs(@)", "@.Next()", "@.Long()", "Around.Same(@)", "Around.Same<int>(@)", "Around.Same<double?>(@)", "Around.Held(() => @)", "Around.Held(@)",
        "Around.Through(@, x9 => x9)", "Around.Through(1, x9 => @)", "Around.Kept(@, @)", "Around.Kept(@, null)", "Around.Kept(null, @)", "Around.Kept(1, @)", "Around.Kept(@, 1.5)", "Around.Kept([], @)", "Around.Kept([@], [])",
        "Around.Many([@])", "Around.Many([@, null])", "Around.Many(@)", "Around.First([@, @])", "Around.Pairs([(@, 1)])", "Around.Pairs([(1, @)])", "Around.Int(@)", "Around.Double(@)", "Around.Maybe(@)", "Around.Text(@)",
        "@?", "List<@>", "@[]", "(@, int)", "(@ A, int B)", "Dictionary<int, @>", "HashSet<@>", "Func<@>", "Grid<@>", "@.@", "var", "object", "null", "[]", "'a'", "default", "this",
    ];

    static readonly string[] AroundStatements =
    [
        "", "@ @", "{ @ }", "@ { @ }", "{ @ } @", "if (true) @", "if (true) @ else @", "if (false) { @ } else { }", "while (true) @", "while (false) @", "while (true) { @ }", "while (true) { @ break; }", "for (var i9 = 0; i9 < 2; i9++) @",
        "for (var i9 = 0; i9 < 2; i9++) { @ }", "foreach (var i9 in Lists.Repeat(1, 2)) { @ }", "foreach (var i9 in Lists.Repeat(1, 2)) @", "switch (1) { case 1: @ break; }", "switch (1) { case 1: @ break; default: @ break; }",
        "switch (1) { default: @ }", "q9: while (true) { @ break q9; }", "return; @", "@ return;", "throw new Exception(\"\"); @", "@ throw new Exception(\"\");", "@ ;", "if (1 is var q9) @", "int? n9 = 1; if (n9 is not { } q9) @ else @",
    ];

    static readonly string[] AroundMembers = ["", "@ @", "static @", "public @", "readonly @", "required @"];

    // The program beside those that AroundValues asks for.
    public static readonly SourceText Around = new("around.cs", """
        static class Around
        {
            public static T Same<T>(T a) => a;
            public static int Next(this int a) => a + 1;
            public static int Long<T>(this List<T> a) => a.Count;
            public static T Held<T>(Func<T> a) => a();
            public static R Through<T, R>(T a, Func<T, R> f) => f(a);
            public static T Kept<T>(T a, T b) => b;
            public static int Many<T>(List<T> all) => all.Count;
            public static T First<T>(List<T> all) => all[0];
            public static int Pairs<K, V>(Dictionary<K, V> map) => map.Count;
            public static int Int(int a) => a;
            public static double Double(double a) => a;
            public static int? Maybe(int? a) => a;
            public static string Text(string a) => a;
        }
        """, false);

    // Each value, type, statement and member inside of something else, and each value kept in a variable first. The program has Around beside it.
    public static IEnumerable<Edit> Wrapped(SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        string At(Span at) => Encoding.UTF8.GetString(bytes[at.Start..at.End]);
        IEnumerable<Edit> In(IEnumerable<Span> places, string[] around) =>
            from at in places from one in around select new Edit($"in {one}", at, Encoding.UTF8.GetBytes(one.Replace("@", At(at))));
        foreach (var edit in In(PlacesOf<ExpressionSyntax>(file.Text), AroundValues)) yield return edit;
        foreach (var edit in In(PlacesOf<StatementSyntax>(file.Text), AroundStatements)) yield return edit;
        foreach (var edit in In(PlacesOf<MemberDeclarationSyntax>(file.Text), AroundMembers)) yield return edit;
        foreach (var (statement, value) in ValuesInStatements(file.Text))
            yield return new($"with {At(value)} in a variable", statement, [.. Encoding.UTF8.GetBytes($"var v9 = {At(value)}; "), .. bytes[statement.Start..value.Start], .. "v9"u8, .. bytes[value.End..statement.End]]);
    }

    // Where the nodes of this kind stand, in bytes: each place once.
    static IEnumerable<Span> PlacesOf<T>(string text) where T : SyntaxNode =>
        CSharp.Read(text).GetRoot().DescendantNodes().OfType<T>().Select(node => node.Span).Distinct().Select(at => InBytes(text, at));

    // Each statement with each value in it that stands in none of the statements inside.
    static IEnumerable<(Span Statement, Span Value)> ValuesInStatements(string text) =>
        from value in CSharp.Read(text).GetRoot().DescendantNodes().OfType<ExpressionSyntax>()
        let statement = value.FirstAncestorOrSelf<StatementSyntax>()
        where statement != null && value is not TypeSyntax
        select (InBytes(text, statement.Span), InBytes(text, value.Span));

    static Span InBytes(string text, Microsoft.CodeAnalysis.Text.TextSpan at) => new(Encoding.UTF8.GetByteCount(text.AsSpan(0, at.Start)), Encoding.UTF8.GetByteCount(text.AsSpan(0, at.End)));

    static readonly string[] Values = ["true", "false", "null", "this", "0", "1", "-1", "2147483648", "0x10", "1.5f", "1.5", "'a'", "\"a\"", "[]", "(1, 2)"];

    // Words that stand where another one of them can stand.
    static readonly string[][] Alike =
    [
        Values,
        ["int", "float", "double", "string", "bool", "byte", "long", "uint", "ulong", "short", "ushort", "sbyte", "void", "var", "int?", "string?", "List<int>"],
        ["+", "-", "*", "/", "%", "&", "|", "^", "<<", ">>", "<", ">", "<=", ">=", "==", "!=", "&&", "||", "??", "is", "is not"],
        ["=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>="],
        ["++", "--"],
        ["class", "record struct", "interface", "union", "static class", "enum", "struct", "record"],
        ["public", "private", "internal", "public static", "static", "static readonly", "const"],
        ["break", "continue", "return"],
        ["if", "while"],
        [";", ","],
    ];

    // Each word of the file becomes each other word of its kind. For a name these are the other names of the program.
    public static IEnumerable<Edit> Exchanges(SourceText file, SourceText[] program)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        var tokens = Tcs.TokensOf(file.Text);
        var words = tokens.Select(token => Encoding.UTF8.GetString(bytes[token.Start..token.End])).ToArray();
        var names = program.SelectMany(one => Tcs.TokensOf(one.Text).Select(token => TextAt(one, token)))
            .Where(word => char.IsLetter(word[0]) && !Alike.Any(alike => alike.Contains(word))).Distinct().ToArray();
        for (var i = 0; i < tokens.Count; i++)
        {
            var word = words[i];
            var alike = names.Contains(word) ? names : char.IsDigit(word[0]) || word[0] is '"' or '\'' ? Values : Alike.FirstOrDefault(alike => alike.Contains(word)) ?? [];
            foreach (var other in alike)
                if (other != word) yield return new($"becomes {other}", tokens[i], Encoding.UTF8.GetBytes(other));
        }
    }

    // Names that C# or .NET knows, or TinyC# itself.
    static readonly string[] Known = """
        Exception Enum Func System Microsoft TinySystem TinyInside Lub Lubx Main ToString Equals GetHashCode GetType Value HasValue GetValueOrDefault
        Item1 Item2 Rest Length Count LongLength List Dictionary HashSet Queue Grid Lists Texts Invoke Add GetEnumerator MoveNext Current Deconstruct
        PrintMembers Clone Finalize MemberwiseClone ReferenceEquals CompareTo EqualityContract field value async await dynamic nameof record when args
        file scoped global alias partial yield from select where join on equals into orderby ascending descending let group by get set init add remove
        managed unmanaged notnull nint nuint var extension allows required with and or not union op_Addition op_Equality get_Item set_Item Item Dispose
        IDisposable Console Math String Int32 Object Attribute Nullable Span Index Range Task ValueTuple Action Type Array Random Initial T Program
        Reverse Contains Where Select Sum First Any All Append IndexOf Slice GetSubArray Create Empty Parse GetPinnableReference GetAwaiter GetResult
        IsCompleted Key Result Default Name Pairs Items
        """.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

    static bool IsName(string word) => char.IsLetter(word[0]) && !Sentences.Keywords.Contains(word);

    // A name of the program, and a known one that it could have instead.
    public static IEnumerable<(string Name, string Other)> Renames(SourceText[] program) =>
        from name in program.SelectMany(file => Tcs.TokensOf(file.Text).Select(token => TextAt(file, token))).Where(IsName).Distinct()
        from other in Known
        where other != name
        select (name, other);

    // The file with the other name in every place of this one.
    public static SourceText Renamed(SourceText file, string name, string other)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        var made = new List<byte>();
        var at = 0;
        foreach (var token in Tcs.TokensOf(file.Text).Where(token => TextAt(file, token) == name))
        {
            made.AddRange([.. bytes[at..token.Start], .. Encoding.UTF8.GetBytes(other)]);
            at = token.End;
        }
        return file with { Text = Encoding.UTF8.GetString([.. made, .. bytes[at..]]) };
    }

    // One name of the file becomes a known one in one place.
    public static IEnumerable<Edit> Misnamed(SourceText file) =>
        from token in Tcs.TokensOf(file.Text)
        let word = TextAt(file, token)
        where IsName(word)
        from other in Known
        where other != word
        select new Edit($"becomes {other}", token, Encoding.UTF8.GetBytes(other));

    const string Characters = "\"'\\{}_019aefuxLUXFz.-+ $@/\n\r\té、";

    // The token with one character taken out, put in, or exchanged for another.
    public static IEnumerable<string> OfToken(string token)
    {
        for (var i = 0; i <= token.Length; i++)
        {
            if (i < token.Length) yield return token.Remove(i, 1);
            foreach (var other in Characters)
            {
                yield return token.Insert(i, other.ToString());
                if (i < token.Length) yield return $"{token[..i]}{other}{token[(i + 1)..]}";
            }
        }
    }
}
