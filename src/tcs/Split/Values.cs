using Il;
using Shapes;

namespace Split;

// What is known about a value while a body is gone through.
//   Once    the CPU knows it before the draw: the number of an expression in HostCode. When is the condition under which it may be calculated
//   Later   one number that differs from corner to corner or from pixel to pixel: an expression of the stage
//   Parts   a value with parts, each of them for itself
//   OneOf   a union or a T?: which case it is, and what each case holds (null for a case without parts, and for an object that is known not to be there)
//   Row     something in an item of a list that the CPU has, when only the GPU knows which item
//   Fun     a function that is handed over
union Held(Once, Later, Parts, OneOf, Row, Fun);
record struct Once(int Node, int When);
record struct Later(Expression Of);
record struct Parts(List<Held> Of, TypeId Type);
record struct OneOf(Held Case, List<Held?> Of, TypeId Type);
record struct Row(int List, Expression At, int Path, int When, TypeId Type);
record struct Fun(int Function, List<Held> Keeps);

// What the GPU runs for each corner or for each pixel. The first local is the words that the CPU sent. For corners the number of the corner and the
// number of the one of many follow, for pixels the numbers that come mixed and those that come as they are.
// A local holds one number, or the four of a Vec4. One that IsOnce gets its value once, before all that read it.
// Each stage has words, lists and textures of its own. So what changes in one of them leaves the other one as it is, and two draws whose pixels do
// the same have the same shader for them.
class Stage
{
    public required bool IsForCorners;
    public List<int> Slots = []; // the nodes that go over, in their order in the words
    public List<Listed> Sent = [];
    public List<int> Textures = [];
    public List<StageLocal> Locals = [];
    public List<Statement> Body = [];
    public List<Expression> Mixed = []; // of a corner, for the pixels
    public List<Expression> Whole = [];
    public List<Expression> Result = []; // where the corner is, or the color
    public Expression? IsDrawn = null; // of a pixel; null: always
    public Expression? Depth = null; // of a pixel that does not lie on its triangle
}
record struct StageLocal(TypeId Type, bool IsOnce);

// A list that the GPU reads at a place that it calculates. Only what it reads of an item goes over: the columns, as nodes over Item.
class Listed
{
    public required int List; // node
    public required int Item; // local of the host
    public required int Start; // local of the host: the row in the words at which it starts
    public List<int> Columns = [];
}
