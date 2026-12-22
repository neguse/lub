using Common;
using Il;
using Shapes;

namespace Bind;

// What one piece of source became: a method with its lambdas, or an initial value. It depends on that source and on the table of declarations
// alone. Its types have the numbers of its own table, and its calls count in Uses; Gatherer gives the numbers of the program.
class Written
{
    public required Home Home;
    public required TypeTable Table;
    public List<Error> Errors = [];
    public List<Mention> Mentions = [];
    public List<Use> Uses = [];
    public List<Template> Functions = []; // the piece itself, then its lambdas
    public required List<Reading>? Readings; // null unless Declarations.KeepsReadings
}

// What an expression turned out to be: its own type, or with IsPlaced the type it gets from the place where it stands.
record struct Reading(Place At, TypeId Type, Constant? Constant, bool IsPlaced);

// A function where it is called, with the types for its T's: those of its type first, then its own.
record struct Use(Target Target, List<TypeId> Arguments, Place At);
union Target(MethodNumber, LambdaTarget, Ability);
record struct LambdaTarget(int Function); // in Functions of the same piece

// What the library asks about values whose type it does not know, and what $"{x}" asks. The answer is a function for each type.
enum Ability { Same, Hash, Order, Text }

// A function that may still have T's in it. The places in it count from the beginning of the file, those of the program from the Home. Order says for each local which number it has in the program: a lambda first finds out while it is
// read which values it keeps, and they come before its parameters. Empty when all stay where they are.
record struct Template(List<Local> Locals, List<int> Order, int ParameterCount, TypeId Result, List<Statement> Body);

// Every statement of the IL is made here, with its place.
static class Writer
{
    public static Statement Make(Place at, StatementForm form) => new Statement(new Span(at.Start, at.End), form);

    public static readonly Expression Nothing = new NewValue([], Types.None);

    // Every way through a function ends with a Return, also where it gives nothing.
    public static Statement End(Place at) => Make(at, new Return(Nothing));

    // For what was wrong. Nobody sees it, because a program with an error is not handed on.
    public static readonly Expression Broken = new IntLiteral(0);

    public static Expression After(List<Statement> first, Expression then) => first.Count == 0 ? then : new Sequence(first, then);

    // Whether it can be read twice and later on: nothing in between can change it, because an expression never sets a local that it has read.
    public static bool IsSteady(Expression code) =>
        code is LoadLocal or IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral;
}
