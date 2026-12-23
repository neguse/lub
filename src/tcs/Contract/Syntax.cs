using Common;

namespace Syntax;

// The AST: what Parse hands to Bind. It says what one file says, and no more: no name is looked up and no type is known yet.
// A form that TinyC# does not have can not be said in these types, so they are the closed list of forms (docs/tcs/language.md, chapter 2).
// What Bind still has to refuse is meaning: a name that is not there, a tuple type in a field, a Func that is no parameter.
// In a file with mistakes "" stands for a name that could not be read. An Error has said so, and nobody says anything more about it.
class FileSyntax
{
    public required int File;
    public required List<Name> Usings;
    public required Name? Namespace;
    public required List<Declaration> Types;
}

// A name as it is written.
record struct Name(Place At, string Text);

// ---- Types: Enemy, List<Cell>, Cell?, (int Low, int High)

record struct TypeSyntax(Place At, TypeForm Form);
union TypeForm(NamedType, MaybeType, TupleType);
record struct NamedType(string Name, List<TypeSyntax> Arguments); // also int and string
record struct MaybeType(TypeSyntax Of);
record struct TupleType(List<TupleElement> Elements);
record struct TupleElement(TypeSyntax Type, Name Name);

// ---- Declarations

union Declaration(ClassDeclaration, ValueDeclaration, UnionDeclaration, EnumDeclaration, InterfaceDeclaration);
// IsPart: `static partial class`, which a library may write in several parts.
record struct ClassDeclaration(Heading Heading, bool IsStatic, bool IsPart, List<TypeSyntax> Interfaces, List<FieldDeclaration> Fields, List<MethodDeclaration> Methods);
record struct ValueDeclaration(Heading Heading, List<ParameterSyntax> Parts, List<FieldDeclaration> Fields, List<MethodDeclaration> Methods); // record struct
record struct UnionDeclaration(Heading Heading, List<TypeSyntax> Cases, List<FieldDeclaration> Fields, List<MethodDeclaration> Methods);
record struct EnumDeclaration(Heading Heading, List<EnumMember> Members);
record struct InterfaceDeclaration(Heading Heading, List<Signature> Methods);

// What stands at the head of every type. Doc is the text of the `///` lines above it, "" without them. IsInternal: only the library sees it.
// IsForInitial: [Initial] stands in front of a class or a record struct of the library, or of one of its methods or operators. An initial value
// may call them.
record struct Heading(Name Name, bool IsInternal, bool IsForInitial, List<TypeParameter> Parameters, string Doc);
record struct TypeParameter(Name Name, Constraint Constraint);
enum Constraint { None, Class, Struct } // where T : class, only in a library file
record struct EnumMember(Name Name, WrittenNumber? Number, string Doc); // a Number only in a library file
record struct WrittenNumber(Place At, string Text, bool IsNegative); // the digits as written, and whether a minus stands in front

// Without an Initial value the field is `required`; all others have one. The fields of a value and a union are Const or StaticReadonly.
// At: the whole member, from its first word to its last sign. Members with the same bytes there have the same syntax but for the places.
record struct FieldDeclaration(Place At, Name Name, TypeSyntax Type, Access Access, FieldKind Kind, ExpressionSyntax? Initial, string Doc);
enum FieldKind { Instance, Static, StaticReadonly, Const }
enum Access { Private, Internal, Public } // Private: nothing is written. Internal only in a library file: all of the library sees it, a game does not

record struct MethodDeclaration(Place At, Signature Signature, Access Access, MethodKind Kind, Body Body);
enum MethodKind { Instance, Static, Extension, Operator } // the name of an operator is its sign, "-" with one parameter is the sign in front
record struct Signature(Name Name, List<TypeParameter> TypeParameters, List<ParameterSyntax> Parameters, TypeSyntax? Result, bool IsForInitial, string Doc); // no Result: void
record struct ParameterSyntax(TypeSyntax Type, Name Name, ExpressionSyntax? Default);
union Body(BlockSyntax, ArrowBody, NoBody); // { ... }, => ..., or nothing
record struct ArrowBody(Outcome Value); // in a method without a result the expression is a call
record struct NoBody(); // `partial`: written in C, only in a library file

// A value, or the stop for a bug that may stand in its place: behind =>, behind ??, on both sides of ?:, in an arm.
union Outcome(ExpressionSyntax, ThrowSyntax);

// ---- Statements

record struct StatementSyntax(Place At, StatementForm Form);
union StatementForm(
    BlockSyntax, LocalSyntax, DeconstructSyntax, AssignSyntax, StepSyntax, CallSyntax, DiscardSyntax, IfSyntax, SwitchSyntax,
    WhileSyntax, ForSyntax, ForeachSyntax, BreakSyntax, ContinueSyntax, ReturnSyntax, ThrowSyntax);
