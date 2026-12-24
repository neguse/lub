using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// All that one piece of source can learn of the rest of the program: the answers to a few questions. No answer has a place in it, or a body, so
// an edit that changes only those changes no answer. An answer is given only to a Reading, and is noted for it: when the answer becomes another
// one, everything that was made of the old one is stale from then on. That something is not there is an answer too.
class Facts
{
    public required TypeTable Table;
    List<TypeFacts> types = []; // by TypeNumber
    List<ValueFact> values = []; // by ValueNumber
    // By namespace and name.
    Dictionary<string, Dictionary<string, ExtensionFact>> extensions = [];

    public TypeFacts Of(TypeNumber type)
    {
        while (types.Count <= type.Number) types.Add(new TypeFacts { });
        return types[type.Number];
    }

    public ValueFact ValueOf(ValueNumber value) => values[value.Number];

    public ValueNumber AddValue()
    {
        values.Add(new ValueFact { });
        return new ValueNumber(values.Count - 1);
    }

    // The types in the namespace that have an extension method of this name.
    public ExtensionFact ExtensionsOf(string space, string name)
    {
        if (!extensions.ContainsKey(space)) extensions[space] = [];
        var inside = extensions[space];
        if (inside.GetOrNull(name) is { } known) return known;
        var fact = new ExtensionFact { };
        inside[name] = fact;
        return fact;
    }

    public void SetExtensions(Dictionary<string, Dictionary<string, List<TypeNumber>>> all)
    {
        foreach (var (space, names) in all.Pairs())
            foreach (var (name, types) in names.Pairs()) ExtensionsOf(space, name).Set(types);
        foreach (var (space, names) in extensions.Pairs())
            foreach (var (name, fact) in names.Pairs())
                if (all.GetOrNull(space) is not { } there || !there.ContainsKey(name)) fact.Set([]);
    }
}

// Which readings have got an answer.
class Asked
{
    List<Reading>? by = null;
    int most = 4;

    public void Note(Reading reading)
    {
        var all = by ?? [];
        if (all.Count > 0 && all[all.Count - 1] == reading) return;
        if (all.Count == most)
        {
            all = all.Where(one => !one.IsGone);
            most = Math.Max(all.Count * 2, 4);
        }
        all.Add(reading);
        by = all;
    }

    // The answer is another one now.
    public void Changed()
    {
        var all = by ?? [];
        by = null;
        foreach (var one in all) one.MakeStale();
    }
}

// ---- What a name means as a type, for a file

union TypeByName(TypeNumber, NoType, UnclearType);
record struct NoType();
record struct UnclearType(string Why);

class NameFact
{
    TypeByName answer = new NoType();
    Asked asked = new Asked { };

    public TypeByName For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    public void Set(TypeByName now)
    {
        if (Alike.Meanings(answer, now)) return;
        answer = now;
        asked.Changed();
    }
}

// ---- About a declared type

class TypeFacts
{
    public HeadFact Head = new HeadFact { };
    public ContentFact Content = new ContentFact { };
    public InterfacesFact Interfaces = new InterfacesFact { };
    public RequiredFact Required = new RequiredFact { };
    public OrderFact Order = new OrderFact { };
    Dictionary<string, MemberFact> members = [];

    public MemberFact Member(string name)
    {
        if (members.GetOrNull(name) is { } known) return known;
        var fact = new MemberFact { };
        members[name] = fact;
        return fact;
    }

    // Every name in here means this now, and every other one nothing.
    public void SetMembers(Dictionary<string, Member> now)
    {
        foreach (var (name, fact) in members.Pairs())
            if (!now.ContainsKey(name)) fact.Set(null);
        foreach (var (name, member) in now.Pairs()) Member(name).Set(member);
    }
}

// What it is. null for one that nobody declares any more.
record struct TypeHead(
    TypeKind Kind, bool IsStatic, bool IsLibrary, bool IsInternal, bool IsForInitial,
    TypeId Self, // with its own T's in their places
    List<TypeId> Variables); // those T's
enum TypeKind { Class, Value, Union, Enum, Interface }

class HeadFact
{
    TypeHead? answer = null;
    Asked asked = new Asked { };

    public TypeHead? For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    // Whether it is another one.
    public bool Set(TypeHead? now)
    {
        if (Alike.Heads(answer, now)) return false;
        answer = now;
        asked.Changed();
        return true;
    }
}

// What a value of it holds.
union Content(ClassContent, ValueContent, UnionContent, EnumContent, InterfaceContent);
record struct ClassContent(List<InstanceField> Fields, int Numbers); // Numbers: how many the fields have used up, with those that are gone
record struct ValueContent(List<ValuePart> Parts, bool HasOperators);
record struct UnionContent(List<TypeId> Cases);
record struct EnumContent(List<EnumName> Names);
record struct InterfaceContent(List<Method> Methods);
record struct InstanceField(string Name, int Number, TypeId Type, Access Access, bool IsRequired); // Number: the one it keeps, see Shapes
record struct ValuePart(string Name, TypeId Type, ValueNumber? Default);

