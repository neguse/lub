using Common;
using Il;
using Layers;
using Shapes;

namespace TcsTests;

// What Sound says to IL that Bind does not write. Each stands as the body of Main in the program, and the words beside it stand in what Sound says.
// To those without words it says nothing.
static class Unsound
{
    const string Text = """
        enum Kind { A, B }
        union Form(int, string);
        record struct Level(byte Height, bool IsOpen);
        record struct Bat(float Size, bool IsRed, Kind Kind, Level Level, Level? Last);
        record struct Named(int Size, string Name);
        static class Program
        {
            static Kind kind = Kind.A;
            static Form form = 1;
            static int? maybe = null;
            static List<float> floats = [];
            static List<int> numbers = [];
            static List<Bat> bats = [];
            static List<bool> flags = [];
            static List<Level> levels = [];
            static List<long> longs = [];
            static List<Named> named = [];
            static List<Form> forms = [];
            static List<List<int>> rows = [];
            static void Main() { }
        }
        """;

    static readonly Statement End = Do(new Return(new NewValue([], Types.None)));
    static readonly Expression One = new IntLiteral(1);
    static readonly Expression Yes = new BoolLiteral(true);

    // The locals of each are an int and a bool, and neither has a value yet.
    public static readonly (string Title, string Said, Func<Known, Statement[]> Body)[] All =
    [
        ("arms for all the cases of a union", "", its => [Do(new Switch(its.Form, [Arm(0), Arm(1)], null)), End]),
        ("an arm behind the last case of a union", "an arm for 2", its => [Do(new Switch(its.Form, [Arm(0), Arm(2)], null)), End]),
        ("an arm in front of the first case of a union", "an arm for -1", its => [Do(new Switch(its.Form, [Arm(-1)], [])), End]),
        ("arms for null and a value", "", its => [Do(new Switch(its.Maybe, [Arm(0, 1)], null)), End]),
        ("an arm for a third case of a T?", "an arm for 2", its => [Do(new Switch(its.Maybe, [Arm(1, 2)], null)), End]),
        ("arms for all the names of an enum", "", its => [Do(new Switch(its.Kind, [Arm(1), Arm(0)], null)), End]),
        ("an arm for a number that no name of the enum has", "an arm for 7", its => [Do(new Switch(its.Kind, [Arm(0), Arm(7)], null)), End]),
        ("arms for any numbers", "", _ => [Do(new Switch(One, [Arm(-5), Arm(int.MaxValue)], [])), End]),
        ("arms for a part of the names, and no Else", "an Else behind arms for everything, or none behind others", its => [Do(new Switch(its.Kind, [Arm(0)], null)), End]),
        ("two arms for one number", "two arms for 0", its => [Do(new Switch(its.Kind, [Arm(0), Arm(0, 1)], null)), End]),

        ("the rest of a division of floats", "", _ => [Count(ArithmeticOperator.Remainder, NumberKind.Float, new FloatLiteral(1), new FloatLiteral(2)), End]),
        ("the bits of floats", "Xor of Float", _ => [Count(ArithmeticOperator.Xor, NumberKind.Float, new FloatLiteral(1), new FloatLiteral(2)), End]),
        ("a double that is shifted", "ShiftLeft of Double", _ => [Count(ArithmeticOperator.ShiftLeft, NumberKind.Double, new DoubleLiteral(1), One), End]),
        ("a long that is shifted", "", _ => [Count(ArithmeticOperator.ShiftLeft, NumberKind.Long, new LongLiteral(1), One), End]),
        ("the sum of bytes", "bytes are calculated as int", _ => [Count(ArithmeticOperator.Add, NumberKind.Byte, new IntLiteral(1), One), End]),

        ("a question for a case in front of the first", "a case that its union does not have", its => [Do(new Evaluate(new IsCase(its.Form, -1))), End]),
        ("a question for a case behind the last", "a case that its union does not have", its => [Do(new Evaluate(new IsCase(its.Form, 2))), End]),

        ("the memory of a list of ints behind floats", "", its => [Memory(its, "floats", "numbers"), End]),
        ("the memory of a list of floats behind itself", "", its => [Memory(its, "floats", "floats"), End]),
        ("the memory of values with parts of at most 4 bytes", "", its => [Memory(its, "floats", "bats"), End]),
        ("memory behind ints", "memory behind the items of TinySystem.List<int>", its => [Memory(its, "numbers", "floats"), End]),
        ("the memory of a list of bools", "the memory of TinySystem.List<bool>", its => [Memory(its, "floats", "flags"), End]),
        ("the memory of values of two bytes", "the memory of TinySystem.List<Level>", its => [Memory(its, "floats", "levels"), End]),
        ("the memory of longs", "the memory of TinySystem.List<long>", its => [Memory(its, "floats", "longs"), End]),
        ("the memory of values with a string", "the memory of TinySystem.List<Named>", its => [Memory(its, "floats", "named"), End]),
        ("the memory of unions", "the memory of TinySystem.List<Form>", its => [Memory(its, "floats", "forms"), End]),
        ("the memory of lists", "the memory of TinySystem.List<TinySystem.List<int>>", its => [Memory(its, "floats", "rows"), End]),

        ("a loop that stands whole in an expression", "", _ => [Behind([Do(new Loop(1, [Do(new If(Yes, [Do(new Continue(1))], [Do(new Break(1))]))], []))]), End]),
        ("an expression that is left with the loop around it", "leaves loop 1 from inside of an expression", _ => [Do(new Loop(1, [Behind([Do(new Break(1))])], [])), End]),
        ("an expression that goes on with the loop around it", "leaves loop 1 from inside of an expression", _ => [Do(new Loop(1, [Behind([Do(new If(Yes, [Do(new Continue(1))], []))]), Do(new Break(1))], [])), End]),
        ("a Break without its loop", "leaves loop 2 from outside of it", _ => [Do(new Loop(1, [Do(new Break(2))], [])), End]),
        ("a return inside of an expression", "a return inside of an expression", _ => [Behind([End]), End]),

        ("a local with a value", "", _ => [Do(new StoreLocal(0, One)), Do(new Evaluate(new LoadLocal(0, Types.Int))), End]),
        ("a local without a value", "local 0 number is read and may not be set", _ => [Do(new Evaluate(new LoadLocal(0, Types.Int))), End]),
        ("a local with a value on one of two ways", "local 0 number is read and may not be set", its => [Do(new If(new IsCase(its.Form, 0), [Do(new StoreLocal(0, One))], [])), Do(new Evaluate(new LoadLocal(0, Types.Int))), End]),
        ("a local with a value on both ways", "", its => [Do(new If(new IsCase(its.Form, 0), [Do(new StoreLocal(0, One))], [Do(new StoreLocal(0, One))])), Do(new Evaluate(new LoadLocal(0, Types.Int))), End]),
        ("a local that is set where the expression has read it", "is set inside of an expression that has read it", _ => [Do(new StoreLocal(0, One)), Do(new Evaluate(Sum(new LoadLocal(0, Types.Int), new Sequence([Do(new StoreLocal(0, One))], One)))), End]),
        ("a local that is set where one side of a conditional has read it", "is set inside of an expression that has read it", its => [Do(new StoreLocal(0, One)), Do(new Evaluate(Sum(Chosen(its), new Sequence([Do(new StoreLocal(0, One))], One)))), End]),
        ("a local that is set where the other side of a conditional reads it", "", its => [Do(new StoreLocal(0, One)), Do(new Evaluate(new Conditional(new IsCase(its.Form, 0), new LoadLocal(0, Types.Int), new Sequence([Do(new StoreLocal(0, One))], One)))), End]),
        ("forty conditionals in one expression", "", its => [Do(new StoreLocal(0, One)), Do(new Evaluate(Enumerable.Range(0, 40).Aggregate(One, (sum, _) => Sum(sum, Chosen(its))))), End]),
        ("no Return at the end", "the end can be reached without a Return", _ => [Do(new Evaluate(One))]),
    ];

