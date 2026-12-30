using Common;
using Syntax;

namespace Parse;

// The type whose members are read, as far as they depend on it.
enum HolderKind { Class, StaticClass, Value, Union }
record struct Holder(HolderKind Kind, string Name, bool IsPartial);

// The words in front of a declaration, and what else stands there. IsWhole: none of the words was wrong.
record struct Front(
    Access Access, bool IsStatic, bool IsConst, bool IsRequired, bool IsReadonly, bool IsPartial, bool IsForInitial, bool IsWhole, string Doc);

// Partial: the names of the methods that say partial.
record struct Members(List<FieldDeclaration> Fields, List<MethodDeclaration> Methods, List<Name> Partial);

static class DeclarationParser
{
    // using* namespace? type_declaration*, and in a library file namespace? using* type_declaration*
    public static FileSyntax ReadFile(Tokens tokens)
    {
        List<Name> usings = [];
        Name? space = null;
        List<Declaration> types = [];
        var isBlock = false; // namespace A { ... }
        while (!tokens.Is(TokenKind.End))
        {
            var start = tokens.Position();
            var token = tokens.Now();
            if (tokens.Is(TokenKind.Using))
            {
                if (types.Count > 0 || !tokens.IsLibrary && space != null) tokens.Refuse(tokens.Of(token), "a using stands at the head of the file");
                usings.Add(ReadUsing(tokens));
            }
            else if (tokens.Is(TokenKind.Namespace))
            {
                if (space != null) tokens.Refuse(tokens.Of(token), "a file has one namespace");
                else if (types.Count > 0) tokens.Refuse(tokens.Of(token), "the namespace stands in front of all types");
                else if (tokens.IsLibrary && usings.Count > 0) tokens.Refuse(tokens.Of(token), "in a library file the namespace stands in front of the usings, so that no type of a game hides what they name");
                space = ReadNamespace(tokens);
                if (tokens.Take(TokenKind.OpenBrace)) isBlock = true;
                else tokens.EndStatement();
            }
            else if (isBlock && tokens.Take(TokenKind.CloseBrace)) isBlock = false;
            else ReadDeclaration(tokens, ReadFront(tokens, false), types);
            tokens.GoOn(start);
        }
        return new FileSyntax { File = tokens.File, Usings = usings, Namespace = space, Types = types };
    }

    // 'using' name ';'
    static Name ReadUsing(Tokens tokens)
    {
        tokens.Expect(TokenKind.Using);
        if (tokens.Is(TokenKind.Static)) tokens.Fail("there is no using static; write the name of the type in front");
        if (tokens.Now().Text == "System") tokens.Fail("what there is of .NET is seen without a using; leave this line out");
        if (tokens.Ahead(1) == TokenKind.Equal) tokens.Fail("a type has one name; write a record struct with a name of its own");
        var name = ReadNamespaceName(tokens);
        tokens.EndStatement();
        return name;
    }

    // 'namespace' name ';'
    static Name ReadNamespace(Tokens tokens)
    {
        tokens.Expect(TokenKind.Namespace);
        var name = ReadNamespaceName(tokens);
        if (Words.IsKnownType(name.Text)) tokens.Refuse(name.At, $"{name.Text} means a type everywhere; take another name for the namespace");
        if (tokens.Is(TokenKind.OpenBrace)) tokens.Refuse(name.At, "a namespace holds the whole file; write namespace A;");
        return name;
    }

    static Name ReadNamespaceName(Tokens tokens)
    {
        var start = tokens.Position();
        var name = tokens.NewName("the name of a namespace");
        while (tokens.Take(TokenKind.Dot))
        {
            _ = tokens.ExpectName("a name");
            tokens.Refuse(tokens.Since(start), "a namespace has a name of one word");
            name = new Name(name.At, "");
        }
        return name;
    }

    // ---- In front of a type or a member

    // 'public'? 'static'? and so on, in one order. In a library file also attributes, `internal` and `partial`.
    static Front ReadFront(Tokens tokens, bool isMember)
    {
        var front = new Front(Access.Private, false, false, false, false, false, false, true, tokens.Doc());
        front = front with { IsForInitial = ReadInitial(tokens) };
        var before = 0;
        while (Rank(tokens) is { } rank)
        {
            var token = tokens.Next();
            if (rank > 0 && rank <= before) tokens.Refuse(tokens.Of(token), "the words in front stand in the order public static readonly, public static partial");
            if (rank > 0) before = rank;
            if (WrongWord(token, tokens.IsLibrary, isMember) is { } wrong)
            {
                tokens.Refuse(tokens.Of(token), wrong);
                front = front with { IsWhole = false };
            }
            else front = With(front, token.Kind);
        }
        return front;
    }

