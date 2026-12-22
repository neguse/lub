// Picks up the names and lines of declarations (types, methods, fields) from TinyC# source.
// It only looks at syntax, so it does not check types. It skips method bodies and initial values.
// The cases of an enum or a union and operators are not picked up.

namespace LiderCore;

class Declaration
{
    // "Type.Member", or "Type" (namespace not included)
    public string Name = "";
    // From 0
    public int Line = 0;
    // A const field
    public bool Const = false;
    // A type declaration
    public bool IsType = false;
    // A declaration with statements (a method)
    public bool IsCode = false;
    // A field that every object of the type has (not static), and its initial value ("" without one)
    public bool IsField = false;
    public string Value = "";
}

// A token of a list of lines that is neither a space nor a comment
record struct SourceWord(TokenKind Kind, string Text, int Line);

static class Declarations
{
    static readonly List<string> typeWords = ["class", "record", "union", "enum", "interface"];

    public static List<Declaration> Scan(List<string> lines)
    {
        List<Declaration> found = [];
        var words = WordsOf(lines);
        // The type whose members are being read ("" outside)
        var type = "";
        // The words of the declaration being read, up to its body or initial value. A ( ) is one "("
        List<SourceWord> head = [];
        var at = 0;
        while (at < words.Count)
        {
            var text = words[at].Text;
            if (text == "{" || text == ";" || text == "=")
            {
                var name = type == "" ? TypeName(head) : null;
                if (name is { } n)
                    found.Add(new Declaration { Name = n, Line = head[0].Line, IsType = true });
                else if (type != "")
                    AddMember(found, type, head);
                if (text == "=")
                {
                    var end = StatementEnd(words, at);
                    if (found.Count > 0 && found[found.Count - 1].IsField && found[found.Count - 1].Value == "")
                        found[found.Count - 1].Value = words.Skip(at + 1).Take(end - at - 1).Select(word => word.Text).Join(" ");
                    at = end;
                }
                else if (text == "{" && name is { } opened && !head.Any(word => word.Text == "enum"))
                {
                    type = opened;
                    at++;
                }
                else
                    at = text == "{" ? BlockEnd(words, at) : at + 1;
                head = [];
            }
            else if (text == "}")
            {
                type = "";
                head = [];
                at++;
            }
            else
            {
                head.Add(words[at]);
                at = text == "(" ? ParenthesesEnd(words, at) : at + 1;
            }
        }
        return found;
    }

    static List<SourceWord> WordsOf(List<string> lines)
    {
        List<SourceWord> words = [];
        List<Token> tokens = [];
        var state = LineState.Code;
        for (var line = 0; line < lines.Count; line++)
        {
            tokens.Clear();
            state = Lexer.Read(lines[line], state, tokens);
            foreach (var token in tokens)
                if (token.Kind != TokenKind.Space && token.Kind != TokenKind.Comment)
                    words.Add(new SourceWord(token.Kind, token.Text, line));
        }
        return words;
    }

    // The fields ("Type.Field") that both versions of a file have with another initial value
    public static List<string> ChangedValues(List<string> before, List<string> after)
    {
        var old = Scan(before);
        return Scan(after)
            .Where(field => field.IsField && old.Any(o => o.IsField && o.Name == field.Name && o.Value != field.Value))
            .Select(field => field.Name);
    }

    // Index behind the } of the { at index at
    static int BlockEnd(List<SourceWord> words, int at)
    {
        var depth = 0;
        for (var i = at; i < words.Count; i++)
        {
            if (words[i].Text == "{")
                depth++;
            else if (words[i].Text == "}")
                depth--;
            if (depth == 0)
                return i + 1;
        }
        return words.Count;
    }

    // Index behind the ; that ends the statement of index at (at the } of the type if the ; is missing)
    static int StatementEnd(List<SourceWord> words, int at)
    {
        var i = at;
        while (i < words.Count && words[i].Text != "}")
        {
            if (words[i].Text == ";")
                return i + 1;
            i = words[i].Text == "{" ? BlockEnd(words, i) : i + 1;
        }
        return i;
    }

    // Index behind the ) of the ( at index at (in front of the next { } or ; if it is not closed)
    static int ParenthesesEnd(List<SourceWord> words, int at)
    {
        var depth = 0;
        for (var i = at; i < words.Count; i++)
        {
            var text = words[i].Text;
            if (text == "{" || text == "}" || text == ";")
                return i;
            if (text == "(")
                depth++;
            else if (text == ")")
                depth--;
            if (depth == 0)
                return i + 1;
        }
        return words.Count;
    }

    // If head is that of a type declaration, the name of that type
    static string? TypeName(List<SourceWord> head)
    {
        if (head.IndexOrNull(word => typeWords.Contains(word.Text)) is not { } at)
            return null;
        // record struct Name
        var name = head[at].Text == "record" ? at + 2 : at + 1;
        return name < head.Count && head[name].Kind == TokenKind.Name ? head[name].Text : null;
    }

    // Adds the member that head declares: its name stands in front of the last ( ) or, for a field, at the end
    static void AddMember(List<Declaration> found, string type, List<SourceWord> head)
    {
        var at = head.Count - 1;
        while (at > 0 && head[at].Text != "(")
            at--;
        var code = at > 0;
        at = code ? at - 1 : head.Count - 1;
        // The <T> of a generic method
        if (code && head[at].Text == ">")
        {
            while (at > 0 && head[at].Text != "<")
                at--;
            at--;
        }
        if (at < 1 || head[at].Kind != TokenKind.Name || head.Any(word => word.Text == "operator"))
            return;
        found.Add(new Declaration
        {
            Name = $"{type}.{head[at].Text}",
            Line = head[0].Line,
            Const = head.Any(word => word.Text == "const"),
            IsCode = code,
            IsField = !code && !head.Any(word => word.Text == "static" || word.Text == "const"),
        });
    }
}
