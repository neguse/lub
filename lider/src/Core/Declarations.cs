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

// Reads the declarations of a file.
// What a line adds follows from its text and from what stands open before it. So when the text of the last time is given with a few changes, only the lines are read for which one of the two is another now
class DeclarationReader
{
    static readonly ReadingState start = new ReadingState(LineState.Code, ReadingPlace.Head, 0, "", "", 0);
    static readonly List<string> typeWords = ["class", "record", "union", "enum", "interface"];
    // Text that is no code goes on without an end. More of it than this belongs to no declaration
    const int LongestHead = 2000;
    List<string> texts = [];
    // Behind each line of it
    List<ReadingState> states = [];
    List<Declaration> found = [];

    // The declarations of a file with these lines, in their order
    public List<Declaration> Read(List<string> now)
    {
        var (head, tail) = LineDiff.CommonEnds(texts, now);
        // How far what is behind the change has moved
        var moved = now.Count - texts.Count;
        List<ReadingState> read = [];
        List<Declaration> added = [];
        var state = StateBefore(head);
        var at = head;
        while (at < now.Count && (at < now.Count - tail || StateBefore(at - moved) != state))
        {
            state = StateBehind(now[at], state, at, added);
            read.Add(state);
            at++;
        }
        // A declaration belongs to the line that it is complete with
        var behind = found.Where(one => one.End >= at - moved);
        found = [.. found.Where(one => one.End < head), .. added, .. moved == 0 ? behind : behind.Select(one => one with { Line = one.Line + moved, End = one.End + moved })];
        states = [.. states.Take(head), .. read, .. states.Skip(at - moved)];
        texts = [.. now];
        return found;
    }

    ReadingState StateBefore(int line) => line > 0 ? states[line - 1] : start;

    static ReadingState StateBehind(string text, ReadingState before, int line, List<Declaration> added)
    {
        var state = before;
        if (!IsPassed(text, before))
        {
            List<Token> tokens = [];
            state = before with { Open = Lexer.Read(text, before.Open, tokens) };
            foreach (var token in tokens)
                if (token.Kind != TokenKind.Space && token.Kind != TokenKind.Comment)
                    state = Next(state, token.Text, line, added);
        }
        return state.Head != "" ? state with { Age = state.Age + 1 } : state;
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

    static ReadingState Next(ReadingState state, string word, int line, List<Declaration> added) => state.Place switch
    {
        ReadingPlace.Head => InHead(state, word, line, added),
        ReadingPlace.Parentheses => InParentheses(state, word, line, added),
        ReadingPlace.Value => InValue(state, word, line, added),
        ReadingPlace.Body => InBody(state, word),
    };

    static ReadingState InHead(ReadingState state, string word, int line, List<Declaration> added)
    {
        if (word == "{")
        {
            // The cases of an enum are no members here
            var type = state.Type == "" && !Words(state.Head).Contains("enum") ? TypeName(state.Head) : null;
            var behind = Added(state, line, added);
            return type is { } name ? behind with { Type = name } : behind with { Place = ReadingPlace.Body, Depth = 1 };
        }
        if (word == ";")
            return Added(state, line, added);
        if (word == "=")
            return state with { Place = ReadingPlace.Value };
        if (word == "}")
            return state with { Type = "", Head = "", Age = 0 };
        var longer = state.Head == "" ? state with { Head = word } : state.Head.ByteCount() < LongestHead ? state with { Head = $"{state.Head} {word}" } : state;
        return word == "(" ? longer with { Place = ReadingPlace.Parentheses, Depth = 1 } : longer;
    }

    static ReadingState InParentheses(ReadingState state, string word, int line, List<Declaration> added)
    {
        if (word == "(")
            return state with { Depth = state.Depth + 1 };
        if (word == ")" && state.Depth > 1)
            return state with { Depth = state.Depth - 1 };
        var behind = state with { Place = ReadingPlace.Head, Depth = 0 };
        if (word == ")")
            return behind;
        // The ) is missing
        return word == "{" || word == "}" || word == ";" ? InHead(behind, word, line, added) : state;
    }

    static ReadingState InValue(ReadingState state, string word, int line, List<Declaration> added)
    {
        if (word == "{")
            return state with { Depth = state.Depth + 1 };
        if (word == "}" && state.Depth > 0)
            return state with { Depth = state.Depth - 1 };
        // The ; is missing, and this is the } of the type
        if (word == "}")
            return InHead(Added(state, line, added), word, line, added);
        return word == ";" && state.Depth == 0 ? Added(state, line, added) : state;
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
    static ReadingState Added(ReadingState state, int line, List<Declaration> added)
    {
        if (state.Type != "")
        {
            if (Member(state.Type, state.Head) is { } member)
                added.Add(member with { Line = line - state.Age, End = line });
        }
        else if (TypeName(state.Head) is { } name)
            added.Add(new Declaration(name, DeclarationKind.Type, line - state.Age, line));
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
