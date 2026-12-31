using Shapes;

namespace Il;

// How a value lies in memory, by the table in tcs.h, when it lies there in the same way on every machine: when it is made of float, int, the
// numbers of enums, bool and byte alone, also as parts of parts and in a T?.
class Memory
{
    public required List<TypeInfo> Types;

    // How many words of 4 bytes an item of a list takes; null where it is no whole words, or not the same ones on every machine.
    public int? WordsOf(TypeId item) => RoomOf(item) is { } room && room.Size % 4 == 0 ? room.Size / 4 : null;

    // null for a value with something else in it.
    Room? RoomOf(TypeId type) => Types[type.Number].Shape switch
    {
        Plain x => x switch
        {
            Plain.Bool or Plain.Byte => new Room(1, 1),
            Plain.Int or Plain.Float => new Room(4, 4),
            Plain.None or Plain.Long or Plain.Double or Plain.String => null,
        },
        EnumShape => new Room(4, 4),
        // An int that says whether there is one, and then the T
        MaybeShape x => RoomOf(x.Of) is { } room ? new Room(Next(4 + room.Size, 4), 4) : null,
        ValueShape x => RoomOfParts(x.Parts),
        UnionShape or ClassShape or InterfaceShape or ListShape or FuncShape => null,
    };

    Room? RoomOfParts(List<Part> parts)
    {
        // A struct in C has at least one member.
        var end = parts.Count == 0 ? 1 : 0;
        var align = 1;
        foreach (var part in parts)
        {
            if (RoomOf(part.Type) is not { } room) return null;
            end = Next(end, room.Align) + room.Size;
            align = Math.Max(align, room.Align);
        }
        return new Room(Next(end, align), align);
    }

    static int Next(int place, int align) => (place + align - 1) / align * align;
}

record struct Room(int Size, int Align); // in bytes
