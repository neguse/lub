using System.Globalization;
using System.Numerics;
using Common;
using Syntax;

namespace TcsTests;

// The outline of a tree of tcs.
sealed class TcsOutline
{
    readonly Outline o = new();

    public static string Of(FileSyntax file)
    {
        var outline = new TcsOutline();
        outline.File(file);
        return outline.o.ToString();
    }

    void Line(string label, Place at) => o.Line(label, new Span(at.Start, at.End));
    void Name(string role, Name name) => Line($"{role} {name.Text}", name.At);
    void Node(string label, Place at, Action inside)
    {
        Line(label, at);
        o.In(inside);
    }

    static void Each<T>(TinySystem.List<T> items, Action<T> show)
    {
        foreach (var item in items) show(item);
    }

    void File(FileSyntax file)
    {
        // In a library file the usings stand behind the namespace.
        bool IsBehind(Name name) => file.Namespace is { } space && name.At.Start > space.At.Start;
        Each(file.Usings, name => { if (!IsBehind(name)) Name("using", name); });
        if (file.Namespace is { } own) Name("namespace", own);
        Each(file.Usings, name => { if (IsBehind(name)) Name("using", name); });
        Each(file.Types, Declaration);
    }

    // ---- Types

    void Type(TypeSyntax type)
    {
        switch (type.Form)
        {
            case NamedType x: Node($"type {x.Name}", type.At, () => Each(x.Arguments, Type)); break;
            case MaybeType x: Node("maybe", type.At, () => Type(x.Of)); break;
            case TupleType x:
                Node("tuple type", type.At, () => Each(x.Elements, element =>
                {
                    Name("element", element.Name);
                    Type(element.Type);
                }));
                break;
        }
    }

    // ---- Declarations

    void Declaration(Declaration declaration)
    {
        switch (declaration)
        {
            case ClassDeclaration x:
                Heading(x.IsPart ? "static partial class" : x.IsStatic ? "static class" : "class", x.Heading, () => Each(x.Interfaces, Type), x.Fields, x.Methods);
                break;
            case ValueDeclaration x: Heading("record struct", x.Heading, () => Each(x.Parts, Parameter), x.Fields, x.Methods); break;
            case UnionDeclaration x: Heading("union", x.Heading, () => Each(x.Cases, Type), x.Fields, x.Methods); break;
            case EnumDeclaration x:
                Heading("enum", x.Heading, () => Each(x.Members, member => Node($"member {member.Name.Text}", member.Name.At, () =>
                {
                    Doc(member.Doc);
                    if (member.Number is not { } number) return;
                    var digits = new ExpressionSyntax(number.At with { Start = number.At.End - number.Text.Length }, new NumberSyntax(number.Text));
                    Expression(number.IsNegative ? new ExpressionSyntax(number.At, new UnarySyntax(UnaryOperator.Minus, digits)) : digits);
                })), [], []);
                break;
            case InterfaceDeclaration x:
                Heading("interface", x.Heading, () => Each(x.Methods, method => Method("Private Instance", method, new NoBody())), [], []);
                break;
        }
    }

    void Heading(string kind, Heading heading, Action inside, TinySystem.List<FieldDeclaration> fields, TinySystem.List<MethodDeclaration> methods)
    {
        Node(heading.IsInternal ? $"internal {kind} {heading.Name.Text}" : $"{kind} {heading.Name.Text}", heading.Name.At, () =>
        {
            Doc(heading.Doc);
            ForInitial(heading.IsForInitial);
            TypeParameters(heading.Parameters);
            inside();
            Each(fields, Field);
            Each(methods, method => Method($"{method.Access} {method.Kind}", method.Signature, method.Body));
        });
    }

    void Doc(string doc)
    {
        if (doc != "") o.Line($"doc {Outline.Quote(doc)}");
    }

    void ForInitial(bool isForInitial)
    {
        if (isForInitial) o.Line("for initial values");
    }

    void TypeParameters(TinySystem.List<TypeParameter> parameters) =>
        Each(parameters, parameter => Name($"type parameter {parameter.Constraint}", parameter.Name));

    void Field(FieldDeclaration field) => Node($"field {field.Access} {field.Kind} {field.Name.Text}", field.Name.At, () =>
    {
        Doc(field.Doc);
        Type(field.Type);
        if (field.Initial is { } initial) Expression(initial);
        else o.Line("required");
    });

    void Method(string words, Signature signature, Body body) => Node($"method {words} {signature.Name.Text}", signature.Name.At, () =>
    {
        Doc(signature.Doc);
        ForInitial(signature.IsForInitial);
        TypeParameters(signature.TypeParameters);
        if (signature.Result is { } result) Type(result);
        else o.Line("void");
        Each(signature.Parameters, Parameter);
        switch (body)
        {
            case BlockSyntax block: Block(block); break;
            case ArrowBody arrow: Outcome(arrow.Value); break;
            case NoBody: o.Line("no body"); break;
        }
    });

