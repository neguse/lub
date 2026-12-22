using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsTests;

// The outline of a tree of the C# compiler, in the words of TcsOutline. A form that TinyC# does not have is written as `C# <kind>`, so it never
// equals anything.
sealed class CSharpOutline
{
    readonly Outline o = new();
    readonly int[] bytes; // by the number of a char of the text, the number of its first byte

    CSharpOutline(string text)
    {
        bytes = new int[text.Length + 1];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            // Two halves of one character are 4 bytes together.
            bytes[i + 1] = bytes[i] + (c < 0x80 ? 1 : c < 0x800 || char.IsSurrogate(c) ? 2 : 3);
        }
    }

    public static string Of(string text, SyntaxNode root)
    {
        var outline = new CSharpOutline(text);
        outline.File((CompilationUnitSyntax)root);
        return outline.o.ToString();
    }

    Span At(Microsoft.CodeAnalysis.Text.TextSpan span) => new(bytes[span.Start], bytes[span.End]);
    void Line(string label, SyntaxNode node) => o.Line(label, At(node.Span));
    void Name(string role, SyntaxToken name) => o.Line($"{role} {name.ValueText}", At(name.Span));
    void Node(string label, SyntaxNode node, Action inside)
    {
        Line(label, node);
        o.In(inside);
    }
    void Unknown(SyntaxNode node) => Line($"C# {node.Kind()}", node);

    static void Each<T>(IEnumerable<T> items, Action<T> show)
    {
        foreach (var item in items) show(item);
    }

    void File(CompilationUnitSyntax file)
    {
        Each(file.AttributeLists, Unknown);
        Each(file.Usings, x =>
        {
            if (x is { Alias: null, Name: IdentifierNameSyntax name } && x.StaticKeyword == default && x.GlobalKeyword == default) Name("using", name.Identifier);
            else Unknown(x);
        });
        Each(file.Members, x =>
        {
            if (x is FileScopedNamespaceDeclarationSyntax { Name: IdentifierNameSyntax name } space)
            {
                Name("namespace", name.Identifier);
                Each(space.Usings, Unknown);
                Each(space.Members, Declaration);
            }
            else Declaration(x);
        });
    }

    // ---- Types

    void Type(TypeSyntax type)
    {
        switch (type)
        {
            case PredefinedTypeSyntax x: Line($"type {x.Keyword.ValueText}", x); break;
            case IdentifierNameSyntax x: Line($"type {x.Identifier.ValueText}", x); break;
            case GenericNameSyntax x: Node($"type {x.Identifier.ValueText}", x, () => Each(x.TypeArgumentList.Arguments, Type)); break;
            case NullableTypeSyntax x: Node("maybe", x, () => Type(x.ElementType)); break;
            case TupleTypeSyntax x:
                Node("tuple type", x, () => Each(x.Elements, element =>
                {
                    Name("element", element.Identifier);
                    Type(element.Type);
                }));
                break;
            default: Unknown(type); break;
        }
    }

    // ---- Declarations

    static bool Has(SyntaxTokenList modifiers, SyntaxKind kind) => modifiers.Any(kind);

    void Declaration(MemberDeclarationSyntax declaration)
    {
        switch (declaration)
        {
            case ClassDeclarationSyntax { ParameterList: null } x:
                Heading(Has(x.Modifiers, SyntaxKind.StaticKeyword) ? "static class" : "class", x, () => Each(x.BaseList?.Types ?? [], type => Type(type.Type)));
                break;
            case RecordDeclarationSyntax { ParameterList: { } parts, BaseList: null } x when x.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword):
                Heading("record struct", x, () => Each(parts.Parameters, Parameter));
                break;
            case UnionDeclarationSyntax { ParameterList: { } cases, BaseList: null } x:
                Heading("union", x, () => Each(cases.Parameters, part => Type(part.Type!)));
                break;
            case InterfaceDeclarationSyntax { BaseList: null } x: Heading("interface", x, () => { }); break;
            case EnumDeclarationSyntax { BaseList: null } x:
                Head("enum", x, x.Identifier, x.AttributeLists, () => Each(x.Members, member =>
                {
                    Name("member", member.Identifier);
                    o.In(() =>
                    {
                        Doc(member);
                        if (member.EqualsValue is { } number) Expression(number.Value);
                    });
                }));
                break;
            default: Unknown(declaration); break;
        }
    }

    void Head(string kind, BaseTypeDeclarationSyntax type, SyntaxToken name, SyntaxList<AttributeListSyntax> attributes, Action inside)
    {
        Name(Has(type.Modifiers, SyntaxKind.InternalKeyword) ? $"internal {kind}" : kind, name);
        o.In(() =>
        {
            Doc(type);
            Attributes(attributes);
            inside();
        });
    }

    void Heading(string kind, TypeDeclarationSyntax type, Action inside) => Head(kind, type, type.Identifier, type.AttributeLists, () =>
    {
        TypeParameters(type.TypeParameterList, type.ConstraintClauses);
        inside();
        Each(type.Members.OfType<FieldDeclarationSyntax>(), Field);
        Each(type.Members.Where(member => member is not FieldDeclarationSyntax), Method);
    });

    // The `///` lines in front of the node.
    void Doc(SyntaxNode node)
    {
        var lines = node.GetLeadingTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
            .SelectMany(trivia => trivia.ToFullString().TrimEnd().Split('\n'))
            .Select(line => line.Trim('\r').TrimStart())
            .Select(line => line.StartsWith("/// ") ? line[4..] : line.StartsWith("///") ? line[3..] : line)
            .ToArray();
        if (lines.Length > 0) o.Line($"doc {Outline.Quote(string.Join('\n', lines))}");
    }

    void Attributes(SyntaxList<AttributeListSyntax> lists) => Each(lists, list =>
    {
        if (list.Target != null || list.Attributes is not [{ Name: IdentifierNameSyntax name } attribute]) Unknown(list);
        else
        {
            Name("attribute", name.Identifier);
            o.In(() => Each(attribute.ArgumentList?.Arguments ?? [], argument =>
            {
                if (argument.NameEquals == null && argument.NameColon == null) Expression(argument.Expression);
                else Unknown(argument);
            }));
        }
    });

    void TypeParameters(TypeParameterListSyntax? parameters, SyntaxList<TypeParameterConstraintClauseSyntax> clauses) => Each(parameters?.Parameters ?? [], parameter =>
    {
        var clause = clauses.FirstOrDefault(clause => clause.Name.Identifier.ValueText == parameter.Identifier.ValueText);
        var constraint = clause?.Constraints switch
        {
            null => "None",
            [ClassOrStructConstraintSyntax { RawKind: (int)SyntaxKind.StructConstraint }] => "Struct",
            [ClassOrStructConstraintSyntax { RawKind: (int)SyntaxKind.ClassConstraint, QuestionToken.RawKind: 0 }] => "Class",
            _ => "C#",
        };
        Name($"type parameter {constraint}", parameter.Identifier);
    });

    static string AccessOf(SyntaxTokenList modifiers) =>
        Has(modifiers, SyntaxKind.PublicKeyword) ? "Public" : Has(modifiers, SyntaxKind.InternalKeyword) ? "Internal" : "Private";

    void Field(FieldDeclarationSyntax field)
    {
        var kind = Has(field.Modifiers, SyntaxKind.ConstKeyword) ? "Const"
            : !Has(field.Modifiers, SyntaxKind.StaticKeyword) ? "Instance"
            : Has(field.Modifiers, SyntaxKind.ReadOnlyKeyword) ? "StaticReadonly"
            : "Static";
        if (field.Declaration.Variables is not [{ ArgumentList: null } variable])
        {
            Unknown(field);
            return;
        }
        Name($"field {AccessOf(field.Modifiers)} {kind}", variable.Identifier);
        o.In(() =>
        {
            Doc(field);
            Attributes(field.AttributeLists);
            Type(field.Declaration.Type);
            if (variable.Initializer is { } initial) Expression(initial.Value);
            else o.Line(Has(field.Modifiers, SyntaxKind.RequiredKeyword) ? "required" : "C# nothing");
        });
    }

    void Method(MemberDeclarationSyntax member)
    {
        if (member is not BaseMethodDeclarationSyntax method)
        {
            Unknown(member);
            return;
        }
        var (name, result, kind) = method switch
        {
            MethodDeclarationSyntax { ExplicitInterfaceSpecifier: null } x => (x.Identifier, x.ReturnType,
                x.ParameterList.Parameters is [var first, ..] && Has(first.Modifiers, SyntaxKind.ThisKeyword) ? "Extension"
                : Has(x.Modifiers, SyntaxKind.StaticKeyword) ? "Static"
                : "Instance"),
            OperatorDeclarationSyntax x => (x.OperatorToken, x.ReturnType, "Operator"),
            _ => (default, null, "C#"),
        };
        if (result == null)
        {
            Unknown(member);
            return;
        }
        Name($"method {AccessOf(method.Modifiers)} {kind}", name);
        o.In(() =>
        {
            Doc(method);
            Attributes(method.AttributeLists);
            if (method is MethodDeclarationSyntax x) TypeParameters(x.TypeParameterList, x.ConstraintClauses);
            if (result is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword }) o.Line("void");
            else Type(result);
            Each(method.ParameterList.Parameters, Parameter);
            if (method.Body is { } block) Block(block);
            else if (method.ExpressionBody is { } arrow) Outcome(arrow.Expression);
            else o.Line("no body");
        });
    }

    void Parameter(ParameterSyntax parameter)
    {
        Name("parameter", parameter.Identifier);
        o.In(() =>
        {
            Attributes(parameter.AttributeLists);
            Type(parameter.Type!);
            if (parameter.Default is { } value) Expression(value.Value);
            if (parameter.Modifiers.Any(modifier => !modifier.IsKind(SyntaxKind.ThisKeyword))) Unknown(parameter);
        });
    }

    // ---- Statements

    void Block(BlockSyntax block)
    {
        o.Line("statements");
        o.In(() => Each(block.Statements, Statement));
    }

    void Statement(StatementSyntax statement) => Labeled(statement, statement, null);

    void Labeled(StatementSyntax statement, StatementSyntax whole, SyntaxToken? label)
    {
        void Loop(string word, Action inside) => Node(word, whole, () =>
        {
            if (label is { } name) Name("label", name);
            inside();
        });
        switch (statement)
        {
            case LabeledStatementSyntax x when label == null: Labeled(x.Statement, x, x.Identifier); break;
            case WhileStatementSyntax x:
                Loop("while", () =>
                {
                    Expression(x.Condition);
                    Statement(x.Statement);
                });
                break;
            case ForStatementSyntax { Declaration: { } declaration, Condition: { } condition, Incrementors: [var step] } x:
                Loop("for", () =>
                {
                    Local(declaration);
                    Expression(condition);
                    Action(step, step);
                    Statement(x.Statement);
                });
                break;
            case ForEachStatementSyntax { Type: IdentifierNameSyntax { Identifier.ValueText: "var" } } x when x.AwaitKeyword == default:
                Loop("foreach", () =>
                {
                    Name("name", x.Identifier);
                    Expression(x.Expression);
                    Statement(x.Statement);
                });
                break;
            case ForEachVariableStatementSyntax { Variable: DeclarationExpressionSyntax variables } x when x.AwaitKeyword == default:
                Loop("foreach", () =>
                {
                    Designations(variables);
                    Expression(x.Expression);
                    Statement(x.Statement);
                });
                break;
            case not null when label != null: Unknown(whole); break;
            case BlockSyntax x: Node("block", x, () => Block(x)); break;
            case LocalDeclarationStatementSyntax { Modifiers: [] } x when x.UsingKeyword == default: Node("local", x, () => Local(x.Declaration)); break;
            case ExpressionStatementSyntax x: Action(x.Expression, x); break;
            case IfStatementSyntax x:
                Node("if", x, () =>
                {
                    Expression(x.Condition);
                    Statement(x.Statement);
                    if (x.Else is { } other) Statement(other.Statement);
                });
                break;
            case SwitchStatementSyntax x when x.OpenParenToken != default || x.Expression is TupleExpressionSyntax:
                Node("switch", x, () =>
                {
                    Expression(x.Expression);
                    Each(x.Sections, Section);
                });
                break;
            case BreakStatementSyntax x: Node("break", x, () => Target(x)); break;
            case ContinueStatementSyntax x: Node("continue", x, () => Target(x)); break;
            case ReturnStatementSyntax x: Node("return", x, () => { if (x.Expression is { } value) Expression(value); }); break;
            case ThrowStatementSyntax { Expression: { } thrown } x: Node("stop", x, () => Throw(x.ThrowKeyword, thrown)); break;
            case not null: Unknown(statement); break;
        }
    }

    // The name behind break and continue. The compiler of the SDK has it as a child that its public types do not name yet.
    void Target(StatementSyntax jump) => Each(jump.ChildNodes(), child =>
    {
        if (child is IdentifierNameSyntax name) Name("label", name.Identifier);
        else Unknown(child);
    });

    void Local(VariableDeclarationSyntax declaration)
    {
        if (declaration.Variables is not [{ Initializer: { } initial, ArgumentList: null } variable])
        {
            Unknown(declaration);
            return;
        }
        Name("name", variable.Identifier);
        if (declaration.Type is IdentifierNameSyntax { Identifier.ValueText: "var" }) o.Line("var");
        else Type(declaration.Type);
        Expression(initial.Value);
    }

    void Designations(DeclarationExpressionSyntax declaration)
    {
        if (declaration is not { Type: IdentifierNameSyntax { Identifier.ValueText: "var" }, Designation: ParenthesizedVariableDesignationSyntax all })
        {
            Unknown(declaration);
            return;
        }
        Each(all.Variables, variable =>
        {
            if (variable is SingleVariableDesignationSyntax single) Name("name", single.Identifier);
            else if (variable is DiscardDesignationSyntax discard) Name("name", discard.UnderscoreToken);
            else Unknown(variable);
        });
    }

    // What stands alone as a statement, or as the step of a for. `whole` has the ; in it.
    void Action(ExpressionSyntax expression, SyntaxNode whole)
    {
        switch (expression)
        {
            case AssignmentExpressionSyntax { Left: DeclarationExpressionSyntax variables } x:
                Node("deconstruct", whole, () =>
                {
                    Designations(variables);
                    Expression(x.Right);
                });
                break;
            case AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" }, RawKind: (int)SyntaxKind.SimpleAssignmentExpression } x:
                Node("discard", whole, () => Expression(x.Right));
                break;
            case AssignmentExpressionSyntax x:
                Node($"assign {CompoundOf(x.Kind())}", whole, () =>
                {
                    Expression(x.Left);
                    Expression(x.Right);
                });
                break;
            case PostfixUnaryExpressionSyntax x when x.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression:
                Node(x.IsKind(SyntaxKind.PostIncrementExpression) ? "assign Add" : "assign Subtract", whole, () =>
                {
                    Expression(x.Operand);
                    o.Line("number int 1", At(x.OperatorToken.Span));
                });
                break;
            case InvocationExpressionSyntax x: Node("evaluate", whole, () => Expression(x)); break;
            default: Unknown(expression); break;
        }
    }

    static string CompoundOf(SyntaxKind kind) => kind switch
    {
        SyntaxKind.SimpleAssignmentExpression => "",
        SyntaxKind.AddAssignmentExpression => "Add",
        SyntaxKind.SubtractAssignmentExpression => "Subtract",
        SyntaxKind.MultiplyAssignmentExpression => "Multiply",
        SyntaxKind.DivideAssignmentExpression => "Divide",
        SyntaxKind.ModuloAssignmentExpression => "Remainder",
        SyntaxKind.AndAssignmentExpression => "And",
        SyntaxKind.OrAssignmentExpression => "Or",
        SyntaxKind.ExclusiveOrAssignmentExpression => "Xor",
        SyntaxKind.LeftShiftAssignmentExpression => "ShiftLeft",
        SyntaxKind.RightShiftAssignmentExpression => "ShiftRight",
        SyntaxKind.UnsignedRightShiftAssignmentExpression => "ShiftRightUnsigned",
        _ => $"C# {kind}",
    };

    void Section(SwitchSectionSyntax section)
    {
        if (section.Labels is not [var label])
        {
            Unknown(section);
            return;
        }
        switch (label)
        {
            case CaseSwitchLabelSyntax x: Node("pattern", x.Value, () => Constant(x.Value)); break;
            case CasePatternSwitchLabelSyntax { WhenClause: null } x: Pattern(x.Pattern); break;
            case DefaultSwitchLabelSyntax x:
                o.Line("pattern", At(x.Keyword.Span));
                o.In(() => o.Line("any", At(x.Keyword.Span)));
                break;
            default: Unknown(label); break;
        }
        o.In(() => Each(section.Statements, Statement));
    }

    // ---- Expressions

    void Outcome(ExpressionSyntax expression)
    {
        if (expression is ThrowExpressionSyntax x) Throw(x.ThrowKeyword, x.Expression);
        else Expression(expression);
    }

    void Throw(SyntaxToken word, ExpressionSyntax thrown)
    {
        if (thrown is not ObjectCreationExpressionSyntax
            {
                Type: IdentifierNameSyntax { Identifier.ValueText: "Exception" },
                ArgumentList.Arguments: [{ NameColon: null, RefKindKeyword.RawKind: 0 } text],
                Initializer: null,
            })
        {
            Unknown(thrown);
            return;
        }
        o.Line("throw", new Span(At(word.Span).Start, At(thrown.Span).End));
        o.In(() => Expression(text.Expression));
    }

    void Expression(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax x: Expression(x.Expression); break;
            case LiteralExpressionSyntax x: Line(LiteralOf(x), x); break;
            case InterpolatedStringExpressionSyntax x when x.StringStartToken.IsKind(SyntaxKind.InterpolatedStringStartToken):
                Node("interpolation", x, () => Each(x.Contents, Piece));
                break;
            case PredefinedTypeSyntax x: Line($"name {x.Keyword.ValueText}", x); break;
            case IdentifierNameSyntax x: Line($"name {x.Identifier.ValueText}", x); break;
            case GenericNameSyntax x: Node($"name {x.Identifier.ValueText}", x, () => Each(x.TypeArgumentList.Arguments, Type)); break;
            case ThisExpressionSyntax x: Line("this", x); break;
            case MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } x:
                Node("member", x, () =>
                {
                    Expression(x.Expression);
                    Name("name", x.Name.Identifier);
                    if (x.Name is GenericNameSyntax generic) Each(generic.TypeArgumentList.Arguments, Type);
                });
                break;
            case ElementAccessExpressionSyntax x:
                Node("index", x, () =>
                {
                    Expression(x.Expression);
                    Each(x.ArgumentList.Arguments, argument =>
                    {
                        if (argument.NameColon == null && argument.RefKindKeyword == default) Expression(argument.Expression);
                        else Unknown(argument);
                    });
                });
                break;
            case InvocationExpressionSyntax x:
                Node("call", x, () =>
                {
                    Expression(x.Expression);
                    Each(x.ArgumentList.Arguments, Argument);
                });
                break;
            case ObjectCreationExpressionSyntax { ArgumentList: { } arguments, Initializer: null } x:
                Node("new value", x, () =>
                {
                    Type(x.Type);
                    Each(arguments.Arguments, Argument);
                });
                break;
            case ObjectCreationExpressionSyntax { ArgumentList: null, Initializer: { } settings } x:
                Node("new object", x, () =>
                {
                    Type(x.Type);
                    Each(settings.Expressions, Setting);
                });
                break;
            case WithExpressionSyntax x:
                Node("with", x, () =>
                {
                    Expression(x.Expression);
                    Each(x.Initializer.Expressions, Setting);
                });
                break;
            case CollectionExpressionSyntax x: Node("list", x, () => Each(x.Elements, Item)); break;
            case TupleExpressionSyntax x:
                Node("tuple", x, () => Each(x.Arguments, argument =>
                {
                    if (argument.NameColon == null) Expression(argument.Expression);
                    else Unknown(argument);
                }));
                break;
            case PrefixUnaryExpressionSyntax x when UnaryOf(x.Kind()) is { } sign: Node(sign, x, () => Expression(x.Operand)); break;
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.IsExpression, Right: TypeSyntax type } x:
                Node("is", x, () =>
                {
                    Expression(x.Left);
                    Type(type);
                });
                break;
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } x:
                Node("coalesce", x, () =>
                {
                    Expression(x.Left);
                    Outcome(x.Right);
                });
                break;
            case BinaryExpressionSyntax x when BinaryOf(x.Kind()) is { } sign:
                Node(sign, x, () =>
                {
                    Expression(x.Left);
                    Expression(x.Right);
                });
                break;
            case ConditionalExpressionSyntax x:
                Node("conditional", x, () =>
                {
                    Expression(x.Condition);
                    Outcome(x.WhenTrue);
                    Outcome(x.WhenFalse);
                });
                break;
            case SwitchExpressionSyntax x:
                Node("switch", x, () =>
                {
                    Expression(x.GoverningExpression);
                    Each(x.Arms, arm =>
                    {
                        if (arm.WhenClause != null) Unknown(arm);
                        Pattern(arm.Pattern);
                        o.In(() => Outcome(arm.Expression));
                    });
                });
                break;
            case IsPatternExpressionSyntax x:
                var isNot = x.Pattern is UnaryPatternSyntax;
                Node(isNot ? "is not" : "is", x, () =>
                {
                    Expression(x.Expression);
                    Alternatives(x.Pattern is UnaryPatternSyntax not ? not.Pattern : x.Pattern);
                });
                break;
            case CastExpressionSyntax x:
                Node("cast", x, () =>
                {
                    Type(x.Type);
                    Expression(x.Expression);
                });
                break;
            default: Unknown(expression); break;
        }
    }

    static string LiteralOf(LiteralExpressionSyntax x)
    {
        // The compiler gives the number behind a minus a type of its own, which becomes int or long only together with the minus.
        var isNegative = x.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression };
        return x.Token.Value switch
        {
            null => "null",
            true => "true",
            false => "false",
            int n => $"number int {n}",
            long n => $"number long {n}",
            uint n when isNegative && n == 2147483648 => $"number int {n}",
            ulong n when isNegative && n == 9223372036854775808 => $"number long {n}",
            float n => $"number float {n:R}",
            double n => $"number double {n:R}",
            char c => $"character {(int)c}",
            string s when !x.Token.IsKind(SyntaxKind.Utf8StringLiteralToken) => $"string {Outline.Quote(s)}",
            var other => $"C# {other} {other.GetType().Name}",
        };
    }

    static string? UnaryOf(SyntaxKind kind) => kind switch
    {
        SyntaxKind.UnaryMinusExpression => "Minus",
        SyntaxKind.LogicalNotExpression => "Not",
        SyntaxKind.BitwiseNotExpression => "Complement",
        _ => null,
    };

    static string? BinaryOf(SyntaxKind kind) => kind switch
    {
        SyntaxKind.AddExpression => "Add",
        SyntaxKind.SubtractExpression => "Subtract",
        SyntaxKind.MultiplyExpression => "Multiply",
        SyntaxKind.DivideExpression => "Divide",
        SyntaxKind.ModuloExpression => "Remainder",
        SyntaxKind.BitwiseAndExpression => "And",
        SyntaxKind.BitwiseOrExpression => "Or",
        SyntaxKind.ExclusiveOrExpression => "Xor",
        SyntaxKind.LeftShiftExpression => "ShiftLeft",
        SyntaxKind.RightShiftExpression => "ShiftRight",
        SyntaxKind.UnsignedRightShiftExpression => "ShiftRightUnsigned",
        SyntaxKind.EqualsExpression => "Equal",
        SyntaxKind.NotEqualsExpression => "Unequal",
        SyntaxKind.LessThanExpression => "Less",
        SyntaxKind.LessThanOrEqualExpression => "LessOrEqual",
        SyntaxKind.GreaterThanExpression => "Greater",
        SyntaxKind.GreaterThanOrEqualExpression => "GreaterOrEqual",
        SyntaxKind.LogicalAndExpression => "AndAlso",
        SyntaxKind.LogicalOrExpression => "OrElse",
        _ => null,
    };

    void Piece(InterpolatedStringContentSyntax piece)
    {
        switch (piece)
        {
            // The compiler takes {{ for { only after it has the tree.
            case InterpolatedStringTextSyntax x: o.Line($"text {Outline.Quote(x.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}"))}"); break;
            case InterpolationSyntax { AlignmentClause: null } x:
                o.Line(x.FormatClause is { } format ? $"hole {FormatOf(format.FormatStringToken.ValueText)}" : "hole");
                o.In(() => Expression(x.Expression));
                break;
            default: Unknown(piece); break;
        }
    }

    static string FormatOf(string format) => format switch
    {
        ['F', .. var digits] when int.TryParse(digits, out var n) => $"Fixed {n}",
        ['D', .. var digits] when int.TryParse(digits, out var n) => $"Decimal {n}",
        ['X', .. var digits] when int.TryParse(digits, out var n) => $"Hex {n}",
        _ => $"C# {format}",
    };

    void Argument(ArgumentSyntax argument)
    {
        if (argument.RefKindKeyword != default) Unknown(argument);
        if (argument.NameColon is { } name) Name("argument", name.Name.Identifier);
        else o.Line("argument");
        o.In(() =>
        {
            if (argument.Expression is LambdaExpressionSyntax { ExpressionBody: { } body, Modifiers: [] } lambda)
                Node("lambda", lambda, () =>
                {
                    if (lambda is SimpleLambdaExpressionSyntax { Parameter: var one }) Name("parameter", one.Identifier);
                    if (lambda is ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: var all })
                        Each(all, parameter =>
                        {
                            if (parameter.Type != null || parameter.Default != null) Unknown(parameter);
                            else Name("parameter", parameter.Identifier);
                        });
                    Expression(body);
                });
            else Expression(argument.Expression);
        });
    }

    void Setting(ExpressionSyntax setting)
    {
        if (setting is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: IdentifierNameSyntax name } x)
        {
            Name("set", name.Identifier);
            o.In(() => Expression(x.Right));
        }
        else Unknown(setting);
    }

    void Item(CollectionElementSyntax item)
    {
        switch (item)
        {
            case ExpressionElementSyntax x: Expression(x.Expression); break;
            case SpreadElementSyntax x:
                o.Line("spread");
                Expression(x.Expression);
                break;
            default: Unknown(item); break;
        }
    }

    // ---- Patterns

    void Pattern(PatternSyntax pattern) => Node("pattern", pattern, () => Alternatives(pattern));

    void Alternatives(PatternSyntax pattern)
    {
        switch (pattern)
        {
            case BinaryPatternSyntax x when x.IsKind(SyntaxKind.OrPattern):
                Alternatives(x.Left);
                Alternatives(x.Right);
                break;
            case ConstantPatternSyntax x: Constant(x.Expression); break;
            case TypePatternSyntax x: Type(x.Type); break;
            case DeclarationPatternSyntax { Designation: SingleVariableDesignationSyntax name } x:
                Type(x.Type);
                Name("gets", name.Identifier);
                break;
            case RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause.Subpatterns: [], Designation: SingleVariableDesignationSyntax name }:
                Name("something", name.Identifier);
                break;
            case RecursivePatternSyntax { Type: null, PositionalPatternClause: { } parts, PropertyPatternClause: null, Designation: null } x:
                Node("parts", x, () => Each(parts.Subpatterns, part =>
                {
                    if (part.ExpressionColon == null) Pattern(part.Pattern);
                    else Unknown(part);
                }));
                break;
            case DiscardPatternSyntax x: Line("any", x); break;
            case VarPatternSyntax { Designation: SingleVariableDesignationSyntax name } x:
                Line("any", x);
                Name("gets", name.Identifier);
                break;
            default: Unknown(pattern); break;
        }
    }

    // A bare word can be a case of a union or a constant; which one is meant, neither of the two parsers knows.
    void Constant(ExpressionSyntax value)
    {
        if (value is TypeSyntax type) Type(type);
        else Expression(value);
    }
}
