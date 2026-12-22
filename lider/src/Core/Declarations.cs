// Picks up the names and lines of declarations (types, methods, fields) from TinyC# source.
// It only looks at syntax, so it does not check types. It skips method bodies and initial values.
// The cases of an enum or a union and operators are not picked up.

namespace LiderCore;

// Static: a field that the type has once and that is no const. Field: one that every object of the type has
enum DeclarationKind { Type, Method, Const, Static, Field }

// Name is "Type.Member", or "Type", without the namespace. It goes from Line (from 0) to End: up to its {, or up to its ; if it has none
record struct Declaration(string Name, DeclarationKind Kind, int Line, int End);

enum ReadingPlace
{
    // In front of or in the words of a declaration, up to its body or its initial value
    Head,
    // In the ( ) of a head
    Parentheses,
    // Behind the = of a field or a method
    Value,
    // In the { } of a method or an enum
    Body,
}

// What the text up to the end of a line leaves open
record struct ReadingState(
    LineState Open,
    ReadingPlace Place,
    // How many ( or { are open in that place
    int Depth,
    // The type whose members are read ("" outside)
    string Type,
    // The words of the declaration that has begun, a space between them. A ( ) is one (
    string Head,
    // How many lines ago it has begun
    int Age
);

// What a line leaves open, and the declarations that are complete with it. Their lines are counted from this one
record struct ReadLine(ReadingState After, List<Declaration> Adds);

// Reads the declarations of a file.
// What a line adds follows from its text and from what stands open before it. So when the text of the last time is given with a few changes, only the lines are read for which one of the two is another now
class DeclarationReader
{
    static readonly ReadingState start = new ReadingState(LineState.Code, ReadingPlace.Head, 0, "", "", 0);
    static readonly List<string> typeWords = ["class", "record", "union", "enum", "interface"];
    // Text that is no code goes on without an end. More of it than this belongs to no declaration
    const int LongestHead = 2000;
    List<string> texts = [];
    List<ReadLine> lines = [];

    // The declarations of a file with these lines, in their order
    public List<Declaration> Read(List<string> now)
    {
        var (head, tail) = LineDiff.CommonEnds(texts, now);
        // Where a line behind the change was before it, counted from where it is now
        var moved = texts.Count - now.Count;
        List<ReadLine> read = [];
        var at = head;
        var state = StateBefore(head);
        while (at < now.Count && (at < now.Count - tail || StateBefore(at + moved) != state))
        {
            var line = LineOf(now[at], state);
            read.Add(line);
            state = line.After;
            at++;
        }
        lines = [.. lines.Take(head), .. read, .. lines.Skip(at + moved)];
        texts = [.. now];
        List<Declaration> found = [];
        for (var i = 0; i < lines.Count; i++)
            foreach (var one in lines[i].Adds)
                found.Add(one with { Line = i + one.Line, End = i + one.End });
        return found;
    }

    ReadingState StateBefore(int line) => line > 0 ? lines[line - 1].After : start;

    static ReadLine LineOf(string text, ReadingState before)
    {
        List<Declaration> adds = [];
        var state = before;
        if (!IsPassed(text, before))
        {
            List<Token> tokens = [];
            state = before with { Open = Lexer.Read(text, before.Open, tokens) };
            foreach (var token in tokens)
                if (token.Kind != TokenKind.Space && token.Kind != TokenKind.Comment)
                    state = Next(state, token.Text, adds);
        }
        return new ReadLine(state.Head != "" ? state with { Age = state.Age + 1 } : state, adds);
    }

    // Whether the line has nothing in it that matters where it stands. True for most lines of a body and of a long value, and seen in far less time than it takes to read the tokens
    static bool IsPassed(string text, ReadingState state)
    {
        if (!Lexer.IsPlain(text, state.Open))
            return false;
        if (state.Open != LineState.Code)
            return true;
        var hasBrace = text.Contains("{") || text.Contains("}");
        return state.Place switch
        {
            ReadingPlace.Head => text == "",
            ReadingPlace.Parentheses => text == "",
            ReadingPlace.Value => !hasBrace && !text.Contains(";"),
            ReadingPlace.Body => !hasBrace,
        };
    }

    static ReadingState Next(ReadingState state, string word, List<Declaration> adds) => state.Place switch
    {
        ReadingPlace.Head => InHead(state, word, adds),
        ReadingPlace.Parentheses => InParentheses(state, word, adds),
        ReadingPlace.Value => InValue(state, word, adds),
        ReadingPlace.Body => InBody(state, word),
    };

    static ReadingState InHead(ReadingState state, string word, List<Declaration> adds)
    {
        if (word == "{")
        {
            // The cases of an enum are no members here
            var type = state.Type == "" && !Words(state.Head).Contains("enum") ? TypeName(state.Head) : null;
            var behind = Added(state, adds);
            return type is { } name ? behind with { Type = name } : behind with { Place = ReadingPlace.Body, Depth = 1 };
        }
        if (word == ";")
            return Added(state, adds);
        if (word == "=")
            return state with { Place = ReadingPlace.Value };
        if (word == "}")
            return state with { Type = "", Head = "", Age = 0 };
        var longer = state.Head == "" ? state with { Head = word } : state.Head.ByteCount() < LongestHead ? state with { Head = $"{state.Head} {word}" } : state;
        return word == "(" ? longer with { Place = ReadingPlace.Parentheses, Depth = 1 } : longer;
    }

