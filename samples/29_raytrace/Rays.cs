// Sends rays through the tree of Tree.cs.
using Lub;

// The nodes that a ray still has to go to. S0 is the next one. A code has 30 bits, and the children of a node differ in one of them, so there are never more.
record struct Stack(
    int S0, int S1, int S2, int S3, int S4, int S5, int S6, int S7, int S8, int S9,
    int S10, int S11, int S12, int S13, int S14, int S15, int S16, int S17, int S18, int S19,
    int S20, int S21, int S22, int S23, int S24, int S25, int S26, int S27, int S28, int S29)
{
    public static readonly Stack Empty = new Stack(0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public Stack With(int next) => new Stack(
        next, S0, S1, S2, S3, S4, S5, S6, S7, S8,
        S9, S10, S11, S12, S13, S14, S15, S16, S17, S18,
        S19, S20, S21, S22, S23, S24, S25, S26, S27, S28);

    public Stack Less() => new Stack(
        S1, S2, S3, S4, S5, S6, S7, S8, S9, S10,
        S11, S12, S13, S14, S15, S16, S17, S18, S19, S20,
        S21, S22, S23, S24, S25, S26, S27, S28, S29, 0);
}

// Where a ray goes through the plane of a triangle: how far away, and how much of B and of C is there. A has the rest.
record struct Crossing(float Far, float B, float C)
{
    public static Crossing Of(Ray ray, Vec3 a, Vec3 toB, Vec3 toC)
    {
        var across = ray.Dir.Cross(toC);
        var over = 1 / toB.Dot(across);
        var from = ray.Origin - a;
        var along = from.Cross(toB);
        return new Crossing(toC.Dot(along) * over, from.Dot(across) * over, ray.Dir.Dot(along) * over);
    }

    // Where the ray runs along the plane, the numbers are none, and this is false.
    public bool IsInside() => B >= 0 && C >= 0 && B + C <= 1;
}

static class Rays
{
    const float Endless = 1e30f;

    // No ray takes so many steps. But if an edit makes a ray go around in circles, this ends it: a GPU that never comes to an end takes the whole screen with it.
    const int MostSteps = 4096;

    // The number of the first triangle on the way of the ray, or -1.
    public static int Hit(Tree tree, Ray ray) => Walk(tree, ray, false);

    // Whether any triangle is on the way.
    public static bool IsBlocked(Tree tree, Ray ray) => Walk(tree, ray, true) >= 0;

    static int Walk(Tree tree, Ray ray, bool isAnyEnough)
    {
        var over = Vec3.One / ray.Dir;
        var (hit, far) = (-1, Endless);
        var at = tree.Nodes.Most - 1;
        var (stack, waiting) = (Stack.Empty, 0);
        for (var step = 0; step < MostSteps; step++)
        {
            // One node or one face in each step. The GPU lets the rays next to each other take their steps together, and this keeps most of them busy
            var isDone = true;
            if (at < 0)
            {
                var face = tree.Faces.At(~at);
                var crossing = Crossing.Of(ray, face.A, face.ToB, face.ToC);
                if (crossing.IsInside() && crossing.Far > 0 && crossing.Far < far)
                {
                    if (isAnyEnough) return face.Triangle;
                    hit = face.Triangle;
                    far = crossing.Far;
                }
                if (face.HasNext)
                {
                    at--;
                    isDone = false;
                }
            }
            else
            {
                var node = tree.Nodes.At(at);
                var left = Entry(node.LeftBox, ray, over, far);
                var right = Entry(node.RightBox, ray, over, far);
                if (left < Endless && right < Endless)
                {
                    stack = stack.With(left <= right ? node.Right : node.Left);
                    waiting++;
                }
                if (left < Endless || right < Endless)
                {
                    at = left <= right ? node.Left : node.Right;
                    isDone = false;
                }
            }
            if (!isDone) continue;
            if (waiting == 0) break;
            at = stack.S0;
            stack = stack.Less();
            waiting--;
        }
        return hit;
    }

    // How far away the ray comes into the box, or Endless where it does not come in before `far`.
    static float Entry(Box box, Ray ray, Vec3 over, float far)
    {
        var a = (box.Low - ray.Origin) * over;
        var b = (box.High - ray.Origin) * over;
        var (near, back) = (a.Min(b), a.Max(b));
        var first = Math.Max(Math.Max(near.X, near.Y), Math.Max(near.Z, 0));
        var last = Math.Min(Math.Min(back.X, back.Y), Math.Min(back.Z, far));
        return first <= last ? first : Endless;
    }
}
