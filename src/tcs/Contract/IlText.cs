using Shapes;

namespace Il;

// Functions of the IL as text, one line for each statement: for people who want to see what Bind made of a line, for its tests, and for the
// reload, which compares the text of initial values. It names things and shows no numbers of the program, because those change with every edit.
class IlText
{
    public required Program Program;
    public required Function Function;
    List<string> lines = [];

    public static List<string> Lines(Program program, Function function)
    {
        var show = new IlText { Program = program, Function = function };
        List<string> parameters = [];
        for (var i = 0; i < function.ParameterCount; i++) parameters.Add($"{show.NameOf(function.Locals[i].Type)} {show.Local(i)}");
        show.lines.Add($"{show.NameOf(function.Result)} {function.Name}({parameters.Join(", ")})");
        show.All(function.Body, "    ");
        return show.lines;
    }

    // What the initial value of a static says.
    public static string Initial(Program program, int number)
    {
        var function = program.Functions[program.Statics[number].Initial];
        if (function.Body.Count == 1 && function.Body[0].Form is Return only) return new IlText { Program = program, Function = function }.Text(only.Value);
        return Lines(program, function).Skip(1).Join("\n");
    }

    string NameOf(TypeId type) => Program.Types[type.Number].Name;
    Shape ShapeOf(TypeId type) => Program.Types[type.Number].Shape;

    // The writer's name, or a number where the writer gave none or used the name twice.
    string Local(int number)
    {
        var name = Function.Locals[number].Name;
        if (name == "") return $"t{number}";
        return Function.Locals.Take(number).Any(other => other.Name == name) ? $"{name}{number}" : name;
    }

    // ---- Statements

    void All(List<Statement> statements, string margin)
    {
        foreach (var statement in statements) One(statement.Form, margin);
    }

    void Line(string margin, string text)
    {
        lines.Add($"{margin}{text}");
    }

    void One(StatementForm form, string margin)
    {
        var inside = $"{margin}    ";
        switch (form)
        {
            case StoreLocal x: Line(margin, $"{Local(x.Local)} = {Text(x.Value)}"); break;
            case StoreStatic x: Line(margin, $"{Program.Statics[x.Static].Name} = {Text(x.Value)}"); break;
            case StoreField x: Line(margin, $"{Text(x.Object)}.{Field(Types.Of(x.Object), x.Field)} = {Text(x.Value)}"); break;
            case StoreItem x: Line(margin, $"{Text(x.List)}[{Text(x.At)}] = {Text(x.Value)}"); break;
            case AddItem x: Line(margin, $"{Text(x.List)} add {Text(x.Value)}"); break;
            case AddItems x: Line(margin, $"{Text(x.List)} add all {Text(x.From)}"); break;
            case InsertItem x: Line(margin, $"{Text(x.List)} insert at {Text(x.At)} {Text(x.Value)}"); break;
            case RemoveItem x: Line(margin, $"{Text(x.List)} remove at {Text(x.At)}"); break;
            case ClearList x: Line(margin, $"{Text(x.List)} clear"); break;
            case Evaluate x: Line(margin, Text(x.Value)); break;
            case If x:
                Line(margin, $"if {Text(x.Condition)}");
                All(x.Then, inside);
                if (x.Else.Count > 0) Line(margin, "else");
                All(x.Else, inside);
                break;
            case Switch x:
                Line(margin, $"switch {Text(x.On)}");
                foreach (var arm in x.Arms)
                {
                    Line(margin, $"case {arm.Numbers.Select(number => Case(Types.Of(x.On), number)).Join(" or ")}");
                    All(arm.Body, inside);
                }
                if (x.Else is not { } rest) break;
                Line(margin, "else");
                All(rest, inside);
                break;
            case Loop x:
                Line(margin, $"loop {x.Number}");
                All(x.Body, inside);
                if (x.Step.Count > 0) Line(margin, "step");
                All(x.Step, inside);
                break;
            case Break x: Line(margin, $"break {x.Loop}"); break;
            case Continue x: Line(margin, $"continue {x.Loop}"); break;
            case Return x: Line(margin, $"return {Text(x.Value)}"); break;
            case Stop x: Line(margin, $"stop {Text(x.Text)}"); break;
        }
    }

    // ---- Expressions

