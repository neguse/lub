using Common;
using Il;
using Shapes;

namespace Bind;

// One thing in the program, or several that belong together: a piece with one set of types for its T's, a type with the functions that give
// what is left out of it, a question about a type, a function written in C, a static, a game. It is written once and stands for as long as what
// it was made of does. It keeps its number also while it is not in the program.
class Entry
{
    public required Source Source;
    public required List<TypeId> Arguments; // the types for the T's
    public string Name = "";
    // In the list of its kind: of a function, or else of the type, the static or the external.
    public int Number = 0;
    public Method? Method = null; // the one after which it was named
    public Reading? Reading = null; // null: nothing is written
    public Piece? Piece = null; // which has this among its Entries
    public Written? Written = null; // what its piece was then
    // What it uses, each once, in the order in which it comes to it, and where.
    public List<Need> Needs = [];
    public List<Fault>? Faults = null;
    public List<MadeFunction> Functions = [];
    public TypeInfo? Type = null;
    public DraftStatic? Draft = null; // of a static, before all that it reads is known
    public Static? Static = null;
    public External? External = null;
    public Entry? Maker = null; // of a type that is a class
    public bool RunsFirst = false; // an initial value of a static comes through here
    // Of a static, see StaticOrder.
    public List<Entry> Reads = [];
    public int Place = 0;
    public bool IsOrdered = false;
    public bool IsWritten = false; // in Changes.written
    public bool IsKept = false; // in Gatherer.Kept
    public int Walk = 0; // the last one that came here, see Walk
    public Entry? From = null; // and through which it came; null where it began
    public int Noted = 0; // the last one that took it into its Needs, see EntryWriter
    // See Standing. The lists are null where there is nothing, as it is for most.
    public List<FieldKey>? Sets = null;
    public List<Ask>? Asks = null;
    public List<FieldCall>? Calls = null;
    public List<Implemented>? Does = null; // of a type that is a class
    public bool IsWatched = false; // a way leads here from such a call
}

union Source(MethodSource, MakerSource, InitialSource, AnswerSource, TypeSource, GameSource);
record struct MethodSource(DeclaredMethod Method); // also one written in C
record struct MakerSource(DeclaredType Type);
record struct InitialSource(DeclaredField Field);
record struct AnswerSource(Ability Ability, TypeId Type);
record struct TypeSource(TypeId Type);
record struct GameSource(DeclaredType Type);

// The place is one of the piece, as it stood when it was read. What Bind wrote by itself has none.
record struct Need(Entry Entry, Place At);
// What is wrong only with these types.
record struct Fault(Place At, string Text);

record struct DraftStatic(string Name, TypeId Type, bool IsReadonly, string Written);

// Of: the value that the function gives when it stands for one that is left out. It stands elsewhere than the rest.
record struct MadeFunction(int Number, Function Function, KnownValue? Of);

// The things of one kind in the program, each at the number that its name has got when it first came up.
class Numbered<T>
{
    public required T Hole; // stands where nothing is
    Dictionary<string, int> numbers = [];
    List<T> last = []; // as the last program had them
    List<T> now = [];

    public int NumberOf(string name)
    {
        if (numbers.GetOrNull(name) is { } known) return known;
        var number = numbers.Count;
        numbers[name] = number;
        return number;
    }

    public T Last(int number) => number < last.Count ? last[number] : Hole;

    // With nothing in it, or with what the last one had.
    public void Begin(bool isEmpty)
    {
        now = isEmpty ? [] : [.. last];
        while (now.Count < numbers.Count) now.Add(Hole);
    }

    public void Put(int number, T one)
    {
        now[number] = one;
    }

    // The list of the program. Nobody changes it any more after Finish.
    public List<T> Now() => now;

    public void Finish()
    {
        last = now;
    }

    public int Size() => numbers.Count;
}
