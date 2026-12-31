using Syntax;

namespace Parse;

static class TypeParser
{
    // Most names have no type arguments. All of these have the same list, to which nobody adds.
    public static readonly List<TypeSyntax> NoArguments = [];

    // byte int long float double
    public static bool IsNumber(TokenKind kind) =>
        kind == TokenKind.Byte || kind == TokenKind.Int || kind == TokenKind.Long || kind == TokenKind.Float || kind == TokenKind.Double;

    // Whether it is a word that names a type.
    public static bool IsBuiltIn(TokenKind kind) =>
        IsNumber(kind) || kind == TokenKind.Bool || kind == TokenKind.String || kind == TokenKind.ForeignType;

    // named_type '?'? | tuple_type '?'?
    public static TypeSyntax ReadType(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Deeper();
        TypeForm form = tokens.Is(TokenKind.OpenParen) ? ReadTuple(tokens) : ReadNamed(tokens);
        var type = new TypeSyntax(tokens.Since(start), form);
        var question = tokens.Now();
        if (tokens.Is(TokenKind.Question) || tokens.Is(TokenKind.QuestionQuestion))
        {
            _ = tokens.Next();
            if (question.Kind == TokenKind.QuestionQuestion) tokens.Refuse(tokens.Of(question), "one ? is enough: what is not there is not there");
            if (form is NamedType named && named.Name == "Func" && !tokens.IsLibrary)
                tokens.Refuse(tokens.Of(question), "a Func is always there; a Func<...>? stands only in the files of a library");
            type = new TypeSyntax(tokens.Since(start), new MaybeType(type));
        }
        RefuseArray(tokens);
        var star = tokens.Now();
        if (tokens.Take(TokenKind.Star)) tokens.Refuse(tokens.Of(star), "there are no pointers; an object is handed over as it is");
        while (tokens.Take(TokenKind.Star)) { }
        tokens.Higher(1);
        return type;
    }

    public static void RefuseArray(Tokens tokens)
    {
        while (tokens.Is(TokenKind.OpenBracket))
        {
            tokens.Refuse(tokens.Of(tokens.Now()), "there are no arrays; write List<T> or Grid<T>");
            tokens.SkipBrackets();
            _ = tokens.Take(TokenKind.Question);
        }
    }

    // name type_arguments?
    public static NamedType ReadNamed(Tokens tokens)
    {
        var token = tokens.Now();
        if (tokens.Take(TokenKind.ForeignType))
        {
            tokens.Refuse(tokens.Of(token), Words.Advice(token.Text));
            return new NamedType("", NoArguments);
        }
        if (IsBuiltIn(tokens.Kind())) return new NamedType(tokens.Next().Text, NoArguments);
        var start = tokens.Position();
        var name = tokens.ExpectName("a type");
        var arguments = tokens.Is(TokenKind.Less) ? ReadArguments(tokens) : NoArguments;
        while (tokens.Is(TokenKind.Dot) && tokens.Ahead(1) == TokenKind.Name)
        {
            _ = tokens.Next();
            _ = tokens.Next();
            tokens.Refuse(tokens.Since(start), "a type has a name of one word that no other has; nothing stands in front of it");
            name = new Name(name.At, "");
            if (tokens.Is(TokenKind.Less)) arguments = ReadArguments(tokens);
        }
        return new NamedType(name.Text, arguments);
    }

    // A named type that is a type of its own, without a ? behind it.
    public static TypeSyntax ReadNamedType(Tokens tokens)
    {
        var start = tokens.Position();
        var named = ReadNamed(tokens);
        return new TypeSyntax(tokens.Since(start), named);
    }

    // '<' type (',' type)* '>'
    public static List<TypeSyntax> ReadArguments(Tokens tokens)
    {
        tokens.Expect(TokenKind.Less);
        List<TypeSyntax> arguments = [ReadType(tokens)];
        while (tokens.Take(TokenKind.Comma)) arguments.Add(ReadType(tokens));
        tokens.Expect(TokenKind.Greater);
        return arguments;
    }

    // '(' type name (',' type name)+ ')'
    static TupleType ReadTuple(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        List<TupleElement> elements = [ReadElement(tokens)];
        while (tokens.Take(TokenKind.Comma)) elements.Add(ReadElement(tokens));
        if (elements.FirstOrNull(element => element.Name.Text == "") is { } nameless)
            tokens.Refuse(nameless.Type.At, "each part of a tuple has a name: (int Low, int High)");
        tokens.Expect(TokenKind.CloseParen);
        if (elements.Count == 1) tokens.Refuse(tokens.Since(start), "a tuple has two parts or more");
        return new TupleType(elements);
    }

    static TupleElement ReadElement(Tokens tokens)
    {
        var type = ReadType(tokens);
        if (!tokens.Is(TokenKind.Comma) && !tokens.Is(TokenKind.CloseParen)) return new TupleElement(type, tokens.NewName("a name for this part"));
        return new TupleElement(type, new Name(type.At, ""));
    }