record struct BlockSyntax(List<StatementSyntax> Statements);
record struct LocalSyntax(Name Name, TypeSyntax? Type, ExpressionSyntax Value); // no Type: var
record struct DeconstructSyntax(List<Name> Names, ExpressionSyntax Value); // var (a, _) = ...; the name _ takes nothing
record struct AssignSyntax(ExpressionSyntax Target, BinaryOperator? Operator, ExpressionSyntax Value); // no Operator: =, otherwise += and so on
record struct StepSyntax(ExpressionSyntax Target, BinaryOperator Operator); // x++ and x--: Add and Subtract
record struct CallSyntax(ExpressionSyntax Call);
record struct DiscardSyntax(ExpressionSyntax Value); // _ = ...
record struct IfSyntax(ExpressionSyntax Condition, StatementSyntax Then, StatementSyntax? Else);
record struct SwitchSyntax(ExpressionSyntax On, List<SectionSyntax> Sections);
record struct SectionSyntax(PatternSyntax Pattern, List<StatementSyntax> Statements); // default is the pattern _
record struct WhileSyntax(Name? Label, ExpressionSyntax Condition, StatementSyntax Body);
record struct ForSyntax(Name? Label, LocalSyntax Counter, ExpressionSyntax Condition, StatementSyntax Step, StatementSyntax Body);
record struct ForeachSyntax(Name? Label, List<Name> Names, ExpressionSyntax List, StatementSyntax Body); // two names and more take a tuple apart
record struct BreakSyntax(Name? Label);
record struct ContinueSyntax(Name? Label);
record struct ReturnSyntax(ExpressionSyntax? Value);
record struct ThrowSyntax(Place At, ExpressionSyntax Text); // throw new Exception(text), without the ; of a statement

// ---- Expressions

record struct ExpressionSyntax(Place At, ExpressionForm Form); // the place of (x) is that of x
union ExpressionForm(
    NumberSyntax, CharacterSyntax, StringSyntax, BoolSyntax, NullSyntax, InterpolationSyntax, NameSyntax, ThisSyntax, MemberSyntax, IndexSyntax,
    InvocationSyntax, NewValueSyntax, NewObjectSyntax, WithSyntax, ListSyntax, TupleSyntax, UnarySyntax, BinarySyntax, CoalesceSyntax,
    ConditionalSyntax, SwitchExpressionSyntax, IsSyntax, CastSyntax);
record struct NumberSyntax(string Text); // as written: the point, the exponent and the suffix decide its kind
record struct CharacterSyntax(int Code); // 'a'
record struct StringSyntax(string Text); // what the literal means, without quotes and escapes
record struct BoolSyntax(bool Value);
record struct NullSyntax();
record struct InterpolationSyntax(List<Piece> Pieces); // $"..."
union Piece(string, Hole);
record struct Hole(ExpressionSyntax Value, Format Format, int Digits);
enum Format { None, Fixed, Decimal, Hex } // {x} {x:F2} {x:D3} {x:X2}
record struct NameSyntax(string Name, List<TypeSyntax> TypeArguments);
record struct ThisSyntax();
record struct MemberSyntax(ExpressionSyntax Of, Name Name, List<TypeSyntax> TypeArguments);
record struct IndexSyntax(ExpressionSyntax Of, List<ExpressionSyntax> At);
record struct InvocationSyntax(ExpressionSyntax Method, List<ArgumentSyntax> Arguments);
record struct ArgumentSyntax(Name? Name, ArgumentValue Value);
union ArgumentValue(ExpressionSyntax, LambdaSyntax); // so a lambda can stand nowhere else
record struct LambdaSyntax(Place At, List<Name> Parameters, ExpressionSyntax Value);
record struct NewValueSyntax(TypeSyntax Type, List<ArgumentSyntax> Arguments); // new Cell(1, 2)
record struct NewObjectSyntax(TypeSyntax Type, List<Setting> Settings); // new Enemy { Hp = 3 }
record struct Setting(Name Name, ExpressionSyntax Value);
record struct WithSyntax(ExpressionSyntax Of, List<Setting> Settings);
record struct ListSyntax(List<ListItem> Items);
record struct ListItem(bool IsSpread, ExpressionSyntax Value); // .. items
record struct TupleSyntax(List<ExpressionSyntax> Elements);
record struct UnarySyntax(UnaryOperator Operator, ExpressionSyntax Of);
record struct BinarySyntax(BinaryOperator Operator, ExpressionSyntax Left, ExpressionSyntax Right);
record struct CoalesceSyntax(ExpressionSyntax Of, Outcome Else); // ??
record struct ConditionalSyntax(ExpressionSyntax Condition, Outcome Then, Outcome Else);
record struct SwitchExpressionSyntax(ExpressionSyntax On, List<ArmSyntax> Arms);
record struct ArmSyntax(PatternSyntax Pattern, Outcome Value);
record struct IsSyntax(ExpressionSyntax Of, bool IsNot, Question Question);
record struct CastSyntax(TypeSyntax Type, ExpressionSyntax Of); // to a kind of number

enum UnaryOperator { Minus, Not, Complement }
enum BinaryOperator
{
    Add, Subtract, Multiply, Divide, Remainder, And, Or, Xor, ShiftLeft, ShiftRight, ShiftRightUnsigned,
    Equal, Unequal, Less, LessOrEqual, Greater, GreaterOrEqual, AndAlso, OrElse,
}

// ---- Patterns. `is` asks only which case a union holds, or whether there is something; a switch asks for values as well.

union Question(CasePattern, SomePattern);
record struct CasePattern(List<TypeSyntax> Cases, Name? Gets); // Hit h, Hit or Died (without a name); in a switch a bare word may turn out to be a const
record struct SomePattern(Name Gets); // { } x

record struct PatternSyntax(Place At, PatternForm Form);
union PatternForm(Question, ConstantPattern, OrPattern, AnyPattern, TuplePattern);
record struct ConstantPattern(ExpressionSyntax Value); // 3, -1, "r", true, null, Kind.Bat, Limits.Max
record struct OrPattern(PatternSyntax Left, PatternSyntax Right);
record struct AnyPattern(Name? Gets); // _, var x
record struct TuplePattern(List<PatternSyntax> Elements);
