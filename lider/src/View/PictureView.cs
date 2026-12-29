// The small picture of a vector or a rotation, with the arrows and the rings that change it.
// A vector goes from 0 to its end, where an arrow for each of its numbers stands. The end stays in the middle and the rest moves, so the hand that let go finds the arrow where it was.
// A rotation is what it does to a box, inside of the rings that turn it.
using Lub;
using Lubx;

namespace LiderCore;

// What the hand can take in the picture: the arrow or the ring of an axis, as the ends of short lines, and which of these lines lie behind what the ring turns
class Handle
{
    public List<Vec2> Line = [];
    public List<bool> Behind = [];
}

class PictureView
{
    public const float Px = 150;
    // An arrow, the ground around a vector, and the letter behind an arrow
    const float ArrowPx = 32;
    const float GroundPx = 20;
    const float LetterPx = 14;
    // How far beside a handle the mouse still takes it
    const float NearPx = 8;

    // The colors and names of x, y and z. A rotation around something else has no color
    static readonly List<Color> AxisInks = [new Color(1.0f, 0.36f, 0.36f), new Color(0.42f, 0.88f, 0.42f), new Color(0.38f, 0.60f, 1.0f), Theme.Ink];
    static readonly List<string> AxisNames = ["x", "y", "z", ""];

    public List<Handle> Handles = [];
    Vec2 middle = new Vec2(0, 0);
    // Px for 1 as it is seen now (0: it was not seen yet), which follows what would fill the picture
    float zoom = 0;
    // Where on its ring the pull began (radians), and that point of a hand that went on from there
    float began = 0;

    // What lies behind the box
    SpriteBatch behind = new SpriteBatch { Key = "lider_behind", LogicalW = 1, LogicalH = 1 };
    Atlas ink = new Atlas { Key = "lider_ink" };

    public static Color InkOf(int axis) => AxisInks[axis];
    public static string NameOf(int axis) => AxisNames[axis];

    // Another value was opened
    public void Clear()
    {
        Handles = [];
        zoom = 0;
    }

    // Outside of the pass to the display. at is where the picture is
    public void Place(PixelRect at, OpenValue value, Pull? pull, float dt)
    {
        middle = new Vec2(at.X + at.W * 0.5f, at.Y + at.H * 0.5f);
        Handles = [];
        if (value.Kind == ValueKind.Vector)
        {
            // A pull has room for both ends of it, and never comes closer than where it began
            var v = value.Vector();
            var taken = TakenOf(value, pull);
            var fit = SmallPicture.FitFor(Math.Max(taken.Length(), Math.Max(v.Length(), (v - taken).Length())), value.PictureDigits);
            zoom = zoom <= 0 || fit < zoom ? fit : zoom + (fit - zoom) * (1 - Math.Pow(0.8f, dt * 60));
            var look = LookAt(v);
            for (var axis = 0; axis < 3; axis++)
                Handles.Add(new Handle { Line = [look.At(v), look.At(v + SmallPicture.AxisOf(axis) * (ArrowPx / zoom))] });
            return;
        }
        for (var ring = 0; ring < (value.Turn != null ? 3 : 1); ring++)
        {
            var handle = new Handle { };
            for (var i = 0; i <= 64; i++)
            {
                var p = OnRing(value.AxisAt(ring), i * 2 * Math.PI / 64);
                handle.Line.Add(RingLook().At(p));
                handle.Behind.Add(SmallPicture.Away(p) > 0);
            }
            Handles.Add(handle);
        }
    }

    // Where the vector was when the pull began
    static Vec3 TakenOf(OpenValue value, Pull? pull) => pull is { } now ? now.Was.VectorAt(value.First) : value.Vector();

    // The end of the vector is in the middle
    SmallPicture LookAt(Vec3 v) => new SmallPicture(middle - new SmallPicture(new Vec2(0, 0), zoom).At(v), zoom);
    SmallPicture RingLook() => new SmallPicture(middle, 1);