    // The place of a word in the order of those in front of a declaration, 0 for one that only C# has. null when no such word stands here.
    static int? Rank(Tokens tokens) => tokens.Kind() switch
    {
        TokenKind.Public or TokenKind.Internal => 1,
        TokenKind.Static or TokenKind.Const or TokenKind.Required => 2,
        TokenKind.Readonly or TokenKind.Partial => 3,
        TokenKind.Foreign => IsModifier(tokens.Now().Text) ? 0 : null,
        _ => null,
    };

    static bool IsModifier(string word) => word switch
    {
        "private" or "protected" or "abstract" or "virtual" or "override" or "sealed" or "extern" or "async" or "unsafe" or "volatile" or "ref" => true,
        _ => false,
    };

    static string? WrongWord(Token token, bool isLibrary, bool isMember) => token.Kind switch
    {
        TokenKind.Foreign => Words.Advice(token.Text),
        TokenKind.Internal => isLibrary ? null : "internal stands only in the files of a library; what has no public is seen in its own type alone",
        TokenKind.Partial => isLibrary ? null : "partial stands only in the files of a library; a type stands in one place",
        TokenKind.Public => isMember ? null : "a type has no public; every type is seen everywhere",
        TokenKind.Const or TokenKind.Required or TokenKind.Readonly => isMember ? null : $"a type has no {token.Text}",
        _ => null,
    };

    static Front With(Front front, TokenKind word) => word switch
    {
        TokenKind.Public => front with { Access = Access.Public },
        TokenKind.Internal => front with { Access = Access.Internal },
        TokenKind.Static => front with { IsStatic = true },
        TokenKind.Const => front with { IsConst = true },
        TokenKind.Required => front with { IsRequired = true },
        TokenKind.Readonly => front with { IsReadonly = true },
        _ => front with { IsPartial = true },
    };

    // ('[' 'Initial' ']')?, in a library file
    static bool ReadInitial(Tokens tokens)
    {
        var isInitial = tokens.IsLibrary && tokens.Is(TokenKind.OpenBracket) && tokens.TextAhead(1) == "Initial" && tokens.Ahead(2) == TokenKind.CloseBracket;
        if (isInitial) tokens.SkipBrackets();
        RefuseAttributes(tokens);
        return isInitial;
    }

    static void RefuseAttributes(Tokens tokens)
    {
        while (tokens.Is(TokenKind.OpenBracket))
        {
            tokens.Refuse(tokens.Of(tokens.Now()), !tokens.IsLibrary ? "there are no attributes"
                : tokens.Ahead(1) == TokenKind.Name ? $"{tokens.TextAhead(1)} can not stand here; {InitialPlace}"
                : InitialPlace);
            tokens.SkipBrackets();
        }
    }

    const string InitialPlace = "the only attribute is [Initial], in front of a class, a record struct, a method or an operator";

    // ---- Types

    static void ReadDeclaration(Tokens tokens, Front front, List<Declaration> types)
    {
        var token = tokens.Now();
        if (front.IsStatic && !tokens.Is(TokenKind.Class) && IsTypeWord(tokens.Kind())) tokens.Refuse(tokens.Of(token), "only a class can be static");
        if (front.IsForInitial && !tokens.Is(TokenKind.Class) && !tokens.Is(TokenKind.Record)) tokens.Refuse(tokens.Of(token), InitialPlace);
        switch (tokens.Kind())
        {
            case TokenKind.Class: types.Add(ReadClass(tokens, front)); break;
            case TokenKind.Record or TokenKind.Struct: types.Add(ReadValue(tokens, front)); break;
            case TokenKind.Union: types.Add(ReadUnion(tokens, front)); break;
            case TokenKind.Enum: types.Add(ReadEnum(tokens, front)); break;
            case TokenKind.Interface: types.Add(ReadInterface(tokens, front)); break;
            case TokenKind.Semicolon:
                _ = tokens.Next();
                tokens.Refuse(tokens.Of(token), "there is no ; behind a type");
                break;
            default:
                tokens.Fail(token.Text == "global" && tokens.Ahead(1) == TokenKind.Using ? "there is no global using; write it in every file that needs it"
                    : token.Kind == TokenKind.Foreign ? Words.Advice(token.Text)
                    : token.Text == "file" ? "there is no file; every type is seen everywhere"
                    : "in a file stand types; fields, methods and statements stand in a type");
                break;
        }
    }