    // ---- Looking ahead, without reading

    // The number of the token behind the type that would begin at token number `from`. null when none can begin there. What only C# has, such as
    // int[] or A.B, counts as a type, so that ReadType can say what is wrong with it.
    public static int? Behind(Tokens tokens, int from) => Look(tokens, from, 0);

    static int? Look(Tokens tokens, int from, int depth)
    {
        if (depth > Tokens.DeepestNesting) return null;
        if ((tokens.KindAt(from) == TokenKind.OpenParen ? LookTuple(tokens, from, depth) : LookNamed(tokens, from, depth)) is not { } at) return null;
        var end = at;
        // xs ?? [] is a value.
        if (tokens.KindAt(end) == TokenKind.QuestionQuestion && tokens.KindAt(end + 1) == TokenKind.OpenBracket) return null;
        if (tokens.KindAt(end) == TokenKind.Question || tokens.KindAt(end) == TokenKind.QuestionQuestion) end++;
        while (tokens.KindAt(end) == TokenKind.OpenBracket && (tokens.KindAt(end + 1) == TokenKind.CloseBracket || tokens.KindAt(end + 1) == TokenKind.Comma))
        {
            if (tokens.Match(end) is not { } close) return null;
            end = close + 1;
        }
        if (tokens.KindAt(end) == TokenKind.Star && (tokens.KindAt(end + 1) == TokenKind.CloseParen || depth > 0 && tokens.KindAt(end + 1) == TokenKind.Name)) end++;
        return end;
    }

    public static int? BehindNamed(Tokens tokens, int from) => LookNamed(tokens, from, 0);

    static int? LookNamed(Tokens tokens, int from, int depth)
    {
        if (IsBuiltIn(tokens.KindAt(from))) return from + 1;
        if (tokens.KindAt(from) != TokenKind.Name) return null;
        var end = LookOne(tokens, from, depth);
        while (end is { } dot && tokens.KindAt(dot) == TokenKind.Dot && tokens.KindAt(dot + 1) == TokenKind.Name)
        {
            // It is a value that will have something behind its point.
            if (tokens.IsCut(dot + 2)) return null;
            end = LookOne(tokens, dot + 1, depth);
        }
        return end;
    }

    // Behind a name and its type arguments.
    static int? LookOne(Tokens tokens, int name, int depth) => tokens.KindAt(name + 1) == TokenKind.Less ? LookArguments(tokens, name + 1, depth) : name + 1;

    // The number of the token behind the type arguments that would begin with the < at token number `from`.
    public static int? BehindArguments(Tokens tokens, int from) => LookArguments(tokens, from, 0);

    static int? LookArguments(Tokens tokens, int from, int depth)
    {
        var at = from;
        while (at == from || tokens.KindAt(at) == TokenKind.Comma)
        {
            if (Look(tokens, at + 1, depth + 1) is not { } end) return null;
            at = end;
        }
        // Where the file is cut off no > can follow. A comparison has a space in front of its <.
        if (tokens.IsCut(at)) return tokens.IsJoined(from - tokens.Position()) ? at : null;
        // C# reads a < b* c as a<b*> c whose > has been forgotten.
        return tokens.KindAt(at) == TokenKind.Greater ? at + 1 : tokens.KindAt(at) == TokenKind.Name ? at : null;
    }

    // Whether an element of a tuple begins here that C# reads as a new variable, `A<B, C> d` (standard, 6.2.5). It does so when a , comes next. Behind
    // the first element, a ) is enough as well.
    public static bool IsNewVariable(Tokens tokens, bool isFirst)
    {
        if (!tokens.Is(TokenKind.Name) || BehindNamed(tokens, tokens.Position()) is not { } end) return false;
        if (tokens.KindAt(end - 1) != TokenKind.Greater && tokens.KindAt(end - 1) != TokenKind.Star || tokens.KindAt(end) != TokenKind.Name) return false;
        var next = tokens.KindAt(end + 1);
        return next == TokenKind.Comma || !isFirst && next == TokenKind.CloseParen;
    }

    static int? LookTuple(Tokens tokens, int from, int depth)
    {
        var at = from;
        var hasNames = false;
        while (at == from || tokens.KindAt(at) == TokenKind.Comma)
        {
            if (Look(tokens, at + 1, depth + 1) is not { } end) return null;
            var isNamed = tokens.KindAt(end) == TokenKind.Name;
            hasNames = hasNames || isNamed;
            at = isNamed ? end + 1 : end;
        }
        // Without a name, and outside of < >, it can as well become a value.
        if (tokens.IsCut(at)) return depth > 0 || hasNames ? at : null;
        return tokens.KindAt(at) == TokenKind.CloseParen ? at + 1 : null;
    }
}