    // The point of a ring around the axis to which an angle leads
    static Vec3 OnRing(Vec3 axis, float angle)
    {
        var side = Math.Abs(axis.Y) < 0.9f ? new Vec3(0, 1, 0) : new Vec3(1, 0, 0);
        var u = axis.Cross(side).Normalize();
        return (u * Math.Cos(angle) + axis.Cross(u) * Math.Sin(angle)) * SmallPicture.RingPx;
    }

    // ---- The mouse

    // The handle at the point (null if there is none so near)
    public int? At(Vec2 at)
    {
        var best = NearPx;
        int? found = null;
        for (var i = 0; i < Handles.Count; i++)
            for (var k = 0; k + 1 < Handles[i].Line.Count; k++)
            {
                // Where two rings cross, the one in front is meant
                var away = AwayFrom(at, Handles[i].Line[k], Handles[i].Line[k + 1]) + (Handles[i].Behind.Count > 0 && Handles[i].Behind[k] ? 3 : 0);
                if (away >= best)
                    continue;
                best = away;
                found = i;
            }
        return found;
    }

    static float AwayFrom(Vec2 p, Vec2 a, Vec2 b)
    {
        var d = b - a;
        var t = d.LengthSq() > 0 ? Math.Clamp((p - a).Dot(d) / d.LengthSq(), 0, 1) : 0;
        return (p - a - d * t).Length();
    }

    // The hand takes ring nth at the point
    public RingHand Take(int nth, Vec2 at)
    {
        var ring = Handles[nth].Line;
        var nearest = 0;
        for (var i = 1; i + 1 < ring.Count; i++)
            if (AwayFrom(at, ring[i], ring[i + 1]) < AwayFrom(at, ring[nearest], ring[nearest + 1]))
                nearest = i;
        began = nearest * 2 * Math.PI / (ring.Count - 1);
        return new RingHand { Way = (ring[nearest + 1] - ring[nearest]).Normalize() };
    }

    // ---- The picture

    public void Ensure(float w, float h)
    {
        if (ink.W == 0)
            ink.SetPixels(1, 1, Lists.Repeat((byte)255, 4));
        behind.Ensure();
        behind.LogicalW = (int)w;
        behind.LogicalH = (int)h;
    }

    // lit is the handle that is pulled, or that the mouse is on
    public void Draw(Canvas on, SpriteBatch batch, MonoText text, OpenValue value, Pull? pull, int? lit)
    {
        Quad3d.Round(on, new Color(0.022f, 0.028f, 0.065f), middle.X, middle.Y, 1, Px, Px, 4, 0);
        if (value.Kind == ValueKind.Vector)
            DrawVector(batch, text, value, pull, lit);
        else
            DrawRotation(on, batch, value, lit, pull != null && lit != null);
    }

    // Brighter if it is lit, and pale while another one is pulled
    static Color Lit(Color ink, bool isLit, bool isHeld) =>
        isLit ? new Color(Math.Min(1, ink.R + 0.25f), Math.Min(1, ink.G + 0.25f), Math.Min(1, ink.B + 0.25f)) : isHeld ? ink with { A = 0.4f } : ink;

    void Stroke(SpriteBatch batch, Vec2 a, Vec2 b, float width, Color color)
    {
        var way = b - a;
        var middle = (a + b) * 0.5f;
        if (way.LengthSq() > 0)
            batch.SpriteFacing(ink, new Rect(0, 0, 1, 1), middle.X, middle.Y, way.Length() + width * 0.5f, width, way.Normalize(), color);
    }

    // The lines of the ground are 1, 2 or 5 times a power of ten apart, and at least 12 px
    static float StepOf(float zoom)
    {
        var step = 0.0001f;
        while (step * 10 * zoom < 12)
            step *= 10;
        return step * zoom >= 12 ? step : step * 2 * zoom >= 12 ? step * 2 : step * 5 * zoom >= 12 ? step * 5 : step * 10;
    }