    static bool IsTypeWord(TokenKind kind) =>
        kind == TokenKind.Class || kind == TokenKind.Record || kind == TokenKind.Struct || kind == TokenKind.Union || kind == TokenKind.Enum || kind == TokenKind.Interface;

    static Name ReadTypeName(Tokens tokens, string what)
    {
        var name = tokens.NewName(what);
        if (Words.AgainstType(name.Text) is { } wrong) tokens.Refuse(name.At, wrong);
        return name;
    }

    // ('<' name (',' name)* '>')?
    static List<TypeParameter> ReadTypeParameters(Tokens tokens)
    {
        List<TypeParameter> parameters = [];
        if (!tokens.Take(TokenKind.Less)) return parameters;
        parameters.Add(ReadTypeParameter(tokens));
        while (tokens.Take(TokenKind.Comma)) parameters.Add(ReadTypeParameter(tokens));
        tokens.Expect(TokenKind.Greater);
        return parameters;
    }

    static TypeParameter ReadTypeParameter(Tokens tokens)
    {
        RefuseAttributes(tokens);
        if (tokens.Is(TokenKind.In) || tokens.TextAhead(0) == "out") tokens.Refuse(tokens.Of(tokens.Next()), "a type parameter has no in and no out in front; List<Bat> is no List<IActor>");
        return new TypeParameter(ReadTypeName(tokens, "the name of a type parameter"), Constraint.None);
    }

    // ('where' name ':' ('struct' | 'class'))*, in a library file and behind a method
    static List<TypeParameter> ReadConstraints(Tokens tokens, List<TypeParameter> parameters, bool isMethod)
    {
        if (!tokens.Is(TokenKind.Where)) return parameters;
        Dictionary<string, Constraint> constraints = [];
        while (tokens.Is(TokenKind.Where))
        {
            var word = tokens.Next();
            if (!tokens.IsLibrary) tokens.Refuse(tokens.Of(word), "there is no where; take what a T has to do as a lambda or an interface");
            else if (!isMethod) tokens.Refuse(tokens.Of(word), "a where stands behind a method; a type has none");
            var name = tokens.ExpectName("the name of a type parameter");
            tokens.Expect(TokenKind.Colon);
            var constraint = tokens.Is(TokenKind.Struct) ? Constraint.Struct : Constraint.Class;
            if (!tokens.Take(TokenKind.Struct) && !tokens.Take(TokenKind.Class))
            {
                if (tokens.IsLibrary) tokens.Fail("behind where T : stands struct or class");
                // Whatever else C# lets stand here.
                while (!tokens.Is(TokenKind.OpenBrace) && !tokens.Is(TokenKind.Arrow) && !tokens.Is(TokenKind.Semicolon) && !tokens.Is(TokenKind.Where) && !tokens.Is(TokenKind.End)) _ = tokens.Next();
            }
            if (!parameters.Any(parameter => parameter.Name.Text == name.Text)) tokens.Refuse(name.At, $"there is no type parameter {name.Text}");
            else if (constraints.ContainsKey(name.Text)) tokens.Refuse(name.At, $"{name.Text} has a where already");
            constraints[name.Text] = constraint;
        }
        return parameters.Select(parameter => parameter with { Constraint = constraints.GetOrNull(parameter.Name.Text) ?? Constraint.None });
    }

    static Heading Head(Front front, Name name, List<TypeParameter> parameters) =>
        new Heading(name, front.Access == Access.Internal, front.IsForInitial, parameters, front.Doc);

