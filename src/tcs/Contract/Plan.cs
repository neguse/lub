namespace Reload;

// What becomes of the state of a running game when new code is put under it. Planner makes it from the old Module and the new one alone; the
// VM carries it out and decides nothing. What depends on the state stands here as an entry that the VM meets or does not meet.
// A number counts in the new module, unless its entry says that it counts in the old one.
class Plan
{
    public required List<StaticPlan> Statics; // for each static of the new module
    public required List<TypePlan> Types;     // for each type of the old module: where a value of it goes
    public required List<string> Notes;       // what the writer is told in any case
}

// The state can not go on under the new code. Where the VM meets one, it moves nothing at all: the old state stays as it was, the game
// starts again, and the writer is told why.
record struct Lost(string Why);

// This value can not go on, but the state can. The nearest place outwards that has an initial value gets it again: a static, a field, a part
// with a value behind its `=`; and a T? becomes null. An item of a list, the content of a case and a part without such a value hand it on to
// whoever holds them. A required field has nothing to go on with, so there it is as if it was Lost. The writer is told the place and why.
record struct Gone(string Why);

union StaticPlan(Keep, Again);
record struct Keep(int Old); // what this static of the old module holds, by the plan of its type
record struct Again(); // what its Initial gives

// A value that holds others hands each of them to the plan of the type it has in the old module. What is one object or one list before is one
// after.
union TypePlan(Lost, Gone, AsItIs, EnumPlan, ValuePlan, MaybePlan, UnionPlan, ListPlan, ClassPlan, ByItsClass);
record struct AsItIs(); // a number, a bool, a string, nothing
record struct EnumPlan(int Type, List<NamePlan> Names); // for each name of the old enum, in its order
record struct ValuePlan(int Type, List<PartPlan> Parts); // for each part of the new value
record struct MaybePlan(int Type); // what is there goes as its own type says
record struct UnionPlan(int Type, List<CasePlan> Cases); // for each case of the old union; the content goes as that case's type says
record struct ListPlan(int Type); // its items, each as the type of the items says
// An object of the class Type, made by its Maker; then for each of its fields. Renew is the function that puts its insides in order when what they
// go by, the hash of a key, may be another one now. It is called with the object when everything has moved.
record struct ClassPlan(int Type, List<FieldPlan> Fields, int? Renew);
record struct ByItsClass(int Type, List<Refusal> Refusals); // an interface: the object goes as its own class says, unless that is refused

union NamePlan(To, Instead);
union CasePlan(To, Gone);
record struct To(int Number); // the number of the new enum's name, or the new union's case
record struct Instead(int Number, string Why); // the name is gone, and the value becomes this one. The writer is told the place and why
record struct Refusal(int Class, string Why); // objects of this class of the old module do not have the interface any more: Lost

union PartPlan(From, Fill, Lost);
union FieldPlan(From, AsMade, Lost);
record struct From(int Old); // what this part or field of the old type holds, by the plan of its type
record struct Fill(int Function); // what this function gives: the value that the writer put behind the `=` of the part
record struct AsMade(); // the initial value, which the Maker has set
