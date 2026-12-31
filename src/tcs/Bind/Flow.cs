using Syntax;

namespace Bind;

// Whether a way leads to a place. None: it stands behind a jump. Supposed: no way leads there, and it is asked as if one did. C# asks there only
// what stands around a lambda.
enum Way { None, Supposed, Real }

// What is certain at one place in the code.
// Set: which of the names that patterns give have a value, as a list of their locals. null behind something wrong: there all of them have one, so
// that nobody hears of it again. The lists are never changed once they are made.
record struct Certain(List<int>? Set, Way Way)
{
    public bool IsReached() => Way == Way.Real;

    public bool IsSet(int local) => Set is not { } known || known.Contains(local);

    public Certain With(int local) => Set is { } known && !known.Contains(local) ? this with { Set = [.. known, local] } : this;

    // Behind a jump, and at the statement that stands there.
    public Certain Left() => this with { Way = Way.None };
    public Certain Supposed() => Way == Way.None ? this with { Way = Way.Supposed } : this;

    // Where two ways meet. The one that is taken says what is certain.
    public Certain Join(Certain other)
    {
        if (Way != other.Way) return Way > other.Way ? this : other;
        if (Set is not { } a) return other;
        if (other.Set is not { } b) return this;
        return a.All(local => b.Contains(local)) ? this : this with { Set = a.Where(local => b.Contains(local)) };
    }
}

// A loop or a switch that can be left, and what is certain on all ways that leave it or go to its step. No way does so at first.
class Exit
{
    public required Name? Label;
    public required bool IsLoop;
    public required int Number;
    public required Certain Behind;
    public required Certain AtStep;
    public bool IsLeft = false; // by a jump, for a switch
}