    // 'class' name type_parameters? (':' named_type (',' named_type)*)? '{' member* '}'
    static ClassDeclaration ReadClass(Tokens tokens, Front front)
    {
        tokens.Expect(TokenKind.Class);
        var name = ReadTypeName(tokens, "the name of the type");
        var start = tokens.Position();
        var parameters = ReadTypeParameters(tokens);
        if (front.IsStatic && parameters.Count > 0) tokens.Refuse(tokens.Since(start), "a static class has no type parameters; its methods have them");
        if (tokens.Is(TokenKind.OpenParen))
        {
            tokens.Refuse(name.At, "there are no constructors; write fields, and required where new has to set them");
            tokens.SkipBrackets();
        }
        List<TypeSyntax> interfaces = [];
        var colon = tokens.Now();
        if (tokens.Take(TokenKind.Colon))
        {
            if (front.IsStatic) tokens.Refuse(tokens.Of(colon), "a static class implements nothing");
            interfaces.Add(TypeParser.ReadNamedType(tokens));
            while (tokens.Take(TokenKind.Comma)) interfaces.Add(TypeParser.ReadNamedType(tokens));
        }
        parameters = ReadConstraints(tokens, parameters, false);
        var members = ReadMembers(tokens, new Holder(front.IsStatic ? HolderKind.StaticClass : HolderKind.Class, name.Text, front.IsPartial));
        return new ClassDeclaration(Head(front, name, parameters), front.IsStatic, front.IsStatic && front.IsPartial, interfaces, members.Fields, members.Methods);
    }

    // 'record' 'struct' name type_parameters? '(' parameters? ')' (';' | '{' member* '}')
    static ValueDeclaration ReadValue(Tokens tokens, Front front)
    {
        var token = tokens.Now();
        var isRecord = tokens.Take(TokenKind.Record);
        var isStruct = tokens.Take(TokenKind.Struct);
        if (!isRecord || !isStruct)
        {
            tokens.Refuse(tokens.Of(token), isRecord ? "a record is a record struct" : "a struct is a record struct with its parts in ( ): record struct Cell(int X, int Y);");
            _ = tokens.Take(TokenKind.Class);
        }
        var name = ReadTypeName(tokens, "the name of the type");
        var parameters = ReadTypeParameters(tokens);
        List<ParameterSyntax> parts = [];
        if (isRecord && isStruct || tokens.Is(TokenKind.OpenParen)) parts = ReadParameters(tokens, false);
        if (!isRecord || !isStruct) tokens.GiveUp();
        if (tokens.Is(TokenKind.Colon)) tokens.Fail("only a class implements an interface");
        parameters = ReadConstraints(tokens, parameters, false);
        var members = ReadOptionalMembers(tokens, new Holder(HolderKind.Value, name.Text, front.IsPartial));
        return new ValueDeclaration(Head(front, name, parameters), parts, members.Fields, members.Methods);
    }

    // 'union' name type_parameters? '(' type (',' type)+ ')' (';' | '{' member* '}')
    static UnionDeclaration ReadUnion(Tokens tokens, Front front)
    {
        tokens.Expect(TokenKind.Union);
        var name = ReadTypeName(tokens, "the name of the type");
        var parameters = ReadTypeParameters(tokens);
        var open = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        List<TypeSyntax> cases = [ReadCase(tokens)];
        while (tokens.Take(TokenKind.Comma)) cases.Add(ReadCase(tokens));
        if (cases.Count == 1) tokens.Refuse(cases[0].At, "a union has two cases or more");
        tokens.Close(open);
        if (tokens.Is(TokenKind.Colon)) tokens.Fail("only a class implements an interface");
        parameters = ReadConstraints(tokens, parameters, false);
        var members = ReadOptionalMembers(tokens, new Holder(HolderKind.Union, name.Text, front.IsPartial));
        return new UnionDeclaration(Head(front, name, parameters), cases, members.Fields, members.Methods);
    }

    static TypeSyntax ReadCase(Tokens tokens)
    {
        var type = TypeParser.ReadType(tokens);
        if (tokens.Is(TokenKind.Name)) tokens.Fail("the cases of a union are types without names");
        return type;
    }

    // 'enum' name '{' name (',' name)* ','? '}', in a library file with ('=' expression)? behind a name
    static EnumDeclaration ReadEnum(Tokens tokens, Front front)
    {
        tokens.Expect(TokenKind.Enum);
        if (front.IsPartial) tokens.Refuse(tokens.Since(tokens.Position() - 1), "an enum is not partial");
        var name = ReadTypeName(tokens, "the name of the type");
        if (tokens.Is(TokenKind.Less)) tokens.Fail("an enum has no type parameters");
        if (tokens.Take(TokenKind.Colon))
        {
            var type = TypeParser.ReadType(tokens);
            tokens.Refuse(type.At, "an enum has no type behind its name");
        }
        List<EnumMember> members = [];
        if (tokens.Open(TokenKind.OpenBrace) is not { } open) return new EnumDeclaration(Head(front, name, []), members);
        while (!tokens.Is(TokenKind.CloseBrace) || members.Count == 0)
        {
            var start = tokens.Position();
            var doc = tokens.Doc();
            RefuseAttributes(tokens);
            var member = tokens.NewName("a name");
            members.Add(new EnumMember(member, ReadNumber(tokens), doc));
            if (!tokens.Another(open, start)) break;
        }
        tokens.Expect(TokenKind.CloseBrace);
        return new EnumDeclaration(Head(front, name, []), members);
    }