    void Parameter(ParameterSyntax parameter) => Node($"parameter {parameter.Name.Text}", parameter.Name.At, () =>
    {
        Type(parameter.Type);
        if (parameter.Default is { } value) Expression(value);
    });

    // ---- Statements

    void Block(BlockSyntax block)
    {
        o.Line("statements");
        o.In(() => Each(block.Statements, Statement));
    }

    void Statement(StatementSyntax statement) => Node(LabelOf(statement.Form), statement.At, () =>
    {
        switch (statement.Form)
        {
            case BlockSyntax x: Block(x); break;
            case LocalSyntax x: Local(x); break;
            case DeconstructSyntax x:
                Each(x.Names, name => Name("name", name));
                Expression(x.Value);
                break;
            case AssignSyntax x:
                Expression(x.Target);
                Expression(x.Value);
                break;
            case StepSyntax x: Expression(x.Target); break;
            case CallSyntax x: Expression(x.Call); break;
            case DiscardSyntax x: Expression(x.Value); break;
            case IfSyntax x:
                Expression(x.Condition);
                Statement(x.Then);
                if (x.Else is { } other) Statement(other);
                break;
            case SwitchSyntax x:
                Expression(x.On);
                Each(x.Sections, section =>
                {
                    Pattern(section.Pattern);
                    o.In(() => Each(section.Statements, Statement));
                });
                break;
            case WhileSyntax x:
                Label(x.Label);
                Expression(x.Condition);
                Statement(x.Body);
                break;
            case ForSyntax x:
                Label(x.Label);
                Local(x.Counter);
                Expression(x.Condition);
                Statement(x.Step);
                Statement(x.Body);
                break;
            case ForeachSyntax x:
                Label(x.Label);
                Each(x.Names, name => Name("name", name));
                Expression(x.List);
                Statement(x.Body);
                break;
            case BreakSyntax x: Label(x.Label); break;
            case ContinueSyntax x: Label(x.Label); break;
            case ReturnSyntax x:
                if (x.Value is { } value) Expression(value);
                break;
            case ThrowSyntax x: Throw(x); break;
        }
    });

    static string LabelOf(StatementForm form) => form switch
    {
        BlockSyntax => "block",
        LocalSyntax => "local",
        DeconstructSyntax => "deconstruct",
        AssignSyntax x => $"assign {x.Operator}",
        StepSyntax x => $"step {x.Operator}",
        CallSyntax => "evaluate",
        DiscardSyntax => "discard",
        IfSyntax => "if",
        SwitchSyntax => "switch",
        WhileSyntax => "while",
        ForSyntax => "for",
        ForeachSyntax => "foreach",
        BreakSyntax => "break",
        ContinueSyntax => "continue",
        ReturnSyntax => "return",
        ThrowSyntax => "stop",
    };

    void Label(Name? label)
    {
        if (label is { } name) Name("label", name);
    }

    void Local(LocalSyntax local)
    {
        Name("name", local.Name);
        if (local.Type is { } type) Type(type);
        else o.Line("var");
        Expression(local.Value);
    }

    void Throw(ThrowSyntax x) => Node("throw", x.At, () => Expression(x.Text));

    // ---- Expressions

    void Outcome(Outcome outcome)
    {
        switch (outcome)
        {
            case ExpressionSyntax x: Expression(x); break;
            case ThrowSyntax x: Throw(x); break;
        }
    }

    void Expression(ExpressionSyntax expression) => Node(LabelOf(expression.Form), expression.At, () =>
    {
        switch (expression.Form)
        {
            case NumberSyntax or CharacterSyntax or StringSyntax or BoolSyntax or NullSyntax or ThisSyntax: break;
            case InterpolationSyntax x: Each(x.Pieces, Piece); break;
            case NameSyntax x: Each(x.TypeArguments, Type); break;
            case MemberSyntax x:
                Expression(x.Of);
                Name("name", x.Name);
                Each(x.TypeArguments, Type);
                break;
            case IndexSyntax x:
                Expression(x.Of);
                Each(x.At, Expression);
                break;
            case InvocationSyntax x:
                Expression(x.Method);
                Each(x.Arguments, Argument);
                break;
            case NewValueSyntax x:
                Type(x.Type);
                Each(x.Arguments, Argument);
                break;
            case NewObjectSyntax x:
                Type(x.Type);
                Each(x.Settings, Setting);
                break;
            case WithSyntax x:
                Expression(x.Of);
                Each(x.Settings, Setting);
                break;
            case ListSyntax x:
                Each(x.Items, item =>
                {
                    if (item.IsSpread) o.Line("spread");
                    Expression(item.Value);
                });
                break;
            case TupleSyntax x: Each(x.Elements, Expression); break;
            case UnarySyntax x: Expression(x.Of); break;
            case BinarySyntax x:
                Expression(x.Left);
                Expression(x.Right);
                break;
            case CoalesceSyntax x:
                Expression(x.Of);
                Outcome(x.Else);
                break;
            case ConditionalSyntax x:
                Expression(x.Condition);
                Outcome(x.Then);
                Outcome(x.Else);
                break;
            case SwitchExpressionSyntax x:
                Expression(x.On);
                Each(x.Arms, arm =>
                {
                    Pattern(arm.Pattern);
                    o.In(() => Outcome(arm.Value));
                });
                break;
            case IsSyntax x:
                Expression(x.Of);
                Question(x.Question);
                break;
            case CastSyntax x:
                Type(x.Type);
                Expression(x.Of);
                break;
        }
    });

