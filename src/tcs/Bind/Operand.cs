using Common;
using Il;
using Shapes;

namespace Bind;

// What an expression is before the place where it stands has said which type it wants. Most have a type of their own. The others get one from
// that place; what is inside of them has been read already, so nothing is ever read twice.
record struct Operand(Place At, OperandForm Form, Writing Writing = Writing.Tight);
union OperandForm(Typed, NullOperand, CharacterOperand, ListOperand, TupleOperand, ChoiceOperand, SwitchOperand, NoResult, Failed);
// How it is written, for the errors that say what to write instead.
enum Writing
{
    Number, // digits, with nothing behind them, and maybe a minus in front
    Tight, // what stands directly in front of it is for all of it
    Loose, // what stands directly in front of it is for a part of it only, so that it needs ( )
}
// Sides: the values of which one comes out as this, when something chooses. Only an error looks at them.
record struct Typed(TypeId Type, Expression Code, Constant? Constant, List<Operand>? Sides = null);
record struct NullOperand();
record struct CharacterOperand(int Number); // 'a'
record struct ListOperand(List<ListPart> Parts); // [a, .. b]
record struct ListPart(bool IsSpread, Operand Value);
record struct TupleOperand(List<Operand> Elements);
record struct ChoiceOperand(Expression Condition, Branch Then, Branch Else); // c ? a : b
// First keeps what is looked at. IsSmall: it is an int, and one that also becomes a byte, because each of its branches does.
record struct SwitchOperand(List<Statement> First, Subject Subject, List<Fit> Fits, List<Branch> Branches, bool IsSmall = false);
record struct NoResult(string Name, List<Statement> Does); // a call that gives nothing
record struct Failed(); // was wrong, and that is said already

// A value, or the stop for a bug in its place.
union Branch(Operand, StopBranch);
record struct StopBranch(Place At, Expression Text);

static class Operands
{
    public static Operand Fail(Place at) => new Operand(at, new Failed());

    public static Operand Of(Place at, TypeId type, Expression code, List<Operand>? sides = null) =>
        type == TypeTable.Unknown ? Fail(at) : new Operand(at, new Typed(type, code, null, sides));

    public static Operand Known(Place at, TypeId type, Constant value) => new Operand(at, new Typed(type, Numbers.Literal(value, type), value));

    // 'a' is a number wherever one can stand, and where nothing but a number is wrong.
    public static Operand NumberOf(Operand operand) => operand.Form is CharacterOperand x ? Known(operand.At, Types.Int, x.Number) : operand;
}