    static ReadingState InParentheses(ReadingState state, string word, List<Declaration> adds)
    {
        if (word == "(")
            return state with { Depth = state.Depth + 1 };
        if (word == ")" && state.Depth > 1)
            return state with { Depth = state.Depth - 1 };
        var behind = state with { Place = ReadingPlace.Head, Depth = 0 };
        if (word == ")")
            return behind;
        // The ) is missing
        return word == "{" || word == "}" || word == ";" ? InHead(behind, word, adds) : state;
    }

    static ReadingState InValue(ReadingState state, string word, List<Declaration> adds)
    {
        if (word == "{")
            return state with { Depth = state.Depth + 1 };
        if (word == "}" && state.Depth > 0)
            return state with { Depth = state.Depth - 1 };
        // The ; is missing, and this is the } of the type
        if (word == "}")
            return InHead(Added(state, adds), word, adds);
        return word == ";" && state.Depth == 0 ? Added(state, adds) : state;
    }

    static ReadingState InBody(ReadingState state, string word)
    {
        if (word == "{")
            return state with { Depth = state.Depth + 1 };
        if (word == "}")
            return state.Depth > 1 ? state with { Depth = state.Depth - 1 } : state with { Place = ReadingPlace.Head, Depth = 0 };
        return state;
    }

    // The state behind the declaration that has begun, which is added if it is one
    static ReadingState Added(ReadingState state, List<Declaration> adds)
    {
        if (state.Type != "")
        {
            if (Member(state.Type, state.Head) is { } member)
                adds.Add(member with { Line = -state.Age });
        }
        else if (TypeName(state.Head) is { } name)
            adds.Add(new Declaration(name, DeclarationKind.Type, -state.Age, 0));
        return state with { Place = ReadingPlace.Head, Depth = 0, Head = "", Age = 0 };
    }

    static List<string> Words(string head) => head.SplitBy(" ");

    static bool IsName(string word) => word != "" && Lexer.IsNameByte(word.ByteAt(0)) && !Lexer.IsDigit(word.ByteAt(0));

    // If head is that of a type declaration, the name of that type
    static string? TypeName(string head)
    {
        var words = Words(head);
        if (words.IndexOrNull(word => typeWords.Contains(word)) is not { } at)
            return null;
        // record struct Name
        var name = words[at] == "record" ? at + 2 : at + 1;
        return name < words.Count && IsName(words[name]) ? words[name] : null;
    }

    // The member that head declares: its name stands in front of the last ( ) or, for a field, at the end
    static Declaration? Member(string type, string head)
    {
        var words = Words(head);
        var at = words.Count - 1;
        while (at > 0 && words[at] != "(")
            at--;
        var isMethod = at > 0;
        at = isMethod ? at - 1 : words.Count - 1;
        // The <T> of a generic method
        if (isMethod && words[at] == ">")
        {
            while (at > 0 && words[at] != "<")
                at--;
            at--;
        }
        if (at < 1 || !IsName(words[at]) || words.Contains("operator"))
            return null;
        var kind = isMethod ? DeclarationKind.Method
            : words.Contains("const") ? DeclarationKind.Const
            : words.Contains("static") ? DeclarationKind.Static : DeclarationKind.Field;
        return new Declaration($"{type}.{words[at]}", kind, 0, 0);
    }

    // The fields ("Type.Field") that two versions of a file both have with another initial value
    public List<string> ChangedValues(List<string> before, List<string> after)
    {
        // A field that stands where nothing has changed has the value that it had
        var (head, tail) = LineDiff.CommonEnds(before, after);
        Dictionary<string, string> values = [];
        foreach (var field in FieldsIn(before, head, before.Count - tail))
            values[field.Name] = ValueOf(before, field);
        List<string> changed = [];
        foreach (var field in FieldsIn(after, head, after.Count - tail))
            if (values.GetOrNull(field.Name) is { } value && value != ValueOf(after, field))
                changed.Add(field.Name);
        return changed;
    }

    // The fields that stand, or go on, on the lines from first to in front of end
    List<Declaration> FieldsIn(List<string> text, int first, int end) =>
        Read(text).Where(one => one.Kind == DeclarationKind.Field && one.End >= first && one.Line < end);

    // The words of the initial value of a field ("" without one)
    static string ValueOf(List<string> text, Declaration field)
    {
        List<Token> tokens = [];
        var state = LineState.Code;
        for (var i = field.Line; i <= field.End; i++)
            state = Lexer.Read(text[i], state, tokens);
        var words = tokens.Where(token => token.Kind != TokenKind.Space && token.Kind != TokenKind.Comment).Select(token => token.Text);
        var name = field.Name.Cut(".") is { } parts ? parts.After : field.Name;
        // Another field can stand in front of it or behind it on the same line
        var from = 0;
        while (from < words.Count && (words[from] != name || from + 1 == words.Count || words[from + 1] != "="))
            from++;
        var depth = 0;
        var to = from;
        while (to < words.Count && (words[to] != ";" || depth > 0))
        {
            depth += words[to] == "{" ? 1 : words[to] == "}" ? -1 : 0;
            to++;
        }
        return words.Skip(from).Take(to - from).Join(" ");
    }
}
