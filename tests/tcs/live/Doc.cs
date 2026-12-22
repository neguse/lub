using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using Common;
using Layers;
using Parse;
using Syntax;

namespace LiveTests;

// One file as it was saved. Nothing in it changes: an edit makes a new one.
sealed class Doc(int number, string path, bool isLibrary, string text, bool isEdited = false)
{
    public int Number => number;
    public string Path => path;
    public bool IsLibrary => isLibrary;
    public bool IsEdited => isEdited;
    public string Text => text;
    public byte[] Bytes { get; } = Encoding.UTF8.GetBytes(text);

    Parsed? parsed;
    public Parsed Parsed => parsed ??= Parser.Parse(number, new SourceFile(path, text, isLibrary));

    Outline? outline;
    public Outline Outline => outline ??= new Outline(this);

    public Doc With(string text) => new(number, path, isLibrary, text, true);

    // Each place of the file becomes its text. The places do not lie in each other.
    public Doc With(params (int Start, int End, string Text)[] edits)
    {
        var bytes = new List<byte>();
        var at = 0;
        foreach (var (start, end, replacement) in edits.OrderBy(edit => edit.Start))
        {
            bytes.AddRange(Bytes[at..start]);
            bytes.AddRange(Encoding.UTF8.GetBytes(replacement));
            at = end;
        }
        bytes.AddRange(Bytes[at..]);
        return With(Encoding.UTF8.GetString([.. bytes]));
    }

    public string Between(int start, int end) => Encoding.UTF8.GetString(Bytes[start..end]);
    public string Of(Place at) => Between(at.Start, at.End);
}

// A type, a member or a list, and where it stands. Start and End hold all of it with the comments in front.
sealed record Piece(int Start, int End, string Name);

// What can be found in a file: whatever an edit takes hold of.
sealed class Outline
{
    public List<Token> Tokens { get; } = [];
    public List<(Declaration Type, Piece At)> Types { get; } = [];
    public List<(int Type, bool IsField, Piece At)> Members { get; } = [];
    public List<TinySystem.List<StatementSyntax>> Blocks { get; } = [];
    public List<ExpressionSyntax> Expressions { get; } = [];
    public List<TypeSyntax> TypeNames { get; } = [];
    public List<(Place Head, TinySystem.List<ParameterSyntax> List)> Parameters { get; } = [];
    readonly Doc doc;

    public Outline(Doc doc)
    {
        this.doc = doc;
        foreach (var token in Lexer.Read(doc.Text).Tokens)
            if (token.End > token.Start) Tokens.Add(token);
        var pieces = Top();
        foreach (var type in doc.Parsed.Syntax.Types)
        {
            var heading = Bind.NameTable.HeadingOf(type);
            if (pieces.FirstOrDefault(piece => piece.Start <= heading.Name.At.Start && heading.Name.At.End <= piece.End) is not { } at) continue;
            Types.Add((type, at with { Name = heading.Name.Text }));
            var number = Types.Count - 1;
            var (fields, methods) = type switch
            {
                ClassDeclaration x => (x.Fields, x.Methods),
                ValueDeclaration x => (x.Fields, x.Methods),
                UnionDeclaration x => (x.Fields, x.Methods),
                _ => ([], []),
            };
            foreach (var field in fields) Members.Add((number, true, new(field.At.Start, field.At.End, field.Name.Text)));
            foreach (var method in methods)
            {
                Members.Add((number, false, new(method.At.Start, method.At.End, method.Signature.Name.Text)));
                Parameters.Add((method.Signature.Name.At, method.Signature.Parameters));
            }
            if (type is ValueDeclaration value) Parameters.Add((heading.Name.At, value.Parts));
            if (type is InterfaceDeclaration face)
                foreach (var signature in face.Methods) Parameters.Add((signature.Name.At, signature.Parameters));
        }
        Walk(doc.Parsed.Syntax.Types);
    }

    // What stands side by side on the highest level: usings, the namespace and the types.
    List<Piece> Top()
    {
        var pieces = new List<Piece>();
        var depth = 0;
        var start = -1;
        foreach (var token in Tokens)
        {
            if (start < 0) start = token.Start;
            if (token.Kind == TokenKind.OpenBrace) depth++;
            if (token.Kind == TokenKind.CloseBrace) depth--;
            if (depth > 0 || token.Kind != TokenKind.CloseBrace && token.Kind != TokenKind.Semicolon) continue;
            pieces.Add(new(start, token.End, ""));
            start = -1;
        }
        return pieces;
    }

    static readonly ConcurrentDictionary<Type, PropertyInfo[]> properties = [];

    // Every part of the tree that is one of ours. A union holds its case in Value.
    void Walk(object? node)
    {
        switch (node)
        {
            case null or string or Place or bool or int: return;
            case TinySystem.List<StatementSyntax> block: Blocks.Add(block); break;
            case ExpressionSyntax expression: Expressions.Add(expression); break;
            case TypeSyntax type: TypeNames.Add(type); break;
        }
        if (node is IEnumerable all)
        {
            foreach (var one in all) Walk(one);
            return;
        }
        var type_ = node.GetType();
        if (type_.IsEnum || type_.Namespace != "Syntax") return;
        foreach (var property in properties.GetOrAdd(type_, type => [.. type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.GetIndexParameters().Length == 0)]))
            Walk(property.GetValue(node));
    }

    public int TokenAt(int start) => Tokens.FindIndex(token => token.Start >= start);

    // The numbers of the tokens from the first `open` at `from` or behind it to the `close` that belongs to it.
    public (int Open, int Close)? Brackets(int from, TokenKind open, TokenKind close)
    {
        for (var i = from; i >= 0 && i < Tokens.Count; i++)
        {
            if (Tokens[i].Kind != open) continue;
            var depth = 0;
            for (var j = i; j < Tokens.Count; j++)
            {
                if (Tokens[j].Kind == open) depth++;
                if (Tokens[j].Kind == close) depth--;
                if (depth == 0) return (i, j);
            }
            return null;
        }
        return null;
    }
}
