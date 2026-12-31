using Shapes;

namespace Il;

// How a value lies in memory, by the table in tcs.h, when it lies there in the same way on every machine: when it is made of float, int, the
// numbers of enums, bool and byte alone, also as parts of parts and in a T?. shapeOf gives the shape of each type that is asked about.
static class Memory
{
    // The byte at which the T of a T? starts. In front of it stands an int that says whether there is one: 0 or 1.
    public const int There = 4;

    // How many words of 4 bytes an item of a list takes; null where it is no whole words, or not the same ones on every machine.
    public static int? WordsOf(TypeId item, Func<TypeId, Shape> shapeOf) => RoomOf(item, shapeOf) is { } room && room.Size % 4 == 0 ? room.Size / 4 : null;

    // The byte at which a part of a value starts; null where it is not the same one on every machine.
    public static int? PlaceOf(List<Part> parts, int part, Func<TypeId, Shape> shapeOf) =>
        RoomOfParts(parts.Take(part), shapeOf) is { } before && RoomOf(parts[part].Type, shapeOf) is { } room ? Next(before.Size, room.Align) : null;

    // null for a value with something else in it.
    static Room? RoomOf(TypeId type, Func<TypeId, Shape> shapeOf) => shapeOf(type) switch
    {
        Plain x => x switch
        {
            Plain.Bool or Plain.Byte => new Room(1, 1),
            Plain.Int or Plain.Float => new Room(4, 4),
            Plain.None or Plain.Long or Plain.Double or Plain.String => null,
        },
        EnumShape => new Room(4, 4),
        MaybeShape x => RoomOf(x.Of, shapeOf) is { } room ? new Room(Next(There + room.Size, 4), 4) : null,
        // A struct in C has at least one member
        ValueShape x => RoomOfParts(x.Parts, shapeOf) is { } room ? new Room(Next(Math.Max(room.Size, 1), room.Align), room.Align) : null,
        UnionShape or ClassShape or InterfaceShape or ListShape or FuncShape => null,
    };

    // The parts one behind the other, without what is left free behind the last one.
    static Room? RoomOfParts(List<Part> parts, Func<TypeId, Shape> shapeOf)
    {
        var all = new Room(0, 1);
        foreach (var part in parts)
        {
            if (RoomOf(part.Type, shapeOf) is not { } room) return null;
            all = new Room(Next(all.Size, room.Align) + room.Size, Math.Max(all.Align, room.Align));
        }
        return all;
    }

    static int Next(int place, int align) => (place + align - 1) / align * align;
}

record struct Room(int Size, int Align); // in bytes