    static string LabelOf(ExpressionForm form) => form switch
    {
        NumberSyntax x => $"number {ValueOf(x.Text)}",
        CharacterSyntax x => $"character {x.Code}",
        StringSyntax x => $"string {Outline.Quote(x.Text)}",
        BoolSyntax x => x.Value ? "true" : "false",
        NullSyntax => "null",
        InterpolationSyntax => "interpolation",
        NameSyntax x => $"name {x.Name}",
        ThisSyntax => "this",
        MemberSyntax => "member",
        IndexSyntax => "index",
        InvocationSyntax => "call",
        NewValueSyntax => "new value",
        NewObjectSyntax => "new object",
        WithSyntax => "with",
        ListSyntax => "list",
        TupleSyntax => "tuple",
        UnarySyntax x => $"{x.Operator}",
        BinarySyntax x => $"{x.Operator}",
        CoalesceSyntax => "coalesce",
        ConditionalSyntax => "conditional",
        SwitchExpressionSyntax => "switch",
        IsSyntax x => x.IsNot ? "is not" : "is",
        CastSyntax => "cast",
    };

    // What the text of a number means, worked out here a second time.
    static string ValueOf(string written)
    {
        var text = written.Replace("_", "");
        if (text.StartsWith("0x"))
        {
            var digits = BigInteger.Parse($"0{text[2..].TrimEnd('L')}", NumberStyles.HexNumber);
            return text.EndsWith('L') ? $"long {digits}" : $"int {digits}";
        }
        if (text.EndsWith('f')) return $"float {float.Parse(text[..^1], CultureInfo.InvariantCulture):R}";
        if (text.EndsWith('L')) return $"long {BigInteger.Parse(text[..^1])}";
        if (text.Contains('.') || text.Contains('e')) return $"double {double.Parse(text, CultureInfo.InvariantCulture):R}";
        return text == "" ? "nothing" : $"int {BigInteger.Parse(text)}";
    }

    void Piece(Piece piece)
    {
        switch (piece)
        {
            case string text: o.Line($"text {Outline.Quote(text)}"); break;
            case Hole hole:
                o.Line(hole.Format == Format.None ? "hole" : $"hole {hole.Format} {hole.Digits}");
                o.In(() => Expression(hole.Value));
                break;
        }
    }

    void Argument(ArgumentSyntax argument)
    {
        if (argument.Name is { } name) Name("argument", name);
        else o.Line("argument");
        o.In(() =>
        {
            switch (argument.Value)
            {
                case ExpressionSyntax x: Expression(x); break;
                case LambdaSyntax x:
                    Node("lambda", x.At, () =>
                    {
                        Each(x.Parameters, parameter => Name("parameter", parameter));
                        Expression(x.Value);
                    });
                    break;
            }
        });
    }

    void Setting(Setting setting) => Node($"set {setting.Name.Text}", setting.Name.At, () => Expression(setting.Value));

    // ---- Patterns. Those that `or` joins stand below one another; how they are nested means nothing.

    void Pattern(PatternSyntax pattern) => Node("pattern", pattern.At, () => Alternatives(pattern));

    void Alternatives(PatternSyntax pattern)
    {
        switch (pattern.Form)
        {
            case Question x: Question(x); break;
            case ConstantPattern x: Expression(x.Value); break;
            case OrPattern x:
                Alternatives(x.Left);
                Alternatives(x.Right);
                break;
            case AnyPattern x:
                Line("any", pattern.At);
                if (x.Gets is { } name) Name("gets", name);
                break;
            case TuplePattern x: Node("parts", pattern.At, () => Each(x.Elements, Pattern)); break;
        }
    }

    void Question(Question question)
    {
        switch (question)
        {
            case CasePattern x:
                Each(x.Cases, Type);
                if (x.Gets is { } name) Name("gets", name);
                break;
            case SomePattern x: Name("something", x.Gets); break;
        }
    }
}
