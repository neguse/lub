using Common;
using Shapes;
using Syntax;

namespace Bind;

// The table of all declarations: everything that one declaration may know of another. Nothing in it changes while bodies are read, so what a
// body becomes depends on its own source and on this table alone.
class Declarations
{
    public required Names Names;
    public required TypeTable Table;
    public required List<TypeMembers> Members; // by TypeNumber
    public required List<Method> Methods; // by MethodNumber
    public required List<StaticField> Statics; // by StaticNumber
    public required List<ConstField> Consts; // by ConstNumber
    // The extension methods, by their namespace and their name.
    public required Dictionary<string, Dictionary<string, List<MethodNumber>>> Extensions;
    public required TypeNumber? GameInterface;
    // What was wrong in the consts. They are read when another one needs them, so the errors gather here.
    public required List<Error> ConstErrors;
    // Whether the pieces keep what each expression turned out to be. The program does not need it.
    public bool KeepsReadings = false;
}

record struct MethodNumber(int Number);
record struct StaticNumber(int Number);
record struct ConstNumber(int Number);

class TypeMembers
{
    public required TypeId Self; // with its own T's in their places
    public required List<TypeId> Variables; // those T's
    public required Content Content;
    public Dictionary<string, Member> ByName = [];
    public List<MethodNumber> Methods = [];
    public List<MethodNumber> Operators = [];
}

union Content(ClassContent, ValueContent, UnionContent, EnumContent, InterfaceContent);
record struct ClassContent(bool IsStatic, List<InstanceField> Fields, List<TypeId> Interfaces);
record struct ValueContent(List<ValuePart> Parts);
record struct UnionContent(List<TypeId> Cases);
record struct EnumContent(List<EnumName> Names);
record struct InterfaceContent(List<MethodNumber> Methods);

record struct InstanceField(Name Name, TypeId Type, Access Access, ExpressionSyntax? Initial); // no Initial: required
record struct ValuePart(Name Name, TypeId Type, DefaultValue? Default);

// What a name means in a type.
union Member(FieldMember, PartMember, StaticMember, ConstMember, EnumNameMember, MethodMember);
record struct FieldMember(int Field);
record struct PartMember(int Part);
record struct StaticMember(StaticNumber Static);
record struct ConstMember(ConstNumber Const);
record struct EnumNameMember(int Number);
record struct MethodMember(List<MethodNumber> Methods); // several only in the library, for several kinds of numbers: the narrowest first

// Variables are all T's that its body can name: those of the type, then its own.
record struct Method(
    Name Name, TypeNumber In, int File, MethodKind Kind, Access Access, List<TypeId> Variables, int OwnVariables, List<Parameter> Parameters, TypeId Result,
    Body Body, bool IsForInitial);
record struct Parameter(Name Name, TypeId Type, DefaultValue? Default);

record struct StaticField(Name Name, TypeNumber In, int File, TypeId Type, Access Access, bool IsReadonly, ExpressionSyntax Initial);

// A const has its value before any body is read.
class ConstField
{
    public required Name Name;
    public required TypeNumber In;
    public required int File;
    public required TypeId Type;
    public required Access Access;
    public required ExpressionSyntax Initial;
    public ConstState Value = new NotRead();
}

// The value behind the `=` of a parameter or a part.
class DefaultValue
{
    public required ExpressionSyntax Syntax;
    public ConstState Value = new NotRead();
}

union ConstState(NotRead, BeingRead, Constant, NullConstant, NoConstant);
record struct NotRead();
record struct BeingRead();
record struct NullConstant(); // null, only behind the `=` of a parameter or a part
record struct NoConstant(); // was wrong, and that is said already

// The value of an expression that is known without running the program. A byte is an int here; the type says that it is one.
union Constant(bool, int, long, float, double, string, EnumConstant);
record struct EnumConstant(int Number, TypeId Type);

// Where source stands, and by that what the names in it mean. Variables are the T's that it can name.
record struct Site(int File, bool IsLibrary, TypeNumber In, List<TypeId> Variables);