    // ('=' '-'? integer)?
    static WrittenNumber? ReadNumber(Tokens tokens)
    {
        var equal = tokens.Now();
        if (!tokens.Take(TokenKind.Equal)) return null;
        var start = tokens.Position();
        var isNegative = tokens.Is(TokenKind.Minus);
        var digits = isNegative ? 1 : 0;
        var text = tokens.TextAhead(digits);
        var isNumber = tokens.Ahead(digits) == TokenKind.IntegerLiteral && (tokens.Ahead(digits + 1) == TokenKind.Comma || tokens.Ahead(digits + 1) == TokenKind.CloseBrace);
        var whole = ExpressionParser.ReadExpression(tokens);
        if (!tokens.IsLibrary) tokens.Refuse(tokens.Of(equal), "the names of an enum have no numbers");
        else if (!isNumber) tokens.Refuse(whole.At, "the number of a name is a whole number of the kind int");
        return isNumber ? new WrittenNumber(tokens.Since(start), text, isNegative) : null;
    }

    // 'interface' name type_parameters? '{' signature* '}'
    static InterfaceDeclaration ReadInterface(Tokens tokens, Front front)
    {
        tokens.Expect(TokenKind.Interface);
        if (front.IsPartial) tokens.Refuse(tokens.Since(tokens.Position() - 1), "an interface is not partial");
        var name = ReadTypeName(tokens, "the name of the type");
        var parameters = ReadTypeParameters(tokens);
        if (tokens.Is(TokenKind.Colon)) tokens.Fail("an interface takes no other one in");
        parameters = ReadConstraints(tokens, parameters, false);
        List<Signature> methods = [];
        tokens.Expect(TokenKind.OpenBrace);
        while (!tokens.Is(TokenKind.CloseBrace) && !tokens.Is(TokenKind.End))
        {
            var start = tokens.Position();
            if (ReadSignature(tokens) is { } signature) methods.Add(signature);
            tokens.GoOn(start);
        }
        tokens.Expect(TokenKind.CloseBrace);
        return new InterfaceDeclaration(Head(front, name, parameters), methods);
    }

    // (type | 'void') name type_parameters? '(' parameters? ')' ';'
    static Signature? ReadSignature(Tokens tokens)
    {
        var doc = tokens.Doc();
        RefuseAttributes(tokens);
        var isWhole = Rank(tokens) == null;
        if (!isWhole)
        {
            tokens.Refuse(tokens.Of(tokens.Now()), "a method of an interface has no word in front; everybody can call it");
            while (Rank(tokens) != null) _ = tokens.Next();
        }
        if (tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.OpenParen)
        {
            if (isWhole) tokens.Refuse(tokens.Of(tokens.Now()), NoResult);
            tokens.GiveUp();
            return null;
        }
        var result = ReadResult(tokens);
        var name = tokens.NewName("the name of a method");
        if (tokens.Is(TokenKind.OpenBrace) || tokens.Is(TokenKind.Arrow))
        {
            RefuseProperty(tokens, name);
            return null;
        }
        if (tokens.Is(TokenKind.Equal) || tokens.Is(TokenKind.Semicolon))
        {
            if (isWhole) tokens.Refuse(name.At, "an interface holds only methods");
            tokens.GiveUp();
            return null;
        }
        var signature = ReadMethodHead(tokens, false, doc, result, name, false);
        if (tokens.Is(TokenKind.OpenBrace) || tokens.Is(TokenKind.Arrow))
        {
            tokens.Refuse(name.At, "a method of an interface has no body");
            _ = ReadBody(tokens, false);
        }
        else tokens.EndStatement();
        return signature;
    }

    // ---- Members

    // ';' | '{' member* '}'
    static Members ReadOptionalMembers(Tokens tokens, Holder holder) =>
        tokens.Take(TokenKind.Semicolon) ? new Members([], [], []) : ReadMembers(tokens, holder);

