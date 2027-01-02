using Il;
using Shapes;

namespace Split;

// What is known about a value while a body is gone through.
//   Once    the CPU knows it before the draw: the number of an expression in HostCode. When is the condition under which it may be calculated
//   Later   one number that differs from corner to corner or from pixel to pixel: an expression of the stage
//   Parts   a value with parts, each of them for itself
//   OneOf   a union or a T?: which case it is, and what each case holds (null for a case without parts, and for an object that is known not to be there)
//   Row     something in an item of a list that the CPU has, when only the GPU knows which item, and the numbers of an item go over one by one
//   Stored  the same, when the items go over as they lie in memory
//   Own     a list that the function makes itself and that the stage holds: each number of an item is a local with a place for every item. Two names for
//           one list hold the same locals, so what is set through one of them is read through the other
//   Inner   a list that is an item of a list of the GPU: the number in the buffer where its first item starts, and how many items it has, which
//           the CPU knows
//   Fun     a function that is handed over
union Held(Once, Later, Parts, OneOf, Row, Stored, Own, Inner, Fun);
record struct Once(int Node, int When);
record struct Later(Expression Of);
record struct Parts(List<Held> Of, TypeId Type);
record struct OneOf(Held Case, List<Held?> Of, TypeId Type);
record struct Row(int List, Expression At, int Path, int When, TypeId Type);
record struct Stored(Expression At, int Place, TypeId Type); // At is the word where the item starts, Place a byte in it
record struct Own(Held Item, int Count, TypeId Type);
record struct Inner(int Buffer, Expression Start, Held Count, TypeId Type);
record struct Fun(int Function, List<Held> Keeps);

enum StageKind { Corners, Pixels, Items }

// What the GPU runs for each corner, for each pixel, or for each item of a list that it calculates. The first local is the words that the CPU sent: one
// list of float, in which an int stands as the float of its bits. First come the slots, one word each, and behind them the lists.
// Corners and pixels read their slots as the parts of the first local, and the lists as its items: the slots are a block of their own that a draw
// hands over as hand-written shaders get their numbers, four in a row and filled up with zeros, and only a stage with lists has the words as a buffer.
// Items read the slots as the first items.
// For corners the number of the corner and the number of the one of many follow, for pixels the numbers that come mixed and those that come as they
// are, for items the number of the item.
// A local holds one number, or the four of a Vec4. One that IsOnce gets its value once, before all that read it. One with Places holds so many numbers,
// which are read and set as the items of a list, always at a place that is there.
// Each stage has words, lists and textures of its own, and is made without the other one: what a corner passes on are the numbers of its type in the
// order of the type, whatever calculated them. So any corners go with any pixels of the same type, what changes in one of them leaves the other one
// as it is, and two draws whose pixels do the same have the same shader for them.
class Stage
{
    public const int Group = 64; // how many items run together, and how many of these groups stand in a row; the library has the same numbers
    public const int Row = 65535;

    public required StageKind Kind;
    public bool IsForCorners() => Kind == StageKind.Corners;
    public bool IsForItems() => Kind == StageKind.Items;
    public List<int> Slots = []; // the nodes that go over, in their order in the words
    public List<Listed> Sent = [];
    public List<int> Textures = [];
    public List<int> Lists = []; // the nodes with the buffers of the lists of the GPU that it reads
    public List<StageLocal> Locals = [];
    public List<Statement> Body = [];
    public List<Expression> Mixed = []; // of a corner, for the pixels
    public List<Expression> Whole = [];
    public List<Expression> Result = []; // where the corner is, the color for each target that the pixel writes, or the numbers of an item
    public Expression? IsDrawn = null; // of a pixel, or whether an item is there; null: always
    public Expression? Depth = null; // of a pixel that does not lie on its triangle
    public Expression? Count = null; // of items: how many there are to calculate
    public Expression? Most = null; // of items that are not all there: how many have room
    public int Each = 0; // of items that are lists: how many items each of them has

    // Whether it is one of the words that the CPU sent, and not an item of a list that the stage holds.
    public static bool IsWord(LoadItem form) => form.List is LoadLocal x && x.Local == 0;

    // How many rows of four the block of the slots has.
    public int Block() => IsForItems() ? 0 : (Slots.Count + 3) / 4;

    // Whether the words are declared as a buffer, which is so in every form. The lists of the GPU stand behind them. Corners and pixels read only the
    // lists that were sent there.
    public bool HasWords() => IsForItems() ? Slots.Count > 0 || Lists.Count > 0 : Sent.Count > 0;

    // The names of what it reads, in its text and where the CPU binds it. The engine makes the same ones from the first line of the text
    // (reflect_tcs_stage in src/shader.cpp).
    public string WordsName() => $"{Whose()}_words";
    public string SlotsName() => $"{Whose()}_slots";
    public string TextureName(int number) => $"{Whose()}_texture_{number}";
    public string ListName(int number) => $"{Whose()}_list_{number}";
    string Whose() => Kind switch { StageKind.Corners => "corner", StageKind.Pixels => "pixel", StageKind.Items => "item" };
}
record struct StageLocal(TypeId Type, bool IsOnce, int? Places = null);

// A list that the GPU reads at a place that it calculates. Either all of its memory goes over as it lies, or only what the GPU reads of an item: the
// columns, as nodes over Item. ListOf in Cutter.cs says which.
class Listed
{
    public required int List; // node
    public required int Start; // local of the host: the word at which it starts
    public required int? Memory; // how many words an item has in memory; null for a list with columns
    public int Item = -1; // local of the host, for the columns
    public List<int> Columns = [];
    public int Words() => Memory ?? Columns.Count;
}