    void DrawVector(SpriteBatch batch, MonoText text, OpenValue value, Pull? pull, int? lit)
    {
        var v = value.Vector();
        var look = LookAt(v);
        var around = Vec3.Splat(GroundPx / zoom);
        var low = v.Min(new Vec3(0, 0, 0)) - around;
        var high = v.Max(new Vec3(0, 0, 0)) + around;
        var step = StepOf(zoom);
        var thin = new Color(1, 1, 1, 0.10f);
        for (var i = Math.Ceiling(low.X / step); i <= high.X / step; i++)
            Stroke(batch, look.At(new Vec3(i * step, 0, low.Z)), look.At(new Vec3(i * step, 0, high.Z)), 1, thin);
        for (var i = Math.Ceiling(low.Z / step); i <= high.Z / step; i++)
            Stroke(batch, look.At(new Vec3(low.X, 0, i * step)), look.At(new Vec3(high.X, 0, i * step)), 1, thin);
        for (var axis = 0; axis < 3; axis++)
            Stroke(batch, look.At(low * SmallPicture.AxisOf(axis)), look.At(high * SmallPicture.AxisOf(axis)), 1.2f, InkOf(axis) with { A = 0.35f });

        // Down to the ground, and from there to the axes: how far away its end is
        var tip = look.At(v);
        var foot = look.At(new Vec3(v.X, 0, v.Z));
        var aid = new Color(1, 1, 1, 0.38f);
        Stroke(batch, tip, foot, 1, aid);
        Stroke(batch, foot, look.At(new Vec3(v.X, 0, 0)), 1, aid);
        Stroke(batch, foot, look.At(new Vec3(0, 0, v.Z)), 1, aid);
        Stroke(batch, look.At(new Vec3(0, 0, 0)), tip, 2.5f, Theme.Ink);
        if (pull != null)
        {
            var from = look.At(TakenOf(value, pull));
            Stroke(batch, from, tip, 1.5f, Theme.Muted);
            batch.Disc(from.X, from.Y, 3, Theme.Muted);
        }
        for (var axis = 0; axis < 3; axis++)
        {
            var color = Lit(InkOf(axis), lit == axis, pull != null && lit != null);
            DrawArrow(batch, Handles[axis].Line[0], Handles[axis].Line[1], lit == axis, color);
            var way = (Handles[axis].Line[1] - tip).Normalize();
            var letter = Handles[axis].Line[1] + way * LetterPx;
            text.Draw(batch, NameOf(axis), letter.X - text.CellW * 0.5f, letter.Y - 9, color);
        }
        batch.Disc(tip.X, tip.Y, 3.5f, Theme.Ink);
    }

    void DrawArrow(SpriteBatch batch, Vec2 a, Vec2 b, bool isLit, Color color)
    {
        Stroke(batch, a, b, isLit ? 4.5f : 3, color);
        var way = (b - a).Normalize();
        var across = new Vec2(-way.Y, way.X);
        // The head: slices that get shorter
        for (var k = 0; k < 7; k++)
        {
            var half = (7 - k) * 0.8f + (isLit ? 1 : 0);
            var p = b + way * (k * 1.4f - 2);
            Stroke(batch, p + across * half, p - across * half, 1.8f, color);
        }
    }

