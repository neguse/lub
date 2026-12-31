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
    // Each is null where there is nothing, as it is for most.
    public List<Error>? Errors = null;
    public List<Mention>? Mentions = null;
    public List<ValueNumber>? Values = null; // the values that it asked for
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
        Backlog.Moved(Work);
    }

    public void Wrong(Place at, string text)
    {
        Errors = Few.With(Errors, new Error(at, text));
    }

    public Place Placed(Place at) => new Place(at.File, at.Start + Shift, at.End + Shift);

    public void AddErrors(List<Error> to)
    {
        foreach (var error in Errors ?? []) to.Add(error with { At = Placed(error.At) });
    }
}

// Lists of which most would be empty.
static class Few
{
    public static List<T> With<T>(List<T>? all, T one)
    {
        var some = all ?? [];
        some.Add(one);
        return some;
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
    // What says the same, but stands elsewhere now: each once, however often it moves before there is a program.
    public List<Piece> MovedPieces = [];
    public List<KnownValue> MovedValues = [];
    public List<Reading> Read = []; // what TypeChecks has not seen yet
    // How many have something wrong: of the declarations, and of the bodies.
    public int WrongDeclarations = 0;
    public int WrongPieces = 0;
    // How much has ever been made: of the source, and of the program. Only the measurement asks for it.
    public int ReadCount = 0;
    public int WrittenCount = 0;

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

    public void Moved(Work work)
    {
        if (work is Piece piece && !piece.HasMoved)
        {
            piece.HasMoved = true;
            MovedPieces.Add(piece);
        }
        if (work is KnownValue value && !value.HasMoved)
        {
            value.HasMoved = true;
            MovedValues.Add(value);
        }
    }

    // The program says where they stand now.
    public void ForgetMoved()
    {
        foreach (var piece in MovedPieces) piece.HasMoved = false;
        foreach (var value in MovedValues) value.HasMoved = false;
        MovedPieces = [];
        MovedValues = [];
    }

    // What is there only for the steps behind the declarations.
    public void ForgetBodies()
    {
        Pieces = [];
        Checks = [];
        Entries = [];
        Came = [];
        Gone = [];
        Read = [];
        ForgetMoved();
    }

    public Reading Begin(Work work, int start)
    {
        if (work is Entry) WrittenCount++;
        else ReadCount++;
        return new Reading { Work = work, Backlog = this, Start = start };
    }

    // Everything has been read.
    public void End(Reading reading)
    {
        if (reading.Errors != null) Count(reading.Work, 1);
        if (reading.Mentions != null) Read.Add(reading);
    }

    // Nothing is left of it.
    public void Drop(Reading? reading)
    {
        if (reading is not { } old || old.IsGone) return;
        if (old.Errors != null) Count(old.Work, -1);
        // Whoever has given an answer to it still has it for a while.
        old.IsGone = true;
        old.Errors = null;
        old.Mentions = null;
        old.Values = null;
    }

    void Count(Work work, int more)
    {
        if (work is Piece) WrongPieces += more;
        else WrongDeclarations += more;
    }
}
