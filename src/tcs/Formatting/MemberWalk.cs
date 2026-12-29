using Parse;
using Syntax;

namespace Formatting;

// A file, its types and their members.
static class MemberWalk
{
    public static void File(Sheet sheet, FileSyntax file)
    {
        Anchor? space = null;
        var first = 0;
        while (sheet.Is(TokenKind.Using) || sheet.Is(TokenKind.Namespace))
        {
            var isUsing = sheet.Is(TokenKind.Using);
            var anchor = sheet.Hold(sheet.Position());
            _ = sheet.Step();
            _ = sheet.Step();
            sheet.Take(TokenKind.Semicolon).BreaksBehind = isUsing ? 1 : 2;
            // To C# the rest of the file stands in the namespace.
            if (isUsing) sheet.Release(anchor);
            else
            {
                space = anchor;
                first = sheet.Position() - 3;
            }
        }
        foreach (var type in file.Types) Type(sheet, type);
        if (space == null) return;
        sheet.Release(space);
        sheet.KeepLine(first);
    }

    static void Type(Sheet sheet, Declaration type)
    {
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        var start = Front(sheet);
        while (!sheet.Is(TokenKind.Name)) _ = sheet.Step();
        _ = sheet.Step();
        switch (type)
        {
            case ClassDeclaration x:
                Parameters(sheet, x.Heading.Parameters);
                if (sheet.Is(TokenKind.Colon)) _ = sheet.Take(TokenKind.Colon);
                foreach (var one in x.Interfaces)
                {
                    ValueWalk.Type(sheet, one);
                    ValueWalk.Comma(sheet);
                }
                Members(sheet, x.Fields, x.Methods);
                break;
            case ValueDeclaration x:
                Parameters(sheet, x.Heading.Parameters);
                Taken(sheet, x.Parts);
                Members(sheet, x.Fields, x.Methods);
                break;
            case UnionDeclaration x:
                Parameters(sheet, x.Heading.Parameters);
                sheet.TakeClose(TokenKind.OpenParen);
                foreach (var one in x.Cases)
                {
                    ValueWalk.Type(sheet, one);
                    ValueWalk.Comma(sheet);
                }
                _ = sheet.Take(TokenKind.CloseParen);
                Members(sheet, x.Fields, x.Methods);
                break;
            case EnumDeclaration x: Names(sheet, x); break;
            case InterfaceDeclaration x:
                Parameters(sheet, x.Heading.Parameters);
                Methods(sheet, x);
                break;
        }
        sheet.Release(anchor);
        sheet.KeepLine(first);
        sheet.KeepLine(start);
    }

    // [Initial] and the words in front. Gives the number of the token behind [Initial].
    static int Front(Sheet sheet)
    {
        if (sheet.Is(TokenKind.OpenBracket))
        {
            _ = sheet.Take(TokenKind.OpenBracket);
            _ = sheet.Step();
            sheet.Take(TokenKind.CloseBracket).BreaksBehind = 1;
        }
        var start = sheet.Position();
        while (IsFront(sheet.Now().Kind)) _ = sheet.Step();
        return start;
    }

    static bool IsFront(TokenKind kind) => kind switch
    {
        TokenKind.Public or TokenKind.Internal or TokenKind.Static or TokenKind.Const or TokenKind.Required or TokenKind.Readonly or TokenKind.Partial => true,
        _ => false,
    };

    // The type parameters of a type or a method.
    static void Parameters(Sheet sheet, List<TypeParameter> parameters)
    {
        if (parameters.Count == 0) return;
        ValueWalk.OpenAngle(sheet);
        for (var i = 0; i < parameters.Count; i++)
        {
            _ = sheet.Step();
            ValueWalk.Comma(sheet);
        }
        sheet.TakeClose(TokenKind.Greater);
    }

    // ( ) with what a method takes, or with the parts of a value.
    static void Taken(Sheet sheet, List<ParameterSyntax> parameters)
    {
        sheet.TakeClose(TokenKind.OpenParen);
        if (sheet.Is(TokenKind.This)) _ = sheet.Take(TokenKind.This);
        foreach (var parameter in parameters)
        {
            ValueWalk.Type(sheet, parameter.Type);
            _ = sheet.Step();
            if (parameter.Default is { } value)
            {
                _ = sheet.Take(TokenKind.Equal);
                ValueWalk.Value(sheet, value);
            }
            ValueWalk.Comma(sheet);
        }
        _ = sheet.Take(TokenKind.CloseParen);
    }

