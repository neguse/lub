namespace Parse;

static class Words
{
    static readonly Dictionary<string, TokenKind> Kinds = [
        ("_", TokenKind.Underscore),
        ("bool", TokenKind.Bool), ("break", TokenKind.Break), ("byte", TokenKind.Byte), ("case", TokenKind.Case), ("class", TokenKind.Class),
        ("const", TokenKind.Const), ("continue", TokenKind.Continue), ("default", TokenKind.Default), ("double", TokenKind.Double),
        ("else", TokenKind.Else), ("enum", TokenKind.Enum), ("false", TokenKind.False), ("float", TokenKind.Float), ("for", TokenKind.For),
        ("foreach", TokenKind.Foreach), ("if", TokenKind.If), ("in", TokenKind.In), ("int", TokenKind.Int),
        ("interface", TokenKind.Interface), ("internal", TokenKind.Internal), ("is", TokenKind.Is), ("long", TokenKind.Long),
        ("namespace", TokenKind.Namespace), ("new", TokenKind.New), ("not", TokenKind.Not), ("null", TokenKind.Null),
        ("operator", TokenKind.Operator), ("or", TokenKind.Or), ("partial", TokenKind.Partial), ("public", TokenKind.Public),
        ("readonly", TokenKind.Readonly), ("record", TokenKind.Record), ("required", TokenKind.Required), ("return", TokenKind.Return),
        ("static", TokenKind.Static), ("string", TokenKind.String), ("struct", TokenKind.Struct), ("switch", TokenKind.Switch),
        ("this", TokenKind.This), ("throw", TokenKind.Throw), ("true", TokenKind.True), ("union", TokenKind.Union), ("using", TokenKind.Using),
        ("var", TokenKind.Var), ("void", TokenKind.Void), ("where", TokenKind.Where), ("while", TokenKind.While), ("with", TokenKind.With),
        ("sbyte", TokenKind.ForeignType), ("short", TokenKind.ForeignType), ("ushort", TokenKind.ForeignType), ("uint", TokenKind.ForeignType),
        ("ulong", TokenKind.ForeignType), ("decimal", TokenKind.ForeignType), ("char", TokenKind.ForeignType), ("object", TokenKind.ForeignType),
        ("dynamic", TokenKind.ForeignType),
    ];

    // The word that is such a token.
    public static string Of(TokenKind kind)
    {
        foreach (var (word, own) in Kinds.Pairs())
            if (own == kind) return word;
        throw new Exception("a sign that nobody waits for");
    }

    // The words of C# that stand nowhere in TinyC#, and what to write instead.
    static readonly Dictionary<string, string> Foreign = [
        ("sbyte", "there is no sbyte; write int or byte"),
        ("short", "there is no short; write int"),
        ("ushort", "there is no ushort; write int"),
        ("uint", "there is no uint; write int or long"),
        ("ulong", "there is no ulong; write long"),
        ("decimal", "there is no decimal; write double or long"),
        ("char", "there is no char; a character is a string, as text.Chars() gives it"),
        ("object", "there is no object; write a union of the types it can be, or an interface"),
        ("dynamic", "there is no dynamic; write a union of the types it can be, or an interface"),
        ("abstract", "there is no abstract; write a union and a switch, or an interface"),
        ("virtual", "there is no virtual; write a union and a switch, or an interface"),
        ("override", "there is no override; write a union and a switch, or an interface"),
        ("sealed", "there is no sealed; no class can be extended"),
        ("base", "there is no base; a class extends no other"),
        ("private", "there is no private; what has no public is seen in its own type alone"),
        ("protected", "there is no protected; what has no public is seen in its own type alone"),
        ("ref", "there is no ref; give the new value back as the result"),
        ("out", "there is no out; give back a T?, a tuple or a record struct"),
        ("params", "there is no params; take a List"),
        ("event", "there are no events; give back what happened as data"),
        ("delegate", "there is no delegate; take a Func as a parameter, or write an interface"),
        ("try", "there is no try; give back a T? or a union from what can fail"),
        ("catch", "there is no catch; give back a T? or a union from what can fail"),
        ("finally", "there is no finally; nothing can jump over the statements that follow"),
        ("lock", "there is no lock; a program has one thread"),
        ("goto", "there is no goto; give the loop a name and write break or continue with it"),
        ("do", "there is no do; write while"),
        ("checked", "there is no checked; whole numbers wrap"),
        ("unchecked", "there is no unchecked; whole numbers wrap without it, but among constants alone what does not fit is an error: put one into a local first"),
        ("unsafe", "there is no unsafe; there are no pointers"),
        ("fixed", "there is no fixed; there are no pointers"),
        ("stackalloc", "there is no stackalloc; write a List"),
        ("volatile", "there is no volatile; a program has one thread"),
        ("extern", "there is no extern; a library file declares what is written in C with partial"),
        ("typeof", "there is no typeof; a type is no value"),
        ("sizeof", "there is no sizeof; a type is no value"),
        ("nameof", "there is no nameof; write the name as a string"),
        ("as", "there is no as; write a union and ask with `is Hit h`"),
        ("implicit", "a type converts to no other by itself; write a method"),
        ("explicit", "a type converts to no other by a cast; write a method"),
        ("and", "there is no and between patterns; write if and ? :"),
        ("when", "there is no when; write if and ? : inside the case"),
        ("yield", "there is no yield; add to a List, or keep how far it got in a field"),
        ("await", "there is no await; keep how far it got in a field"),
        ("async", "there is no async; keep how far it got in a field"),
        ("extension", "there is no extension block; write a static method with this in front of its first parameter"),
        ("scoped", "there is no scoped; there are no references to a variable"),
        ("global", "there is no global; a type has a name of one word that no other has"),
        ("__arglist", "__arglist is a word of the C# compiler and no name"),
        ("__makeref", "__makeref is a word of the C# compiler and no name"),
        ("__reftype", "__reftype is a word of the C# compiler and no name"),
        ("__refvalue", "__refvalue is a word of the C# compiler and no name"),
    ];

    // Names of types that the language knows itself.
    static readonly HashSet<string> OwnTypes = ["Enum", "Exception", "Func"];

    // No word of C# begins with a capital letter, so most names are not looked up.
    public static TokenKind KindOf(string word)
    {
        if (word.ByteAt(0) >= 'A' && word.ByteAt(0) <= 'Z') return TokenKind.Name;
        return Kinds.GetOrNull(word) ?? (Foreign.ContainsKey(word) ? TokenKind.Foreign : TokenKind.Name);
    }

    public static string Advice(string word) => Foreign.GetOrNull(word) ?? "";

    public static bool IsKnownType(string name) => OwnTypes.Contains(name);

    // Why no type of a program can have the name, or null.
    public static string? AgainstType(string name)
    {
        if (IsKnownType(name)) return $"{name} means something else in C#; take another name for the type";
        var isSmall = name != "" && name.Utf8().All(letter => letter >= 'a' && letter <= 'z');
        return isSmall ? $"{name} has only small letters, which C# keeps for words of its own; a type begins with a capital letter" : null;
    }
}