    // What the bodies are about, by the numbers that it has in the program.
    public sealed record Known(Expression Kind, Expression Form, Expression Maybe, Func<string, Expression> Of);

    // What is not said as it stands above, or null.
    public static string? Difference(Tcs tcs, string said, Func<Known, Statement[]> body)
    {
        if (new Bind.Binder { }.Bind(tcs.With(new SourceText("", Text, false))) is not Il.Program program) return "the program has mistakes";
        var main = program.Main!.Value;
        program.Functions[main] = new Function
        {
            Name = program.Functions[main].Name,
            Locals = [new("number", Types.Int), new("isSo", Types.Bool)],
            ParameterCount = 0,
            Result = Types.None,
            Body = [.. body(new(Of("Program.kind"), Of("Program.form"), Of("Program.maybe"), name => Of($"Program.{name}")))],
        };
        var all = string.Join(" | ", Sound.Check(program));
        return said == "" ? (all == "" ? null : all) : all.Contains(said) ? null : $"expected {said}\n  got      {all}";

        Expression Of(string name)
        {
            var number = Enumerable.Range(0, program.Statics.Count).Single(i => program.Statics[i].Name == name);
            return new LoadStatic(number, program.Statics[number].Type);
        }
    }

    static Statement Do(StatementForm form) => new(new Common.Span(0, 0), form);
    static Statement Memory(Known its, string list, string from) => Do(new AddMemory(its.Of(list), its.Of(from)));
    static Arm Arm(params int[] numbers) => new([.. numbers], []);
    static Statement Count(ArithmeticOperator by, NumberKind number, Expression left, Expression right) => Do(new Evaluate(new Arithmetic(by, number, left, right)));
    static Expression Sum(Expression left, Expression right) => new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, left, right);
    static Expression Chosen(Known its) => new Conditional(new IsCase(its.Form, 0), new LoadLocal(0, Types.Int), One);
    static Statement Behind(Statement[] first) => Do(new Evaluate(new Sequence([.. first], One)));
}
