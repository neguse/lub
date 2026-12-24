using Common;
using Il;
using Shapes;

namespace Bind;

// What one piece of source became: a method with its lambdas, or an initial value. It depends on that source and on the facts alone. Its T's
// stay as they are, and its calls count in Uses; Entries gives the numbers of the program. A piece without T's goes into the program once: then
// its Functions and its Uses are gone, and it is read again when they are needed again.
class Written
{
    public bool IsTaken = false;
    public bool IsWrong = false; // the code in Functions says nothing, and not every type in Uses is known
    public required Place Name; // where it stood when the piece was read
    public List<Use> Uses = [];
    public List<Template> Functions = []; // the piece itself, then its lambdas
    public List<string> Consts = []; // the names and the values of those in an initial value, in the order in which they stand there
    public required List<Finding>? Findings; // null unless the tests ask for them
    // What Standing asks about. Each is null where there is nothing, as it is for most.
    public List<FieldKey>? Sets = null; // the fields that it gives another value, of those that can hold a value with methods
    public List<Ask>? Asks = null;
    public List<WrittenCall>? Calls = null;
    public List<string>? Funcs = null; // each name of a Func that stands in it, as often as it does

    public Extent Extent() => new Extent(Uses.Count, (Asks ?? []).Count, (Funcs ?? []).Count);

    public void Take()
    {
        IsTaken = true;
        Functions = [];
        Calls = null;
        Funcs = null;
        if (Findings == null) Uses = [];
    }
}

// What an expression turned out to be: its own type, or with IsPlaced the type it gets from the place where it stands.
record struct Finding(Place At, TypeId Type, Constant? Constant, bool IsPlaced);

// A function where it is called, with the types for its T's: those of its type first, then its own.
record struct Use(Target Target, List<TypeId> Arguments, Place At)
{
    public bool IsKnown() => !Arguments.Contains(TypeTable.Unknown);
}
union Target(Method, LambdaTarget, Ability);
record struct LambdaTarget(int Function); // in Functions of the same piece

// What the library asks about values whose type it does not know, and what $"{x}" asks. The answer is a function for each type.
enum Ability { Same, Hash, Order, Text }

// A function that may still have T's in it. The places in it count from the beginning of the file, those of the program from the Home. Order
// says for each local which number it has in the program: a lambda first finds out while it is read which values it keeps, and they come before
// its parameters. Empty when all stay where they are.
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
