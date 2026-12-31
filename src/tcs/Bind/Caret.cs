using Common;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// The place of a file where an editor asks which names can stand, and what has been found for it. Whoever is about to look up the name that begins there
// puts all that it would find in here (Offers), and goes on as with a name that is not there. While a program is compiled there is none.
class Caret
{
    public required int At; // the first byte of the name
    public required DeclarationReader Declared;
    public List<Offer> Offers = [];
    public string Why = ""; // see Candidates
    public TypeId Wanted = TypeTable.Unknown; // the type that the place asks for
    public string Own = ""; // the variable that gets the value which begins there
    public bool IsStatement = false; // a statement begins with the name: a call, an assignment or a declaration
    public BodyReader? InValue = null; // who has read as far as there, where a value can stand
    public List<TypeNumber> Named = []; // the types whose names can stand there in front of a point
    public bool IsForSetting = false; // the names are those that a new object, or a copy, sets
    public CallAt? Call = null; // the innermost one that is open there
    int argument = -1; // where the argument of it begins
    public List<Fit> Above = []; // what the patterns take that stand above the one that is read now in its switch, or in front of it with an `or` in between
    Place? all = null; // what ends with the name: `a.B` for a B
    HashSet<string> hidden = [];

    // The name is about to be looked up, as the last word of `whole`. false when it is not the one that is asked for, or when that has been found: a lambda
    // can be read again.
    public bool Reach(Name name, Place whole)
    {
        // Where the parser did not know how to go on there is a name without text.
        if (name.At.Start != At || name.Text == "" || all != null) return false;
        all = whole;
        return true;
    }

    // The value of the one is that of the other as well.
    public void GoOn(Place part, Place whole)
    {
        if (all == part) all = whole;
    }

    public void Want(Place at, TypeId type)
    {
        if (all == at && Wanted == TypeTable.Unknown) Wanted = type;
    }

    // This is the last argument of a call, as far as that is written. One call after the other says so when all its arguments have been read, but a lambda is
    // read later than that. Of one call, what is said last is known best.
    public void EnterCall(Place last, CallAt call)
    {
        if (last.End <= At || last.Start < argument) return;
        argument = last.Start;
        Call = call;
    }

    // ---- What is offered, from the inside out

    public void Add(Offer offer)
    {
        // What could not be read has no name.
        if (offer.Name != "" && !hidden.Contains(offer.Name)) Offers.Add(offer);
    }

    // The name means something that can not stand here.
    public void Hide(string name)
    {
        hidden.Add(name);
    }

    // What comes now stands further out: whatever has been offered hides it.
    public void GoOut()
    {
        foreach (var offer in Offers) hidden.Add(offer.Name);
    }

    public bool IsHidden(string name) => hidden.Contains(name);

    public DeclaredType? TypeOf(TypeNumber type) => type.Number < Declared.Names.Types.Count ? Declared.Names.Types[type.Number] : null;
}

// A name that can stand at the caret. Type: Unknown where the name is one of a type.
record struct Offer(string Name, CandidateKind Kind, string Parameters, TypeId Type, string Doc, Place? At, string Then = "");
