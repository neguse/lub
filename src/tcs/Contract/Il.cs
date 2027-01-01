using Common;
using Shapes;

namespace Il;

// The IL: what Bind hands on. It says what the program means. Every name has become a number, every type is known, every T has been
// replaced, and nothing in here can be refused any more. What always holds is written out as code in Sound.cs.
class Program
{
    public required List<FileInfo> Files;
    public required List<TypeInfo> Types;
    public required List<Static> Statics;
    // The statics that are there, in the order in which they get their initial values: each behind those that it reads.
    public required List<int> StaticOrder;
    public required List<Function> Functions;
    public required List<Home?> Homes; // of each function; null for one that Bind wrote by itself. Its places say nothing
    public required List<External> Externals;
    public required List<Game> Games;
    public required int? Main; // the function `static void Main()`
}

// The first ParameterCount locals are the parameters; the first one of an instance method is `this`. In a lambda the values it keeps stand
// before its own parameters. Every way through the Body ends with a Return or a Stop.
class Function
{
    public required string Name;
    public required List<Local> Locals;
    public required int ParameterCount;
    public required TypeId Result;
    public required List<Statement> Body;
}

// ---- Expressions. Each says its own type (Types.Of); nobody has to ask anyone else.

union Expression(
    IntLiteral, LongLiteral, FloatLiteral, DoubleLiteral, BoolLiteral, StringLiteral, EnumLiteral,
    LoadLocal, LoadStatic, LoadField, LoadPart, LoadItem, LoadCount, LoadCase,
    Arithmetic, Negate, Convert, Compare, Equal, Not, And, Or, Conditional,
    NewValue, NewCase, NewObject, NewList, NewFilled, NewString, NewFunc, IsCase, EnumNumber, AsInterface,
    Call, CallExternal, CallInterface, CallFunc, Sequence);

record struct IntLiteral(int Value);
record struct LongLiteral(long Value);
record struct FloatLiteral(float Value);
record struct DoubleLiteral(double Value);
record struct BoolLiteral(bool Value);
record struct StringLiteral(string Value);
record struct EnumLiteral(int Number, TypeId Type);

record struct LoadLocal(int Local, TypeId Type);
record struct LoadStatic(int Static, TypeId Type);
record struct LoadField(Expression Object, int Field, TypeId Type);
record struct LoadPart(Expression Value, int Part, TypeId Type);
record struct LoadItem(Expression List, Expression At, TypeId Type); // stops when At is outside the list
record struct LoadCount(Expression List);
record struct LoadCase(Expression Union, int Case, TypeId Type); // only where the case is known; also the T of a T?

record struct Arithmetic(ArithmeticOperator Operator, NumberKind Number, Expression Left, Expression Right); // int, long, float or double; a shift takes an int on its right; a whole number divided by zero stops
record struct Negate(NumberKind Number, Expression Of);
record struct Convert(NumberKind From, NumberKind To, Expression Of);
record struct Compare(Relation Relation, NumberKind Number, Expression Left, Expression Right);
record struct Equal(Expression Left, Expression Right); // two of one type: bool, enum, string (by content), class or interface (one and the same object)
record struct Not(Expression Of);
record struct And(Expression Left, Expression Right);
record struct Or(Expression Left, Expression Right);
record struct Conditional(Expression Condition, Expression Then, Expression Else);

record struct NewValue(List<Expression> Parts, TypeId Type); // also the one value of None, which has no parts
record struct NewCase(int Case, Expression Of, TypeId Type); // a union or a T?
record struct NewObject(List<FieldValue> Fields, TypeId Type); // the Maker first, then these in their order; every required field is among them
record struct FieldValue(int Field, Expression Value);
record struct NewList(List<Expression> Items, TypeId Type);
record struct NewFilled(Expression Item, Expression Count, TypeId Type); // a list of the same item Count times; without items where Count is below 1
record struct NewString(List<Expression> Pieces); // strings, one behind the other
record struct NewFunc(int Function, List<Expression> Keeps, TypeId Type); // stands only as an argument
record struct IsCase(Expression Union, int Case);
record struct EnumNumber(Expression Of); // the number of an enum's name, as an int
record struct AsInterface(Expression Object, TypeId Type);

record struct Call(int Function, List<Expression> Arguments, TypeId Type);
record struct CallExternal(int External, List<Expression> Arguments, TypeId Type);
record struct CallInterface(Expression Object, int Method, List<Expression> Arguments, TypeId Type);
record struct CallFunc(Expression Func, List<Expression> Arguments, TypeId Type);
record struct Sequence(List<Statement> First, Expression Then); // First sets only locals that nothing before it in the same expression reads

// ---- Statements

record struct Statement(Span At, StatementForm Form);
union StatementForm(
    StoreLocal, StoreStatic, StoreField, StoreItem, AddItem, AddItems, AddMemory, InsertItem, RemoveItem, ClearList,
    Evaluate, If, Switch, Loop, Break, Continue, Return, Stop);
record struct StoreLocal(int Local, Expression Value);
record struct StoreStatic(int Static, Expression Value);
record struct StoreField(Expression Object, int Field, Expression Value);
record struct StoreItem(Expression List, Expression At, Expression Value); // stops when At is outside the list
record struct AddItem(Expression List, Expression Value);
record struct AddItems(Expression List, Expression From); // all items of another list, as many as it has at the start
// Behind the items of a list of float the memory of all items of another list, as it lies: a float for each 4 bytes (Memory.WordsOf). What stands in
// the bytes that belong to no part is not known. No program can write it.
record struct AddMemory(Expression List, Expression From);
record struct InsertItem(Expression List, Expression At, Expression Value); // At may be the count; otherwise outside stops
record struct RemoveItem(Expression List, Expression At);
record struct ClearList(Expression List);
record struct Evaluate(Expression Value); // for what it does; its value is None or not wanted
record struct If(Expression Condition, List<Statement> Then, List<Statement> Else);
record struct Switch(Expression On, List<Arm> Arms, List<Statement>? Else); // by an int, the number of an enum's name or a union's case; null behind arms for all there is
record struct Arm(List<int> Numbers, List<Statement> Body);
record struct Loop(int Number, List<Statement> Body, List<Statement> Step); // Body, Step, Body, Step, ...
record struct Break(int Loop); // to behind the loop of that number
record struct Continue(int Loop); // to the Step of the loop of that number
record struct Return(Expression Value); // a function without a result gives None
record struct Stop(Expression Text); // a bug: the call of the host ends here and it gets the text