    static void Names(Sheet sheet, EnumDeclaration type)
    {
        var open = sheet.Position();
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        foreach (var member in type.Members)
        {
            var first = sheet.Position();
            var anchor = sheet.Hold(first);
            _ = sheet.Step();
            if (member.Number is { } number)
            {
                _ = sheet.Take(TokenKind.Equal);
                if (number.IsNegative) sheet.Take(TokenKind.Minus).IsCloseBehind = true;
                _ = sheet.Step();
            }
            sheet.Release(anchor);
            sheet.KeepLine(first);
            if (sheet.Is(TokenKind.Comma)) sheet.Take(TokenKind.Comma).BreaksBehind = 0;
        }
        sheet.End(inside);
        sheet.Take(TokenKind.CloseBrace).BreaksBehind = 1;
        sheet.KeepLine(open);
    }

    static void Methods(Sheet sheet, InterfaceDeclaration type)
    {
        var open = sheet.Position();
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        foreach (var method in type.Methods)
        {
            var first = sheet.Position();
            var anchor = sheet.Hold(first);
            Signature(sheet, method, first);
            _ = sheet.Take(TokenKind.Semicolon);
            sheet.Release(anchor);
            sheet.KeepLine(first);
        }
        sheet.End(inside);
        sheet.Take(TokenKind.CloseBrace).BreaksBehind = 1;
        sheet.KeepLine(open);
    }

    // ---- Members

    // ; or { } with the fields and the methods, each kind in the order of the file.
    static void Members(Sheet sheet, List<FieldDeclaration> fields, List<MethodDeclaration> methods)
    {
        if (sheet.Is(TokenKind.Semicolon))
        {
            _ = sheet.Take(TokenKind.Semicolon);
            return;
        }
        var open = sheet.Position();
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        var field = 0;
        var method = 0;
        while (field < fields.Count || method < methods.Count)
        {
            if (method == methods.Count || field < fields.Count && fields[field].At.Start < methods[method].At.Start)
            {
                Field(sheet, fields[field]);
                field++;
            }
            else
            {
                Method(sheet, methods[method]);
                method++;
            }
        }
        sheet.End(inside);
        sheet.Take(TokenKind.CloseBrace).BreaksBehind = 1;
        sheet.KeepLine(open);
    }

    static void Field(Sheet sheet, FieldDeclaration field)
    {
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        _ = Front(sheet);
        ValueWalk.Type(sheet, field.Type);
        _ = sheet.Step();
        if (field.Initial is { } initial)
        {
            _ = sheet.Take(TokenKind.Equal);
            ValueWalk.Value(sheet, initial);
        }
        _ = sheet.Take(TokenKind.Semicolon);
        sheet.Release(anchor);
        sheet.KeepLine(first);
    }

    static void Method(Sheet sheet, MethodDeclaration method)
    {
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        var start = Front(sheet);
        Signature(sheet, method.Signature, first);
        switch (method.Body)
        {
            case BlockSyntax x: StatementWalk.Block(sheet, x, first); break;
            case ArrowBody x:
                _ = sheet.Take(TokenKind.Arrow);
                ValueWalk.Outcome(sheet, x.Value);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case NoBody: _ = sheet.Take(TokenKind.Semicolon); break;
        }
        sheet.Release(anchor);
        sheet.KeepLine(first);
        sheet.KeepLine(start);
    }

    // The method begins with token number `first`.
    static void Signature(Sheet sheet, Signature signature, int first)
    {
        if (signature.Result is { } result) ValueWalk.Type(sheet, result);
        else _ = sheet.Take(TokenKind.Void);
        if (sheet.Is(TokenKind.Operator)) _ = sheet.Take(TokenKind.Operator);
        _ = sheet.Step();
        Parameters(sheet, signature.TypeParameters);
        Taken(sheet, signature.Parameters);
        while (sheet.Is(TokenKind.Where))
        {
            var region = sheet.Add(new Region { Start = sheet.Last().End, Levels = 1, Base = first, IsAtBase = true, First = sheet.Position() });
            _ = sheet.Take(TokenKind.Where);
            _ = sheet.Step();
            _ = sheet.Take(TokenKind.Colon);
            _ = sheet.Step();
            sheet.End(region);
        }
    }
}