    static Members ReadMembers(Tokens tokens, Holder holder)
    {
        var members = new Members([], [], []);
        tokens.Expect(TokenKind.OpenBrace);
        while (!tokens.Is(TokenKind.CloseBrace) && !tokens.Is(TokenKind.End))
        {
            var start = tokens.Position();
            ReadMember(tokens, holder, members);
            tokens.GoOn(start);
        }
        tokens.Expect(TokenKind.CloseBrace);
        if (!holder.IsPartial && members.Partial.Count > 0) tokens.Refuse(members.Partial[0].At, "a partial method stands in a partial type");
        return members;
    }

    // Puts the field or the method that stands here into `members`.
    static void ReadMember(Tokens tokens, Holder holder, Members members)
    {
        var start = tokens.Position();
        var front = ReadFront(tokens, true);
        var token = tokens.Now();
        if (IsTypeWord(tokens.Kind()))
        {
            tokens.Refuse(tokens.Of(token), "a type does not stand in another one; write it next to it");
            List<Declaration> unused = [];
            ReadDeclaration(tokens, front with { IsStatic = false }, unused);
            return;
        }
        if (tokens.Is(TokenKind.Semicolon)) tokens.Fail("there is no ; behind a method");
        if (tokens.Is(TokenKind.Foreign)) tokens.Fail(Words.Advice(token.Text));
        if (tokens.Is(TokenKind.Tilde)) tokens.Fail("there are no destructors; what has an end is ended by a call");
        if (tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.OpenParen)
        {
            RefuseConstructor(tokens, holder);
            return;
        }
        if (tokens.Take(TokenKind.Var)) tokens.Refuse(tokens.Of(token), "a field says its type; var is for variables in a method");
        var result = token.Kind == TokenKind.Var ? new TypeSyntax(tokens.Of(token), new NamedType("", TypeParser.NoArguments)) : ReadResult(tokens);
        if (tokens.Is(TokenKind.Operator))
        {
            if (ReadOperator(tokens, holder, start, front, result) is { } method) members.Methods.Add(method);
            return;
        }
        if (tokens.Is(TokenKind.This))
        {
            tokens.Refuse(tokens.Of(tokens.Next()), "there are no indexers; write a method");
            if (tokens.Is(TokenKind.OpenBracket)) tokens.SkipBrackets();
            SkipProperty(tokens);
            return;
        }
        var name = tokens.NewName("a name");
        if (tokens.Is(TokenKind.Dot)) tokens.Fail("a method has a name of one word; write it without the interface, and public");
        if (tokens.Is(TokenKind.OpenParen) || tokens.Is(TokenKind.Less))
        {
            members.Methods.Add(ReadMethod(tokens, holder, start, front, result, name));
            if (front.IsPartial) members.Partial.Add(name);
        }
        else if (tokens.Is(TokenKind.OpenBrace) || tokens.Is(TokenKind.Arrow)) RefuseProperty(tokens, name);
        else members.Fields.Add(ReadField(tokens, holder, start, front, result, name));
    }

    // type | 'void'
    static TypeSyntax? ReadResult(Tokens tokens)
    {
        if (tokens.Take(TokenKind.Void)) return null;
        return TypeParser.ReadType(tokens);
    }

    const string NoResult = "in front of the name of a method stands the type of its result, or void";

    static void RefuseConstructor(Tokens tokens, Holder holder)
    {
        var name = tokens.Next();
        if (name.Text == holder.Name)
        {
            tokens.Refuse(tokens.Of(name), "there are no constructors; write new Enemy { Hp = 3 }, or a static method that makes one");
            tokens.GiveUp();
            return;
        }
        tokens.Refuse(tokens.Of(name), NoResult);
        tokens.SkipBrackets();
        _ = ReadBody(tokens, false);
    }

    static void RefuseProperty(Tokens tokens, Name name)
    {
        tokens.Refuse(name.At, "there are no properties; write a field or a method");
        SkipProperty(tokens);
    }

    // { get; set; } = value; or => value;
    static void SkipProperty(Tokens tokens)
    {
        if (tokens.Is(TokenKind.OpenBrace))
        {
            tokens.SkipBrackets();
            if (!tokens.Take(TokenKind.Equal)) return;
        }
        else tokens.Expect(TokenKind.Arrow);
        _ = ExpressionParser.ReadOutcome(tokens);
        tokens.EndStatement();
    }

