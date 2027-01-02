// A tree of boxes around the triangles, so that a ray does not have to ask each of them. Rays.cs sends the rays through it.
//
// The GPU builds it. Nothing here writes to a place of its choice: each item of a list is a function of its number and of the lists before it.
// So the triangles are sorted by merging, and each node finds out by itself which triangles are under it.
// The GPU keeps a list as long as what it is made from stays the same, so a scene that stands still costs nothing here.
using Lub;
using TinySystem;

record struct Box(Vec3 Low, Vec3 High)
{
    // Nothing is in it.
    public static readonly Box Empty = new Box(Vec3.Splat(1e30f), Vec3.Splat(-1e30f));

    public Box With(Box other) => new Box(Low.Min(other.Low), High.Max(other.High));
    public static Box Of(Vec3 a, Vec3 b, Vec3 c) => new Box(a.Min(b).Min(c), a.Max(b).Max(c));
}

// A triangle, and where it is on a curve that fills the whole scene. What is near on the curve is near in the scene.
record struct Coded(int Code, int Triangle);

// A triangle as the rays ask for it, in the order of the curve. HasNext says that the one after it has the same code.
record struct Face(Vec3 A, Vec3 ToB, Vec3 ToC, int Triangle, bool HasNext);

// Under a node are the faces from First to Last. Those up to Middle are on its left side.
// Left and Right are the numbers of its children. ~n, which is below 0, is no node but the n-th face and those with the same code.
record struct Link(int First, int Middle, int Last, int Left, int Right);

// What a ray needs of a node: its children, and the box around each.
record struct Node(Box LeftBox, Box RightBox, int Left, int Right);

// The last node is the root.
record struct Tree(GpuList<Node> Nodes, GpuList<Face> Faces);

static class Trees
{
    // So many levels of boxes are calculated in one list. With fewer there are more lists, and with more of them a box has to read more others.
    const int Levels = 5;

    // `shape` are the same triangles, at the places that decide which of them stand together in the tree. They have to be between low and high.
    // Where it is the list of the triangles itself, the tree is always as good as new. Where it is a list that never changes, only the boxes are
    // calculated again when the triangles move, and the rays get slower the farther they go.
    public static Tree Of(string key, GpuList<Triangle> triangles, GpuList<Triangle> shape, Vec3 low, Vec3 high)
    {
        var count = triangles.Most;
        var order = Gpu.Fill($"{key}/codes", count, i => new Coded(CodeOf(shape.At(i), low, high), i));
        for (var run = 1; run < count; run *= 2) order = Gpu.Fill($"{key}/runs of {run * 2}", count, i => Merged(order, run, i));
        var links = Gpu.Fill($"{key}/links", count, i => LinkOf(order, i));
        var faces = Gpu.Fill($"{key}/faces", count, i => FaceOf(triangles, order, i));

        // The boxes around 1, 2, 4, 8 ... faces that follow each other. Box 1 is around all, 2 and 3 are around its halves, 2n and 2n + 1 around those of n,
        // and at the end there is one for each face.
        var leaves = 1;
        while (leaves < count) leaves *= 2;
        var known = Math.Max(leaves >> Levels, 1);
        var boxes = Gpu.Fill($"{key}/boxes from {known}", leaves * 2, i => BoxFrom(at => BoxOf(faces, at - leaves), leaves, known, i));
        while (known > 1)
        {
            var (below, lowest) = (boxes, known);
            known = Math.Max(known >> Levels, 1);
            boxes = Gpu.Fill($"{key}/boxes from {known}", leaves * 2, i => BoxFrom(at => below.At(at), lowest, known, i));
        }
        return new Tree(Gpu.Fill($"{key}/nodes", count, i => NodeOf(links.At(i), boxes, leaves)), faces);
    }

    // ---- The order

    // The bits of x, y and z take turns. The curve goes through one half of the scene before the other, and the same in each half.
    static int CodeOf(Triangle t, Vec3 low, Vec3 high)
    {
        var box = Box.Of(t.A.At, t.B.At, t.C.At);
        var at = ((box.Low + box.High) * 0.5f - low) / (high - low) * 1023;
        return Spread((int)at.X) | Spread((int)at.Y) << 1 | Spread((int)at.Z) << 2;
    }

    // Two empty bits between each of the 10 bits of x.
    static int Spread(int x)
    {
        var halves = (x | x << 16) & 0x030000FF;
        var fours = (halves | halves << 8) & 0x0300F00F;
        var pairs = (fours | fours << 4) & 0x030C30C3;
        return (pairs | pairs << 2) & 0x09249249;
    }

