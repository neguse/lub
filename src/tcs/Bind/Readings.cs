using Common;
using Shapes;

namespace Bind;

// One piece of source, read once: what is wrong in it, the types that are written in it, and whether it still holds. It holds for as long as
// the source says the same, byte for byte, and no answer that it got has become another one. When the source is read again, a new Reading
// takes the place of this one.
class Reading
{
    public required Work Work;
    public required Backlog Backlog;
    // Where the name of the piece stood when it was read. All places in here, and in what was made of it, are of that time.
    public required int Start;
    public int Shift = 0; // how far it has moved since then
    public List<Error> Errors = [];
    public List<Mention> Mentions = [];
    public List<ValueNumber> Values = []; // the values that it asked for
    public bool IsStale = false;
    public bool IsGone = false;

    public void MakeStale()
    {
        if (IsStale || IsGone) return;
        IsStale = true;
        Backlog.Add(Work);
    }

    // The name of the piece stands here now.
    public void Move(int start)
    {
        if (Shift == start - Start) return;
        Shift = start - Start;
        if (Work is Piece piece) Backlog.MovedPieces.Add(piece);
        if (Work is KnownValue value) Backlog.MovedValues.Add(value);
    }

    public Place Placed(Place at) => new Place(at.File, at.Start + Shift, at.End + Shift);

    public void AddErrors(List<Error> to)
    {
        foreach (var error in Errors) to.Add(error with { At = Placed(error.At) });
    }
}

// A type with arguments, where it is written. Whether the arguments fit, only the whole table of declarations can say.
record struct Mention(TypeId Type, Place At);

// What was made of a reading, and has to be made again when the reading does not hold any more.
union Work(DeclaredType, InterfaceCheck, DeclaredField, DeclaredMethod, KnownValue, Piece, TypeCheck, Entry);
record struct InterfaceCheck(DeclaredType Type);

// What has to be read again before there is a program. An answer that becomes another one puts it here at once, so nothing is lost when a Bind
// ends early because something else is wrong.
class Backlog
{
    public List<DeclaredType> Types = [];
    public List<DeclaredType> Interfaces = [];
    public List<DeclaredField> Fields = [];
    public List<DeclaredMethod> Methods = [];
    public List<KnownValue> Values = [];
    public List<Piece> Pieces = [];
    public List<TypeCheck> Checks = [];
    public List<Entry> Entries = [];
    // Pieces that have come or gone since the last walk through the program.
    public List<Piece> Came = [];
    public List<Piece> Gone = [];
    // What says the same, but stands elsewhere now.
    public List<Piece> MovedPieces = [];
    public List<KnownValue> MovedValues = [];
    public List<Reading> Read = []; // what TypeChecks has not seen yet
    // How many of the readings that hold have found something wrong: in the declarations, and in the bodies.
    public int WrongDeclarations = 0;
    public int WrongPieces = 0;

    public void Add(Work work)
    {
        switch (work)
        {
            case DeclaredType x: Types.Add(x); break;
            case InterfaceCheck x: Interfaces.Add(x.Type); break;
            case DeclaredField x: Fields.Add(x); break;
            case DeclaredMethod x: Methods.Add(x); break;
            case KnownValue x: Values.Add(x); break;
            case Piece x: Pieces.Add(x); break;
            case TypeCheck x: Checks.Add(x); break;
            case Entry x: Entries.Add(x); break;
        }
    }

    public Reading Begin(Work work, int start) => new Reading { Work = work, Backlog = this, Start = start };

    // Everything has been read.
    public void End(Reading reading)
    {
        if (reading.Errors.Count > 0) Count(reading.Work, 1);
        if (reading.Mentions.Count > 0) Read.Add(reading);
    }

    // Nothing is left of it.
    public void Drop(Reading? reading)
    {
        if (reading is not { } old || old.IsGone) return;
        old.IsGone = true;
        if (old.Errors.Count > 0) Count(old.Work, -1);
    }

    void Count(Work work, int more)
    {
        if (work is Piece) WrongPieces += more;
        else WrongDeclarations += more;
    }
}