    // 'public'? 'static'? type name '=' initial_value ';' | 'public' 'required' type name ';'
    // | 'public'? 'const' type name '=' expression ';' | 'public'? 'static' 'readonly' type name '=' initial_value ';'
    // It began at token number `start`.
    static FieldDeclaration ReadField(Tokens tokens, Holder holder, int start, Front front, TypeSyntax? type, Name name)
    {
        var isConstant = front.IsConst || front.IsStatic && front.IsReadonly;
        var kind = front.IsConst ? FieldKind.Const : isConstant ? FieldKind.StaticReadonly : front.IsStatic ? FieldKind.Static : FieldKind.Instance;
        if (WrongField(holder, front, type, isConstant) is { } wrong) tokens.Refuse(name.At, wrong);
        ExpressionSyntax? initial = null;
        var equal = tokens.Now();
        if (tokens.Take(TokenKind.Equal))
        {
            if (front.IsRequired) tokens.Refuse(tokens.Of(equal), "a required field has no initial value; new sets it");
            initial = ExpressionParser.ReadExpression(tokens);
        }
        else if (!front.IsRequired && tokens.Is(TokenKind.Semicolon)) tokens.Refuse(name.At, "a field has an initial value, or it is public required");
        if (tokens.Is(TokenKind.Comma)) tokens.Fail("a declaration makes one field; write another one for the next");
        tokens.EndStatement();
        return new FieldDeclaration(tokens.Since(start), name, type ?? new TypeSyntax(name.At, new NamedType("", TypeParser.NoArguments)), front.Access, kind, initial, front.Doc);
    }

    static string? WrongField(Holder holder, Front front, TypeSyntax? type, bool isConstant)
    {
        if (type == null) return "void is no type; it stands only in front of a method";
        if (front.IsPartial) return "a field is not partial";
        if (front.IsForInitial) return InitialPlace;
        if (front.IsReadonly && !front.IsStatic) return "readonly stands only behind static";
        if (front.IsRequired && front.Access == Access.Private) return "a required field is public; new has to see it";
        if (isConstant || holder.Kind == HolderKind.Class || holder.Kind == HolderKind.StaticClass) return null;
        return holder.Kind == HolderKind.Value ? "the parts of a record struct stand in its ( ); here stand const, static readonly and methods" : "a union has no fields; here stand const, static readonly and methods";
    }

    // It began at token number `start`, and its name has been read.
    static MethodDeclaration ReadMethod(Tokens tokens, Holder holder, int start, Front front, TypeSyntax? result, Name name)
    {
        if (front.IsConst || front.IsRequired || front.IsReadonly) tokens.Refuse(name.At, "in front of a method stand only public and static");
        var isExtension = IsExtension(tokens);
        if (isExtension && !(front.IsStatic && holder.Kind == HolderKind.StaticClass)) tokens.Refuse(name.At, "a method with this in front of its first parameter is static and stands in a static class");
        var signature = ReadMethodHead(tokens, front.IsForInitial, front.Doc, result, name, isExtension);
        var kind = isExtension ? MethodKind.Extension : front.IsStatic ? MethodKind.Static : MethodKind.Instance;
        var body = ReadMethodBody(tokens, front, name, result == null);
        return new MethodDeclaration(tokens.Since(start), signature, front.Access, kind, body);
    }

    static Body ReadMethodBody(Tokens tokens, Front front, Name name, bool givesNothing)
    {
        if (front.IsPartial && front.Access == Access.Private) tokens.Refuse(name.At, "a partial method is public or internal");
        if (tokens.Take(TokenKind.Semicolon))
        {
            if (!front.IsPartial && front.IsWhole) tokens.Refuse(name.At, "a method has a body: { } or =>");
            return new NoBody();
        }
        if (front.IsPartial && (tokens.Is(TokenKind.OpenBrace) || tokens.Is(TokenKind.Arrow))) tokens.Refuse(name.At, "a partial method has its body in C; here it ends with ;");
        return ReadBody(tokens, givesNothing);
    }

    // block | '=>' outcome ';'
    static Body ReadBody(Tokens tokens, bool givesNothing)
    {
        if (!tokens.Is(TokenKind.Arrow)) return StatementParser.ReadBlock(tokens);
        _ = tokens.Next();
        var start = tokens.Position();
        var value = ExpressionParser.ReadOutcome(tokens);
        if (givesNothing && value is ExpressionSyntax call && call.Form is InvocationSyntax && tokens.IsParenthesized(start, call.At))
            tokens.Refuse(call.At, "a method that gives nothing has a call behind its =>, without ( ) around it");
        tokens.EndStatement();
        return new ArrowBody(value);
    }