    // `from` is sorted in runs of a length. This is the i-th item when every two of them become one: a search finds how many of the items before it
    // come from the first of the two.
    static Coded Merged(GpuList<Coded> from, int run, int i)
    {
        var start = i / (run * 2) * (run * 2);
        var inFirst = Math.Min(run, from.Most - start);
        var inSecond = Math.Clamp(from.Most - start - run, 0, run);
        var before = i - start;
        var low = Math.Max(before - inSecond, 0);
        var high = Math.Min(before, inFirst);
        while (low < high)
        {
            var middle = low + high >> 1;
            if (from.At(start + middle).Code <= from.At(start + inFirst + before - 1 - middle).Code) low = middle + 1;
            else high = middle;
        }
        var first = from.At(start + low);
        var second = from.At(start + inFirst + before - low);
        return low < inFirst && (before - low >= inSecond || first.Code <= second.Code) ? first : second;
    }

    static Face FaceOf(GpuList<Triangle> triangles, GpuList<Coded> order, int i)
    {
        var here = order.At(i);
        var t = triangles.At(here.Triangle);
        return new Face(t.A.At, t.B.At - t.A.At, t.C.At - t.A.At, here.Triangle, i + 1 < order.Most && order.At(i + 1).Code == here.Code);
    }

    // ---- The nodes

    // How many bits the codes of two faces have in common, from the highest on. Those of the same code count on with the bits of their numbers.
    static int Shared(GpuList<Coded> order, int a, int b)
    {
        if (b < 0 || b >= order.Most) return -1;
        var apart = order.At(a).Code ^ order.At(b).Code;
        return apart != 0 ? 31 - HighestBit(apart) : 63 - HighestBit(a ^ b);
    }

    // A float holds its highest bit as the exponent. Without the bit under it, a large int does not round up to the next one.
    static int HighestBit(int x) => (Bits.OfFloat(x & ~(x >> 1)) >>> 23) - 127;

    // The farthest face from `from` on, forward (1) or back (-1), that has more than so many bits in common with it.
    static int Reach(GpuList<Coded> order, int from, int way, int shared)
    {
        var step = 1;
        while (Shared(order, from, from + step * way) > shared) step *= 2;
        var far = 0;
        for (var more = step >> 1; more > 0; more >>= 1)
            if (Shared(order, from, from + (far + more) * way) > shared) far += more;
        return from + far * way;
    }

    // Node i is the one whose left side ends at face i. Around it are the faces that have more in common with i, or with i + 1, than the two with each other.
    static Link LinkOf(GpuList<Coded> order, int i)
    {
        var end = order.Most - 1;
        // No left side ends at the last face, so its place is free for the root. There the rays find it
        if (i == end) return LinkBetween(order, 0, MiddleOf(order, 0, end), end);
        var shared = Shared(order, i, i + 1);
        return LinkBetween(order, Reach(order, i, -1, shared), i, Reach(order, i + 1, 1, shared));
    }

    static Link LinkBetween(GpuList<Coded> order, int first, int middle, int last) =>
        new Link(first, middle, last, ChildOf(order, first, middle), ChildOf(order, middle + 1, last));

    static int ChildOf(GpuList<Coded> order, int first, int last) =>
        order.At(first).Code == order.At(last).Code ? ~first : MiddleOf(order, first, last);

    static int MiddleOf(GpuList<Coded> order, int first, int last) => Reach(order, first, 1, Shared(order, first, last));

    static Node NodeOf(Link link, GpuList<Box> boxes, int leaves) => new Node(
        Around(boxes, leaves, link.First, link.Middle), Around(boxes, leaves, link.Middle + 1, link.Last), link.Left, link.Right);

    // ---- The boxes

    static Box BoxOf(GpuList<Face> faces, int i)
    {
        if (i >= faces.Most) return Box.Empty;
        var face = faces.At(i);
        return Box.Of(face.A, face.A + face.ToB, face.A + face.ToC);
    }

    // Box i, where `below` answers the boxes from `lowest` on. Those before `highest` have to wait for the next list.
    static Box BoxFrom(Func<int, Box> below, int lowest, int highest, int i)
    {
        if (i < highest) return Box.Empty;
        var (first, many) = (i, 1);
        while (first < lowest)
        {
            first *= 2;
            many *= 2;
        }
        var box = Box.Empty;
        for (var k = 0; k < many; k++) box = box.With(below(first + k));
        return box;
    }

    // The box around the faces from first to last, out of as few boxes as it takes.
    static Box Around(GpuList<Box> boxes, int leaves, int first, int last)
    {
        var box = Box.Empty;
        var (from, to) = (first + leaves, last + leaves);
        while (from <= to)
        {
            if ((from & 1) == 1) box = box.With(boxes.At(from));
            if ((to & 1) == 0) box = box.With(boxes.At(to));
            from = from + 1 >> 1;
            to = to - 1 >> 1;
        }
        return box;
    }
}
