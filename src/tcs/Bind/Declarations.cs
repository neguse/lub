using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What stands in the source, by name. Each of these stays for as long as the program is being edited and keeps its number, also while it is
// gone. What others may know of it, they learn from Facts.cs alone.
class DeclaredType
{
    public required TypeNumber Number;
    public required string Space;
    public required TypeFacts Facts;
    public TypeHead? Head = null; // null: it is not there
    // Where it is declared. Several only for a static class of the library, in the order of the files.
    public List<DeclaredAt> Sources = [];
    public Place? At = null; // see Names.PlaceOf; null when it stands at several
    public bool IsTouched = false;
    public bool IsLoose = false; // its members have to be put together again
    public bool IsUsed = false; // whether it has ever stood in the program, be it only as a type argument
    // What is there, in the order of the text.
    public List<DeclaredField> Fields = [];
    public List<DeclaredMethod> Methods = [];
    // All that have ever been there: the first of each name, and at that the next. null where there has never been one.
    public Dictionary<string, DeclaredField>? FieldsByName = null;
    public Dictionary<string, DeclaredMethod>? MethodsByName = null;
    public List<KnownValue> Defaults = []; // behind the `=` of a part
    public int FieldCount = 0; // how many numbers the fields of its objects have used up
    // Everything but the fields and the methods, read.
    public Reading? Reading = null;
    public Content? Content = null;
    public bool HasSize = false; // whether it was a record struct or a union when the members were put together
    public List<TypeId> Interfaces = [];
    public List<Name> PartNames = [];
    // What is wrong only when all of it is seen together.
    public List<Error> Misfits = [];
    public List<Error> Errors = [];
    public Reading? Checked = null; // whether it does what its interfaces ask for
    public Piece? Maker = null; // the initial values of all fields of an object
    public List<MakerField> MakerFields = [];
    public List<string> Extensions = [];
    public Entry? Game = null; // when the engine can run it
}

// The type stands at this place in the list of its file.
record struct DeclaredAt(int File, int Index);

// A field with an initial value: which reading its text belongs to, and how far behind the name of the class it stands.
record struct MakerField(int Number, Reading Reading, int Distance);

class DeclaredField
{
    public required TypeNumber In;
    public required FieldDeclaration Syntax;
    public DeclaredField? Next = null; // of the same name
    public bool IsThere = true;
    public Reading? Reading = null; // of its type; null when it says something new
    public TypeId Type = TypeTable.Unknown;
    public int Number = -1; // once it has been a field of an object
    public StaticNumber? Static = null; // once it has been a static
    public Piece? Initial = null; // of a static
    public KnownValue? Value = null; // of a const
    public Entry? Entry = null; // of a static
}

class DeclaredMethod
{
    public required MethodNumber Number;
    public required TypeNumber In;
    public required MethodSyntax Syntax;
    public DeclaredMethod? Next = null; // of the same name
    public bool IsThere = true;
    public Reading? Reading = null; // of its signature; null when it says something new
    public Method? Method = null;
    public Piece? Body = null;
    public List<TypeId> BareTypes = []; // of its parameters, by which C# tells it from another one of its name
    public List<KnownValue?> Defaults = []; // by parameter
    public Entry? Entry = null; // without types
    public Dictionary<int, Entry>? Entries = null; // by the types for its T's, as a TypeTable.Row
}

// Whole: null in an interface, where nobody knows from where to where it goes.
record struct MethodSyntax(Place? Whole, Signature Signature, MethodKind Kind, Access Access, Body Body, int? Asked);

// A const, or what stands behind the `=` of a parameter or a part.
class KnownValue
{
    public required ValueNumber Number;
    public required ValueFact Fact;
    public required Name Name; // of what has the value
    public required bool IsConst;
    public ExpressionSyntax? Syntax = null; // null: it has no value, or it is not there
    public TypeId Type = TypeTable.Unknown;
    public Site? Site = null;
    public Reading? Reading = null;
    public FixedValue Found = new NoConstant(); // what the reading says
    public bool IsCircle = false; // it needs its own value
    public bool HasMoved = false; // it is in the Backlog for that
    public List<Entry> Entries = []; // the types that have it for a part
}

// Where source stands, and by that what the names in it mean. Variables are the T's that it can name. IsHead: between the ( ) of a record struct,
// where C# does not know the members by their names alone.
record struct Site(FileScope Scope, TypeNumber In, List<TypeId> Variables, bool IsHead = false);

// Source that says what the program does: a method with its lambdas, all initial values in the objects of a class, or that of a static.
class Piece
{
    public required PieceOf Of;
    public bool IsThere = false;
    public bool HasMoved = false; // it is in the Backlog for that
    public Reading? Reading = null;
    public Written? Written = null;
    public List<Entry> Entries = []; // all that have ever been made of it
}
union PieceOf(DeclaredMethod, DeclaredField, DeclaredType);