    string Text(Expression e) => e switch
    {
        IntLiteral x => $"{x.Value}",
        LongLiteral x => $"{x.Value}L",
        FloatLiteral x => $"{x.Value}f",
        DoubleLiteral x => $"{x.Value}d",
        BoolLiteral x => x.Value ? "true" : "false",
        StringLiteral x => $"\"{x.Value}\"",
        EnumLiteral x => Case(x.Type, x.Number),
        LoadLocal x => Local(x.Local),
        LoadStatic x => Program.Statics[x.Static].Name,
        LoadField x => $"{Text(x.Object)}.{Field(Types.Of(x.Object), x.Field)}",
        LoadPart x => $"{Text(x.Value)}.{Field(Types.Of(x.Value), x.Part)}",
        LoadItem x => $"{Text(x.List)}[{Text(x.At)}]",
        LoadCount x => $"{Text(x.List)}.Count",
        LoadCase x => $"({Text(x.Union)} as {NameOf(x.Type)})",
        Arithmetic x => $"({Text(x.Left)} {Sign(x.Operator)} {x.Number} {Text(x.Right)})",
        Negate x => $"(- {x.Number} {Text(x.Of)})",
        Convert x => $"({x.From} to {x.To} {Text(x.Of)})",
        Compare x => $"({Text(x.Left)} {x.Relation} {x.Number} {Text(x.Right)})",
        Equal x => $"({Text(x.Left)} == {Text(x.Right)})",
        Not x => $"(not {Text(x.Of)})",
        And x => $"({Text(x.Left)} and {Text(x.Right)})",
        Or x => $"({Text(x.Left)} or {Text(x.Right)})",
        Conditional x => $"({Text(x.Condition)} ? {Text(x.Then)} : {Text(x.Else)})",
        NewValue x => $"new {NameOf(x.Type)}({Texts(x.Parts)})",
        NewCase x => $"new {NameOf(x.Type)}({Case(x.Type, x.Case)} {Text(x.Of)})",
        NewObject x => $"new {NameOf(x.Type)} {{{x.Fields.Select(field => $" {Field(x.Type, field.Field)} = {Text(field.Value)}").Join(",")} }}",
        NewList x => $"new {NameOf(x.Type)} [{Texts(x.Items)}]",
        NewFilled x => $"new {NameOf(x.Type)} [{Text(x.Item)} times {Text(x.Count)}]",
        NewString x => $"string({Texts(x.Pieces)})",
        NewFunc x => $"{Program.Functions[x.Function].Name} keeping ({Texts(x.Keeps)})",
        IsCase x => $"({Text(x.Union)} is {Case(Types.Of(x.Union), x.Case)})",
        EnumNumber x => $"(number of {Text(x.Of)})",
        AsInterface x => $"({Text(x.Object)} as {NameOf(x.Type)})",
        Call x => $"{Program.Functions[x.Function].Name}({Texts(x.Arguments)})",
        CallExternal x => $"{Program.Externals[x.External].Name}({Texts(x.Arguments)})",
        CallInterface x => $"{Text(x.Object)}.{x.Method}({Texts(x.Arguments)})",
        CallFunc x => $"{Text(x.Func)}({Texts(x.Arguments)})",
        Sequence x => TextOf(x),
    };

    string Texts(List<Expression> all) => all.Select(e => Text(e)).Join(", ");

    static string Sign(ArithmeticOperator by) => by switch
    {
        ArithmeticOperator.Add => "+",
        ArithmeticOperator.Subtract => "-",
        ArithmeticOperator.Multiply => "*",
        ArithmeticOperator.Divide => "/",
        ArithmeticOperator.Remainder => "%",
        ArithmeticOperator.And => "&",
        ArithmeticOperator.Or => "|",
        ArithmeticOperator.Xor => "^",
        ArithmeticOperator.ShiftLeft => "<<",
        ArithmeticOperator.ShiftRight => ">>",
        ArithmeticOperator.ShiftRightUnsigned => ">>>",
    };

    // The statements in front of a value stand in one line with it.
    string TextOf(Sequence sequence)
    {
        var inside = new IlText { Program = Program, Function = Function };
        inside.All(sequence.First, "");
        return $"{{ {inside.lines.Join("; ")}; {Text(sequence.Then)} }}";
    }

    string Case(TypeId type, int number) => ShapeOf(type) switch
    {
        UnionShape x => NameOf(x.Cases[number].Type),
        MaybeShape x => number == 0 ? "null" : NameOf(x.Of),
        EnumShape x => x.Names.FirstOrNull(name => name.Number == number) is { } found ? $"{NameOf(type)}.{found.Name}" : $"{number}",
        _ => $"{number}",
    };

    string Field(TypeId type, int number) => ShapeOf(type) switch
    {
        ValueShape x => x.Parts[number].Name,
        ClassShape x => x.Fields[number].Name,
        _ => $"{number}",
    };
}
