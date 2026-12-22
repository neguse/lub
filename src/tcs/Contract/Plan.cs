using Shapes;

namespace Reload;

// What becomes of the state of a running game when new code is put under it. Planner makes it from the Module that the VM has and the new one
// alone; the VM carries it out and decides nothing. What depends on the state stands here as an entry that the VM meets or does not meet.
//
// Only what changes is named. Everything else stays as it is, and what it holds goes by the plan of its own type. What is one object or one list
// before is one after. A number is the same before and after.
class Plan
{
    // The statics that get their initial value, the new ones among them, in this order. The others keep what they hold.
    public required List<int> Again;
    public required List<TypePlan> Types;
    public required List<Rehash> Rehashes;
    public required List<string> Notes; // what the writer is told in any case
}

record struct TypePlan(TypeId Type, Change Change);
union Change(Lost, Gone, EnumPlan, ValuePlan, UnionPlan, ClassPlan, InterfacePlan);

// The state can not go on under the new code. Where the VM meets one, it moves nothing at all: the old state stays as it was, the game
// starts again, and the writer is told why.
record struct Lost(string Why);

// This value can not go on, but the state can. The nearest place outwards that has an initial value gets it again: a static, a field, a part
// with a value behind its `=`; and a T? becomes null. An item of a list, the content of a case and a part without such a value hand it on to
// whoever holds them. A required field has nothing to go on with, so there it is as if it was Lost. The writer is told the place and why.
record struct Gone(string Why);

record struct EnumPlan(List<NamePlan> Names); // for each name of the old enum, in its order
record struct ValuePlan(List<PartPlan> Parts); // for each part of the new value
record struct UnionPlan(List<CasePlan> Cases); // for each case of the old union; the content goes as that case's type says
record struct ClassPlan(List<int> AsMade); // these fields get the initial value, which the Maker sets; the others keep what they hold
record struct InterfacePlan(List<Refusal> Refusals); // the classes whose objects can not stand here any more

union NamePlan(To, Instead);
union CasePlan(To, Gone);
record struct To(int Number); // the number of the new enum's name, or the new union's case
record struct Instead(int Number, string Why); // the name is gone, and the value becomes this one. The writer is told the place and why
record struct Refusal(TypeId Class, string Why); // Lost

union PartPlan(From, Fill, Lost);
record struct From(int Old); // what this part of the old type holds
record struct Fill(int Function); // what this function gives: the value that the writer put behind the `=` of the part

// The objects of this class keep their keys in an order that comes from the hash, and the hash of a key can be another one now. The function takes
// the object once everything has been moved, puts it in order and gives how many keys had to go because another one has become the same. A class
// of the library asks for this with the interface IRehash.
record struct Rehash(TypeId Class, int Function);
