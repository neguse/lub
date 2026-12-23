using System.Text;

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

    // Each value put into ( ), and each name that C# reads as one: that of a type in front of a point too.
    public static IEnumerable<Edit> InParentheses(SourceText file)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        foreach (var at in CSharp.ExpressionsIn(file.Text)) yield return new("in ( )", at, [(byte)'(', .. bytes.AsSpan(at.Start..at.End), (byte)')']);
    }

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