class ContentFact
{
    Content? answer = null;
    Asked asked = new Asked { };

    public Content? For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    // Whether it is another one.
    public bool Set(Content? now)
    {
        if (Alike.Contents(answer, now)) return false;
        answer = now;
        asked.Changed();
        return true;
    }
}

// The interfaces of a class.
class InterfacesFact
{
    List<TypeId> answer = [];
    Asked asked = new Asked { };

    public List<TypeId> For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    // Whether they are others.
    public bool Set(List<TypeId> now)
    {
        if (Alike.Types(answer, now)) return false;
        answer = now;
        asked.Changed();
        return true;
    }
}

// The names of the fields that get their value from whoever makes an object.
class RequiredFact
{
    List<string> answer = [];
    Asked asked = new Asked { };

    public List<string> For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    public void Set(List<string> now)
    {
        if (Alike.Names(answer, now)) return;
        answer = now;
        asked.Changed();
    }
}

// Its statics from top to bottom, which is the order in which they get their values.
class OrderFact
{
    List<StaticNumber> answer = [];
    Asked asked = new Asked { };

    // Whether the first one has its value before the second.
    public bool IsAbove(StaticNumber one, StaticNumber other, Reading reading)
    {
        asked.Note(reading);
        foreach (var number in answer)
        {
            if (number == other) return false;
            if (number == one) return true;
        }
        return false;
    }

    // Whether it is another one.
    public bool Set(List<StaticNumber> now)
    {
        if (Alike.Statics(answer, now)) return false;
        answer = now;
        asked.Changed();
        return true;
    }
}

// ---- What a name means in a type, with all that others may know about the member. The sign of an operator is a name here.

union Member(FieldMember, PartMember, StaticMember, ConstMember, EnumNameMember, MethodMember);
record struct FieldMember(int Field, TypeId Type, Access Access);
record struct PartMember(int Part, TypeId Type);
record struct StaticMember(StaticNumber Static, TypeId Type, Access Access, bool IsReadonly);
record struct ConstMember(ValueNumber Value, TypeId Type, Access Access);
record struct EnumNameMember(int Number);
record struct MethodMember(List<Method> Methods); // several only in the library, for several kinds of numbers: the narrowest first

record struct StaticNumber(int Number);
record struct MethodNumber(int Number);

// Variables are all T's that its body can name: those of the type, then its own.
class Method
{
    public required MethodNumber Number;
    public required string Name;
    public required TypeNumber In;
    public required MethodKind Kind;
    public required Access Access;
    public required List<TypeId> Variables;
    public required int OwnVariables;
    public required List<Parameter> Parameters;
    public required TypeId Result;
    public required bool HasBody; // otherwise it is written in C, or an interface asks for it
    public required int? Asked; // which method of its interface it is
    public required bool IsForInitial;
    public required bool IsAlone; // no other method, and no other operator, has its name
}
record struct Parameter(string Name, TypeId Type, ValueNumber? Default);

class MemberFact
{
    Member? answer = null;
    Asked asked = new Asked { };

    public Member? For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    public void Set(Member? now)
    {
        if (Alike.Members(answer, now)) return;
        answer = now;
        asked.Changed();
    }
}

// ---- Values that are known before the program runs: those of the consts, and what stands behind the `=` of a parameter or a part

record struct ValueNumber(int Number);

union FixedValue(Constant, NullConstant, NoConstant);
record struct NullConstant(); // null, only behind the `=` of a parameter or a part
record struct NoConstant(); // was wrong, and that is said already

// The value of an expression that is known without running the program. A byte is an int here; the type says that it is one.
union Constant(bool, int, long, float, double, string, EnumConstant);
record struct EnumConstant(int Number, TypeId Type);

class ValueFact
{
    FixedValue answer = new NoConstant();
    Span at = new Span(0, 0);
    Asked asked = new Asked { };
    Asked askedPlace = new Asked { };

    public FixedValue For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    // Where it stands, from the name of what it belongs to: for the function of the program that gives it. The one answer with a place.
    public Span PlaceFor(Reading reading)
    {
        askedPlace.Note(reading);
        return at;
    }

    public void Set(FixedValue now)
    {
        if (Alike.Values(answer, now)) return;
        answer = now;
        asked.Changed();
    }

    public void SetPlace(Span now)
    {
        if (at == now) return;
        at = now;
        askedPlace.Changed();
    }
}

// ---- Which types have an extension method of a name, in the order of the text

class ExtensionFact
{
    List<TypeNumber> answer = [];
    Asked asked = new Asked { };

    public List<TypeNumber> For(Reading reading)
    {
        asked.Note(reading);
        return answer;
    }

    public void Set(List<TypeNumber> now)
    {
        if (Alike.Homes(answer, now)) return;
        answer = now;
        asked.Changed();
    }
}