    void DrawRotation(Canvas on, SpriteBatch batch, OpenValue value, int? lit, bool isHeld)
    {
        var isOne = value.Turn == null;
        behind.Begin();
        for (var i = 0; i < Handles.Count; i++)
            DrawRing(behind, i, true, lit == i, InkOfRing(value, i, lit, isHeld));
        if (isOne)
        {
            var axis = value.AxisAt(0) * SmallPicture.RingPx;
            Stroke(behind, RingLook().At(-axis), RingLook().At(axis), 1.2f, InkOfRing(value, 0, lit, isHeld) with { A = 0.5f });
        }
        var turn = value.Turn is { } rings ? rings.Now : Quat.FromAxisAngle(value.AxisAt(0), (float)value.Dials[0].Value);
        DrawWays(behind, turn, true);
        behind.Flush();
        DrawBox(on, turn);
        DrawWays(batch, turn, false);
        for (var i = 0; i < Handles.Count; i++)
            DrawRing(batch, i, false, lit == i, InkOfRing(value, i, lit, isHeld));

        // Where it began to turn, and where that is now: of one ring from its 0, of three from where the one that is pulled was taken
        if (!isOne && !isHeld)
            return;
        var nth = isOne ? 0 : lit ?? 0;
        var first = isOne ? 0 : began;
        var from = RingLook().At(OnRing(value.AxisAt(nth), first));
        var to = RingLook().At(OnRing(value.AxisAt(nth), first + (value.Turn is { } pulled ? pulled.Turned : (float)value.Dials[0].Value)));
        batch.Disc(from.X, from.Y, 3, Theme.Muted);
        batch.Disc(to.X, to.Y, lit == nth ? 6.5f : 5, InkOfRing(value, nth, lit, isHeld));
    }

    static Color InkOfRing(OpenValue value, int nth, int? lit, bool isHeld)
    {
        var axis = value.AxisAt(nth);
        var name = Math.Abs(axis.X) > 0.999f ? 0 : Math.Abs(axis.Y) > 0.999f ? 1 : Math.Abs(axis.Z) > 0.999f ? 2 : 3;
        return Lit(InkOf(name), lit == nth, isHeld);
    }

    // The half of the ring that is behind what it turns, or the one in front of it
    void DrawRing(SpriteBatch batch, int nth, bool isBehind, bool isLit, Color color)
    {
        var ring = Handles[nth];
        for (var k = 0; k + 1 < ring.Line.Count; k++)
            if (ring.Behind[k] == isBehind)
                Stroke(batch, ring.Line[k], ring.Line[k + 1], isBehind ? 1.5f : isLit ? 4 : 2.5f, isBehind ? color with { A = color.A * 0.4f } : color);
    }

    // Half of the box along its x, y and z: flat, and longest along z
    static readonly List<float> BoxHalf = [20, 9, 29];

    void DrawBox(Canvas on, Quat turn)
    {
        var look = RingLook();
        for (var axis = 0; axis < 3; axis++)
            for (var side = -1; side <= 1; side += 2)
            {
                var n = turn * SmallPicture.AxisOf(axis) * side;
                if (SmallPicture.Away(n) >= 0)
                    continue;
                var c = look.At(n * BoxHalf[axis]);
                var u = (look.At(turn * SmallPicture.AxisOf((axis + 1) % 3) * BoxHalf[(axis + 1) % 3]) - middle) * 2;
                var v = (look.At(turn * SmallPicture.AxisOf((axis + 2) % 3) * BoxHalf[(axis + 2) % 3]) - middle) * 2;
                // A quad that is seen from its back is not drawn
                if (u.X * v.Y - u.Y * v.X < 0)
                    v = -v;
                var light = 0.42f + 0.58f * Math.Max(0, n.Dot(new Vec3(-0.40f, 0.80f, -0.45f)));
                Quad3d.Solid(on, new Mat4(u.X, v.X, 0, c.X, u.Y, v.Y, 0, c.Y, 0, 0, 1, 0, 0, 0, 0, 1), new Color(0.72f * light, 0.76f * light, 0.90f * light));
            }
    }

    // The ways that x, y and z of the box go, as far as they are behind it or in front of it
    void DrawWays(SpriteBatch batch, Quat turn, bool isBehind)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            var way = turn * SmallPicture.AxisOf(axis);
            if (SmallPicture.Away(way) > 0 == isBehind)
                Stroke(batch, RingLook().At(way * BoxHalf[axis]), RingLook().At(way * (BoxHalf[axis] + 16)), 3, InkOf(axis));
        }
    }
}