    // type_parameters? '(' parameters? ')' and the constraints of a library file. The name has been read.
    static Signature ReadMethodHead(Tokens tokens, bool isForInitial, string doc, TypeSyntax? result, Name name, bool isExtension)
    {
        var types = ReadTypeParameters(tokens);
        var parameters = ReadParameters(tokens, isExtension);
        types = ReadConstraints(tokens, types, true);
        return new Signature(name, types, parameters, result, isForInitial, doc);
    }

    // Whether the parameters that follow begin with this.
    static bool IsExtension(Tokens tokens)
    {
        var ahead = 0;
        while (tokens.Ahead(ahead) != TokenKind.OpenParen && tokens.Ahead(ahead) != TokenKind.End) ahead++;
        return tokens.Ahead(ahead + 1) == TokenKind.This;
    }

    // '(' ('this'? parameter (',' parameter)*)? ')'
    static List<ParameterSyntax> ReadParameters(Tokens tokens, bool isExtension)
    {
        var open = tokens.Position();
        List<ParameterSyntax> parameters = [];
        tokens.Expect(TokenKind.OpenParen);
        if (isExtension) tokens.Expect(TokenKind.This);
        if (!tokens.Is(TokenKind.CloseParen))
        {
            parameters.Add(ReadParameter(tokens));
            while (tokens.Take(TokenKind.Comma)) parameters.Add(ReadParameter(tokens));
        }
        tokens.Close(open);
        if (isExtension && parameters.Count > 0 && parameters[0].Default is { } value) tokens.Refuse(value.At, "the value in front of the point is always there; it has no default");
        return parameters;
    }

    // type name ('=' expression)?
    static ParameterSyntax ReadParameter(Tokens tokens)
    {
        RefuseAttributes(tokens);
        var word = tokens.Now();
        if (tokens.Take(TokenKind.In)) tokens.Refuse(tokens.Of(word), "there is no in; a value is handed over as it is");
        else if (tokens.Is(TokenKind.This)) tokens.Fail("this stands only in front of the first parameter of a static method");
        else if (tokens.Is(TokenKind.Foreign) && (word.Text == "ref" || word.Text == "out" || word.Text == "params" || word.Text == "scoped"))
            tokens.Refuse(tokens.Of(tokens.Next()), Words.Advice(word.Text));
        var type = TypeParser.ReadType(tokens);
        var name = tokens.NewName("the name of a parameter");
        ExpressionSyntax? value = null;
        if (tokens.Take(TokenKind.Equal)) value = ExpressionParser.ReadExpression(tokens);
        return new ParameterSyntax(type, name, value);
    }

    // 'public' 'static' type 'operator' ('+' | '-' | '*' | '/' | '%') '(' parameters ')' body. The type has been read.
    static MethodDeclaration? ReadOperator(Tokens tokens, Holder holder, int start, Front front, TypeSyntax? result)
    {
        var operatorWord = tokens.Next();
        var sign = tokens.Now();
        if (holder.Kind != HolderKind.Value) tokens.Refuse(tokens.Of(operatorWord), "operators stand only in a record struct");
        else if (front.Access != Access.Public || !front.IsStatic || front.IsReadonly || front.IsPartial) tokens.Refuse(tokens.Of(operatorWord), "in front of an operator stands public static");
        else if (result == null) tokens.Refuse(tokens.Of(operatorWord), "an operator has a result");
        if (SignOf(sign.Kind) is not { } text)
        {
            var word = sign.Kind == TokenKind.Foreign ? $"there is no {sign.Text} here; " : "";
            tokens.Fail($"{word}only + - * / and % can be written for a type");
            return null;
        }
        var name = new Name(tokens.Of(tokens.Next()), text);
        var open = tokens.Position();
        var parameters = ReadParameters(tokens, false);
        if (parameters.Count != 2 && !(parameters.Count == 1 && text == "-"))
            tokens.Refuse(tokens.Since(open), "an operator has two parameters; only - can stand in front of one");
        var signature = new Signature(name, [], parameters, result, front.IsForInitial, front.Doc);
        var body = ReadBody(tokens, false);
        return new MethodDeclaration(tokens.Since(start), signature, front.Access, MethodKind.Operator, body);
    }

    static string? SignOf(TokenKind kind) => kind switch
    {
        TokenKind.Plus => "+",
        TokenKind.Minus => "-",
        TokenKind.Star => "*",
        TokenKind.Slash => "/",
        TokenKind.Percent => "%",
        _ => null,
    };
}
