namespace Lubx;

using Lub;
using TinySystem;

/// 形を置く場所。`Sdf` と同じ語彙で、形を「場所を受け取って、面までの距離を返す関数」として書く。
/// 場所を動かす語 (`Move`、`Rotate`、`MirrorX` など) は形の前に、できた形に効く語 (`Smin`、`Round`、`Paint` など) は後ろに書く。
///
/// ```
/// static SdfSurface Snowman(SdfPoint p)
/// {
///     var body = p.Move(new Vec3(0, -0.42f, 0)).Sphere(0.72f);
///     var head = p.Move(new Vec3(0, 0.48f, 0)).Sphere(0.46f);
///     return body.Smin(head, 0.22f).Paint(Color.Hex(0xC05030));
/// }
/// ```
///
/// 同じ関数を、CPU は `Snowman(new SdfPoint(at)).Distance` と呼んで当たりを調べ、GPU は `SdfMarch` で画素ごとに光線を進めて描く。
/// 語の意味と引数は `Sdf` と同じである。
///
/// 光線は、面までの距離だけ一度に進む。ところが `Twist` や `Pipe` のように、本当の距離より大きく答える語がある。
/// Steep は、答えが本当の距離の何倍まで大きくなりうるか。Wall は、`Repeat` の隣の区画までの距離で、その向こうの形はまだ見えていない。
/// どちらも語が自分で決めるので、形を書く側は気にしなくてよい。
record struct SdfPoint(Vec3 At, float Steep = 1, float Wall = 1000000, SdfTape? Tape = null)
{
    SdfSurface Bare(float distance, Func<SdfShape> tree) => new SdfSurface(distance, 0, Vec3.Zero, 0, 0, Steep, Wall, Tape is { } tape ? tape.Around(tree()) : null);

    // The tape for a shape that is handed over
    SdfTape? Inner() => Tape != null ? new SdfTape { } : null;

    // Where a turn by k for every unit pulls the place apart: the longest that a step of 1 can become at `far` from the axis
    static float Pulled(float k, float far)
    {
        var by = Math.Abs(k) * far;
        return 0.5f * (by + Math.Sqrt(by * by + 4));
    }

    // ---- 場所を動かす語

    /// ここから置く形を、by だけ動かす。
    public SdfPoint Move(Vec3 by) => this with { At = At - by, Tape = SdfTape.After(Tape, x => x.Move(by)) };

    /// ここから置く形を、axis のまわりに rad ラジアン回す。
    public SdfPoint Rotate(Vec3 axis, float rad)
    {
        var turn = Quat.FromAxisAngle(axis, rad);
        return this with { At = new Vec3(At.Dot(turn * Vec3.Right), At.Dot(turn * Vec3.Up), At.Dot(turn * Vec3.Forward)), Tape = SdfTape.After(Tape, x => x.Rotate(axis, rad)) };
    }

    public SdfPoint MirrorX() => this with { At = new Vec3(Math.Abs(At.X), At.Y, At.Z), Tape = SdfTape.After(Tape, x => x.MirrorX()) };
    public SdfPoint MirrorY() => this with { At = new Vec3(At.X, Math.Abs(At.Y), At.Z), Tape = SdfTape.After(Tape, x => x.MirrorY()) };
    public SdfPoint MirrorZ() => this with { At = new Vec3(At.X, At.Y, Math.Abs(At.Z)), Tape = SdfTape.After(Tape, x => x.MirrorZ()) };

    /// 原点で切り開いて、軸ごとに両側へ by ずつ離す。
    public SdfPoint Elongate(Vec3 by) => this with { At = At - At.Clamp(-by, by), Tape = SdfTape.After(Tape, x => x.Elongate(by)) };

    /// Y 軸のまわりに、高さ 1 ごとに k ラジアンねじる。
    public SdfPoint Twist(float k)
    {
        var (c, s) = (Math.Cos(k * At.Y), Math.Sin(k * At.Y));
        return this with { At = new Vec3(c * At.X - s * At.Z, At.Y, s * At.X + c * At.Z), Steep = Steep * Pulled(k, SdfMath.Length2(At.X, At.Z)), Tape = SdfTape.After(Tape, x => x.Twist(k)) };
    }

    /// X 軸に沿って、長さ 1 ごとに k ラジアン、+Y のほうへ曲げる。
    public SdfPoint Bend(float k)
    {
        var (c, s) = (Math.Cos(k * At.X), Math.Sin(k * At.X));
        return this with { At = new Vec3(c * At.X + s * At.Y, c * At.Y - s * At.X, At.Z), Steep = Steep * Pulled(k, SdfMath.Length2(At.X, At.Y)), Tape = SdfTape.After(Tape, x => x.Bend(k)) };
    }

    /// 間隔 spacing で、軸ごとに両側へ nx、ny、nz 個ずつ並べる。
    public SdfPoint Repeat(Vec3 spacing, int nx, int ny, int nz)
    {
        var at = new Vec3(SdfMath.Repeated(At.X, spacing.X, nx), SdfMath.Repeated(At.Y, spacing.Y, ny), SdfMath.Repeated(At.Z, spacing.Z, nz));
        var wall = Math.Min(SdfMath.ToNext(At.X, at.X, spacing.X, nx), Math.Min(SdfMath.ToNext(At.Y, at.Y, spacing.Y, ny), SdfMath.ToNext(At.Z, at.Z, spacing.Z, nz)));
        return this with { At = at, Wall = Math.Min(Wall, wall / Steep), Tape = SdfTape.After(Tape, x => x.Repeat(spacing, nx, ny, nz)) };
    }

    /// Y 軸のまわりに n 個並べる。
    public SdfPoint PolarRepeat(int n)
    {
        var step = 2 * Math.PI / n;
        var r = SdfMath.Length2(At.X, At.Z);
        var angle = Math.Atan2(At.Z, At.X) + step * 0.5f;
        angle = angle - step * Math.Floor(angle / step) - step * 0.5f;
        // A little more than to the border, so that the ray comes over it
        var wall = n > 1 ? r * Math.Sin(Math.Min(step * 0.5f - Math.Abs(angle), Math.PI * 0.5f)) + r * 0.01f + 0.001f : Wall;
        return this with { At = new Vec3(Math.Cos(angle) * r, At.Y, Math.Sin(angle) * r), Wall = Math.Min(Wall, wall / Steep), Tape = SdfTape.After(Tape, x => x.PolarRepeat(n)) };
    }

    /// z = 0 の切り口を X に o ずらし、Y 軸のまわりに 1 周させる。
    public SdfPoint Revolve(float o) => this with { At = new Vec3(SdfMath.Length2(At.X, At.Z) - o, At.Y, 0), Tape = SdfTape.After(Tape, x => x.Revolve(o)) };

    // ---- 形の前と後の両方に効く語。中に置く形を受け取る

    /// 中の形を s 倍の大きさにする。
    public SdfSurface Scale(float s, Func<SdfPoint, SdfSurface> shape)
    {
        var inside = shape(new SdfPoint(At / s, Steep, Wall / s, Inner()));
        return inside with { Distance = inside.Distance * s, Wall = inside.Wall * s, Tree = SdfTape.Outside(Tape, inside.Tree, x => x.Scale(s)) };
    }

    /// 中の形の z = 0 の切り口を、Z の両側へ h ずつ伸ばす。
    public SdfSurface Extrude(float h, Func<SdfPoint, SdfSurface> shape)
    {
        var inside = shape(this with { At = new Vec3(At.X, At.Y, 0), Tape = Inner() });
        return inside with { Distance = SdfMath.Box2(inside.Distance, Math.Abs(At.Z) - h), Tree = SdfTape.Outside(Tape, inside.Tree, x => x.Extrude(h)) };
    }

    /// 中の形の面を、noise で最大 amp だけでこぼこにする。
    public SdfSurface Displace(float amp, float freq, int octaves, int seed, Func<SdfPoint, SdfSurface> shape)
    {
        var inside = shape(this with { Tape = Inner() });
        return inside with { Distance = inside.Distance + amp * SdfMath.Noise(At * freq, octaves, seed), Steep = inside.Steep + Steep * Math.Abs(amp * freq) * SdfMath.NoiseSteep(octaves), Tree = SdfTape.Outside(Tape, inside.Tree, x => x.Displace(amp, freq, octaves, seed)) };
    }

    // ---- 形。どれも、この場所を中心に置く

    public SdfSurface Sphere(float r) => Bare(At.Length() - r, () => Sdf.Sphere(r));
    public SdfSurface Box(Vec3 halfSize) => Bare(SdfMath.Box3(SdfMath.Abs(At) - halfSize), () => Sdf.Box(halfSize));
    public SdfSurface RoundBox(Vec3 halfSize, float r) => Bare(SdfMath.Box3(SdfMath.Abs(At) - halfSize + Vec3.Splat(r)) - r, () => Sdf.RoundBox(halfSize, r));

    public SdfSurface BoxFrame(Vec3 halfSize, float e)
    {
        var p = SdfMath.Abs(At) - halfSize;
        var q = SdfMath.Abs(p + Vec3.Splat(e)) - Vec3.Splat(e);
        return Bare(Math.Min(Math.Min(SdfMath.Box3(new Vec3(p.X, q.Y, q.Z)), SdfMath.Box3(new Vec3(q.X, p.Y, q.Z))), SdfMath.Box3(new Vec3(q.X, q.Y, p.Z))), () => Sdf.BoxFrame(halfSize, e));
    }

    public SdfSurface Ellipsoid(Vec3 radii)
    {
        var far = (At / radii).Length();
        var slope = (At / (radii * radii)).Length();
        return Bare(slope <= 0 ? -Math.Min(radii.X, Math.Min(radii.Y, radii.Z)) : far * (far - 1) / slope, () => Sdf.Ellipsoid(radii));
    }

    public SdfSurface Capsule(Vec3 a, Vec3 b, float r)
    {
        var along = b - a;
        var length = along.LengthSq();
        var from = At - a;
        var share = SdfMath.Unit(from.Dot(along) * (length > 0 ? 1 / length : 0));
        return Bare((from - along * share).Length() - r, () => Sdf.Capsule(a, b, r));
    }

    public SdfSurface RoundCone(Vec3 a, Vec3 b, float ra, float rb)
    {
        var along = b - a;
        var from = At - a;
        var l2 = along.LengthSq();
        var rr = ra - rb;
        var a2 = l2 - rr * rr;
        // The one ball contains the other
        if (a2 <= 0) return Bare(Math.Min(from.Length() - ra, (from - along).Length() - rb), () => Sdf.RoundCone(a, b, ra, rb));
        var t = from.Dot(along);
        var u = t - l2;
        var x2 = (from * l2 - along * t).LengthSq();
        var t2 = t * t * l2;
        var u2 = u * u * l2;
        var k = SdfMath.Sign(rr) * rr * rr * x2;
        return Bare(SdfMath.Sign(u) * a2 * u2 > k ? Math.Sqrt(x2 + u2) / l2 - rb
            : SdfMath.Sign(t) * a2 * t2 < k ? Math.Sqrt(x2 + t2) / l2 - ra
            : (Math.Sqrt(x2 * a2 / l2) + t * rr) / l2 - ra, () => Sdf.RoundCone(a, b, ra, rb));
    }

    public SdfSurface CappedCylinder(Vec3 a, Vec3 b, float r)
    {
        var along = b - a;
        var from = At - a;
        var l2 = along.LengthSq();
        var t = from.Dot(along);
        var x = (from * l2 - along * t).Length() - r * l2;
        var y = Math.Abs(t - l2 * 0.5f) - l2 * 0.5f;
        var x2 = x * x;
        var y2 = y * y * l2;
        var d = Math.Max(x, y) < 0 ? -Math.Min(x2, y2) : (x > 0 ? x2 : 0) + (y > 0 ? y2 : 0);
        return Bare(SdfMath.Sign(d) * Math.Sqrt(Math.Abs(d)) / l2, () => Sdf.CappedCylinder(a, b, r));
    }

    public SdfSurface CappedCone(Vec3 a, Vec3 b, float ra, float rb)
    {
        var along = b - a;
        var from = At - a;
        var l2 = along.LengthSq();
        var rr = rb - ra;
        var t = from.Dot(along) / l2;
        var x = Math.Sqrt(Math.Max(from.LengthSq() - t * t * l2, 0));
        var ax = Math.Max(0, x - (t < 0.5f ? ra : rb));
        var ay = Math.Abs(t - 0.5f) - 0.5f;
        var f = SdfMath.Unit((rr * (x - ra) + t * l2) / (rr * rr + l2));
        var bx = x - ra - f * rr;
        var by = t - f;
        var sign = bx < 0 && ay < 0 ? -1f : 1f;
        return Bare(sign * Math.Sqrt(Math.Min(ax * ax + ay * ay * l2, bx * bx + by * by * l2)), () => Sdf.CappedCone(a, b, ra, rb));
    }

    public SdfSurface RoundedCylinder(float r, float h, float e) => Bare(SdfMath.Box2(SdfMath.Length2(At.X, At.Z) - r + e, Math.Abs(At.Y) - h + e) - e, () => Sdf.RoundedCylinder(r, h, e));
    public SdfSurface Torus(float rMajor, float rMinor) => Bare(SdfMath.Length2(SdfMath.Length2(At.X, At.Z) - rMajor, At.Y) - rMinor, () => Sdf.Torus(rMajor, rMinor));

    public SdfSurface CappedTorus(float angle, float rMajor, float rMinor)
    {
        var (s, c) = (Math.Sin(angle), Math.Cos(angle));
        var x = Math.Abs(At.X);
        var k = c * x > s * At.Y ? x * s + At.Y * c : SdfMath.Length2(x, At.Y);
        return Bare(Math.Sqrt(Math.Max(At.LengthSq() + rMajor * rMajor - 2 * rMajor * k, 0)) - rMinor, () => Sdf.CappedTorus(angle, rMajor, rMinor));
    }

    public SdfSurface Link(float le, float rMajor, float rMinor) =>
        Bare(SdfMath.Length2(SdfMath.Length2(At.X, Math.Max(Math.Abs(At.Y) - le, 0)) - rMajor, At.Z) - rMinor, () => Sdf.Link(le, rMajor, rMinor));

    public SdfSurface HexPrism(float h, float depth)
    {
        var p = SdfMath.Abs(At);
        var fold = 2 * Math.Min(-0.8660254f * p.X + 0.5f * p.Y, 0);
        var x = p.X + fold * 0.8660254f;
        var y = p.Y - fold * 0.5f;
        var side = SdfMath.Length2(x - Math.Max(-0.57735027f * h, Math.Min(0.57735027f * h, x)), y - h) * SdfMath.Sign(y - h);
        return Bare(SdfMath.Box2(side, p.Z - depth), () => Sdf.HexPrism(h, depth));
    }

    public SdfSurface TriPrism(float h, float depth) =>
        Bare(Math.Max(Math.Abs(At.Z) - depth, Math.Max(Math.Abs(At.X) * 0.8660254f + At.Y * 0.5f, -At.Y) - h * 0.5f), () => Sdf.TriPrism(h, depth));

    public SdfSurface Octahedron(float s)
    {
        var p = SdfMath.Abs(At);
        var m = p.X + p.Y + p.Z - s;
        if (3 * p.X >= m && 3 * p.Y >= m && 3 * p.Z >= m) return Bare(m * 0.57735027f, () => Sdf.Octahedron(s));
        var q = 3 * p.X < m ? p : 3 * p.Y < m ? new Vec3(p.Y, p.Z, p.X) : new Vec3(p.Z, p.X, p.Y);
        var k = Math.Max(0, Math.Min(s, 0.5f * (q.Z - q.Y + s)));
        return Bare(new Vec3(q.X, q.Y - s + k, q.Z - k).Length(), () => Sdf.Octahedron(s));
    }

    public SdfSurface Pyramid(float w, float h)
    {
        // The formula has a base of 1, so the place is made as small
        var size = 2 * w;
        var tall = h / size;
        var (px, y, pz) = (Math.Abs(At.X / size), At.Y / size, Math.Abs(At.Z / size));
        var x = Math.Max(px, pz) - 0.5f;
        var z = Math.Min(px, pz) - 0.5f;
        var m2 = tall * tall + 0.25f;
        var q = new Vec3(z, tall * y - 0.5f * x, tall * x + 0.5f * y);
        var s = Math.Max(-q.X, 0);
        var t = SdfMath.Unit((q.Y - 0.5f * z) / (m2 + 0.25f));
        var a = m2 * (q.X + s) * (q.X + s) + q.Y * q.Y;
        var b = m2 * (q.X + 0.5f * t) * (q.X + 0.5f * t) + (q.Y - m2 * t) * (q.Y - m2 * t);
        var d2 = Math.Min(q.Y, -q.X * m2 - q.Y * 0.5f) > 0 ? 0 : Math.Min(a, b);
        return Bare(Math.Sqrt((d2 + q.Z * q.Z) / m2) * SdfMath.Sign(Math.Max(q.Z, -y)) * size, () => Sdf.Pyramid(w, h));
    }

    public SdfSurface CutSphere(float r, float h)
    {
        var w = Math.Sqrt(r * r - h * h);
        var (x, y) = (SdfMath.Length2(At.X, At.Z), At.Y);
        var s = Math.Max((h - r) * x * x + w * w * (h + r - 2 * y), h * x - w * y);
        return Bare(s < 0 ? SdfMath.Length2(x, y) - r : x < w ? h - y : SdfMath.Length2(x - w, y - h), () => Sdf.CutSphere(r, h));
    }

    public SdfSurface SolidAngle(float angle, float r)
    {
        var (s, c) = (Math.Sin(angle), Math.Cos(angle));
        var (x, y) = (SdfMath.Length2(At.X, At.Z), At.Y);
        var t = Math.Max(0, Math.Min(r, x * s + y * c));
        var side = SdfMath.Length2(x - s * t, y - c * t) * SdfMath.Sign(c * x - s * y);
        return Bare(Math.Max(SdfMath.Length2(x, y) - r, side), () => Sdf.SolidAngle(angle, r));
    }

    public SdfSurface Rhombus(float la, float lb, float h, float r)
    {
        var p = SdfMath.Abs(At);
        var f = Math.Max(-1, Math.Min(1, (la * (la - 2 * p.X) - lb * (lb - 2 * p.Z)) / (la * la + lb * lb)));
        var side = SdfMath.Length2(p.X - 0.5f * la * (1 - f), p.Z - 0.5f * lb * (1 + f)) * SdfMath.Sign(p.X * lb + p.Z * la - la * lb) - r;
        return Bare(SdfMath.Box2(side, p.Y - h), () => Sdf.Rhombus(la, lb, h, r));
    }

    public SdfSurface Vesica(Vec3 a, Vec3 b, float w)
    {
        var along = b - a;
        var length = along.Length();
        var way = along * (1 / length);
        var r = 0.5f * length;
        var d = 0.5f * (r * r - w * w) / w;
        var p = At - (a + b) * 0.5f;
        var t = p.Dot(way);
        var (x, y) = ((p - way * t).Length(), Math.Abs(t));
        return Bare(r * x < d * (y - r) ? SdfMath.Length2(x, y - r) : SdfMath.Length2(x + d, y) - (d + w), () => Sdf.Vesica(a, b, w));
    }
}

/// ある場所から見た形。いちばん近い面までの距離 (形の中では負) と、その面の色と質感。
/// Painted は、もう色の付いている割合で、`Paint` は残りにだけ塗る。
/// Steep と Wall は `SdfPoint` と同じ。
record struct SdfSurface(float Distance, float Painted, Vec3 Rgb, float Metallic, float Roughness, float Steep, float Wall, SdfShape? Tree = null)
{
    const float Slant = 0.70710678f;
    // How much steeper a sum of two distances is
    const float Summed = 1.4142136f;

    /// ここからどちらへ向かっても、この長さまでは面に当たらない。
    public float Free() => Math.Min(Distance / Steep, Wall);

    SdfSurface Mixed(SdfShape? tree, SdfSurface b, float ofB, float distance) =>
        new SdfSurface(distance, Painted + (b.Painted - Painted) * ofB, Rgb.Lerp(b.Rgb, ofB), Metallic + (b.Metallic - Metallic) * ofB, Roughness + (b.Roughness - Roughness) * ofB, Math.Max(Steep, b.Steep), Math.Min(Wall, b.Wall), tree);

    SdfSurface Either(SdfShape? tree, SdfSurface b, bool isB, float distance, float steeper = 1) =>
        (isB ? b : this) with { Distance = distance, Steep = Math.Max(Steep, b.Steep) * steeper, Wall = Math.Min(Wall, b.Wall), Tree = tree };

    /// 色と質感を付ける。先に付けたものが残る。
    public SdfSurface Paint(Color color, float metallic = 0, float roughness = 0.8f)
    {
        var left = 1 - Painted;
        return this with { Painted = 1, Rgb = Rgb + new Vec3(color.R, color.G, color.B) * left, Metallic = Metallic + metallic * left, Roughness = Roughness + roughness * left, Tree = SdfTape.Then(Tree, x => x.Paint(color, metallic, roughness)) };
    }

    /// 面を r だけ外へふくらませ、角を丸める。負なら内へけずる。
    public SdfSurface Round(float r) => this with { Distance = Distance - r, Tree = SdfTape.Then(Tree, x => x.Round(r)) };

    /// 面だけを厚さ t の殻にする。
    public SdfSurface Onion(float t) => this with { Distance = Math.Abs(Distance) - t, Tree = SdfTape.Then(Tree, x => x.Onion(t)) };

    // ---- 2 つを合わせる語

    public SdfSurface Union(SdfSurface b) => Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Union(y)), b, b.Distance < Distance, Math.Min(Distance, b.Distance));

    public SdfSurface Smin(SdfSurface b, float k)
    {
        var h = SdfMath.Unit(0.5f + 0.5f * (b.Distance - Distance) / k);
        return Mixed(SdfTape.Both(Tree, b.Tree, (x, y) => x.Smin(y, k)), b, 1 - h, b.Distance + (Distance - b.Distance) * h - k * h * (1 - h));
    }

    public SdfSurface Subtract(SdfSurface b) => Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Subtract(y)), b, -b.Distance > Distance, Math.Max(Distance, -b.Distance));

    public SdfSurface Ssub(SdfSurface b, float k)
    {
        var h = SdfMath.Unit(0.5f - 0.5f * (Distance + b.Distance) / k);
        return Mixed(SdfTape.Both(Tree, b.Tree, (x, y) => x.Ssub(y, k)), b, h, Distance + (-b.Distance - Distance) * h + k * h * (1 - h));
    }

    public SdfSurface Intersect(SdfSurface b) => Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Intersect(y)), b, b.Distance > Distance, Math.Max(Distance, b.Distance));

    public SdfSurface Smax(SdfSurface b, float k)
    {
        var h = SdfMath.Unit(0.5f - 0.5f * (b.Distance - Distance) / k);
        return Mixed(SdfTape.Both(Tree, b.Tree, (x, y) => x.Smax(y, k)), b, 1 - h, b.Distance + (Distance - b.Distance) * h + k * h * (1 - h));
    }

    public SdfSurface Xor(SdfSurface b) =>
        Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Xor(y)), b, Math.Abs(b.Distance) < Math.Abs(Distance), Math.Max(Math.Min(Distance, b.Distance), -Math.Max(Distance, b.Distance)));

    public SdfSurface UnionChamfer(SdfSurface b, float r) =>
        Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.UnionChamfer(y, r)), b, b.Distance < Distance, Math.Min(Math.Min(Distance, b.Distance), (Distance - r + b.Distance) * Slant), Summed);

    public SdfSurface IntersectChamfer(SdfSurface b, float r) =>
        Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.IntersectChamfer(y, r)), b, b.Distance > Distance, Math.Max(Math.Max(Distance, b.Distance), (Distance + r + b.Distance) * Slant), Summed);

    public SdfSurface SubtractChamfer(SdfSurface b, float r) =>
        Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.SubtractChamfer(y, r)), b, -b.Distance > Distance, Math.Max(Math.Max(Distance, -b.Distance), (Distance + r - b.Distance) * Slant), Summed);

    public SdfSurface UnionStairs(SdfSurface b, float r, int n)
    {
        var s = r / n;
        var u = b.Distance - r;
        var t = u - Distance + s;
        var stairs = 0.5f * (u + Distance + Math.Abs(t - 2 * s * Math.Floor(t / (2 * s)) - s));
        return Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.UnionStairs(y, r, n)), b, b.Distance < Distance, Math.Min(Math.Min(Distance, b.Distance), stairs));
    }

    public SdfSurface Groove(SdfSurface b, float ra, float rb)
    {
        var cut = Math.Min(Distance + ra, rb - Math.Abs(b.Distance));
        return Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Groove(y, ra, rb)), b, cut > Distance, Math.Max(Distance, cut));
    }

    public SdfSurface Tongue(SdfSurface b, float ra, float rb)
    {
        var band = Math.Max(Distance - ra, Math.Abs(b.Distance) - rb);
        return Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Tongue(y, ra, rb)), b, band < Distance, Math.Min(Distance, band));
    }

    public SdfSurface Pipe(SdfSurface b, float r) => Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Pipe(y, r)), b, Math.Abs(b.Distance) < Math.Abs(Distance), SdfMath.Length2(Distance, b.Distance) - r, Summed);

    public SdfSurface Engrave(SdfSurface b, float r)
    {
        var cut = (Distance + r - Math.Abs(b.Distance)) * Slant;
        return Either(SdfTape.Both(Tree, b.Tree, (x, y) => x.Engrave(y, r)), b, cut > Distance, Math.Max(Distance, cut), Summed);
    }
}

/// `SdfPoint` に言われた、場所を動かす語の控え。形の関数を 1 回走らせて、`Sdf` の木を書き取るときにだけある。
class SdfTape
{
    SdfTape? before = null;
    SdfShape? word = null; // the word around a shape that does not matter

    /// 形の関数が書いている木。言葉でなく式で作った距離には木が無いので、null になる。
    public static SdfShape? TreeOf(Func<SdfPoint, SdfSurface> shape) => shape(new SdfPoint(Vec3.Zero) with { Tape = new SdfTape { } }).Tree;

    public static SdfTape? After(SdfTape? tape, Func<SdfShape, SdfShape> word) => tape is { } t ? new SdfTape { before = t, word = word(Sdf.Sphere(0)) } : null;
    public static SdfShape? Outside(SdfTape? tape, SdfShape? inside, Func<SdfShape, SdfShape> word) => tape is { } t && inside is { } x ? t.Around(word(x)) : null;
    public static SdfShape? Then(SdfShape? tree, Func<SdfShape, SdfShape> word) => tree is { } x ? word(x) : null;
    public static SdfShape? Both(SdfShape? a, SdfShape? b, Func<SdfShape, SdfShape, SdfShape> word) => a is { } x && b is { } y ? word(x, y) : null;

    // What was said last to the place is the nearest to the shape
    public SdfShape Around(SdfShape shape)
    {
        var tape = this;
        while (tape.word is { } said)
        {
            shape = new SdfShape { Op = said.Op, Params = said.Params, A = shape, Name = said.Name };
            if (tape.before is not { } earlier) return shape;
            tape = earlier;
        }
        return shape;
    }
}

static class SdfMath
{
    public static float Unit(float x) => Math.Max(0, Math.Min(1, x));
    public static float Sign(float x) => x > 0 ? 1 : x < 0 ? -1 : 0;
    public static float Length2(float x, float y) => Math.Sqrt(x * x + y * y);
    public static Vec3 Abs(Vec3 v) => new Vec3(Math.Abs(v.X), Math.Abs(v.Y), Math.Abs(v.Z));
    public static float Box2(float x, float y) => Math.Min(Math.Max(x, y), 0) + Length2(Math.Max(x, 0), Math.Max(y, 0));
    public static float Box3(Vec3 q) => q.Max(Vec3.Zero).Length() + Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0);
    public static float Repeated(float x, float spacing, int n) => spacing > 0 ? x - spacing * Math.Max(-n, Math.Min(n, Math.Floor(x / spacing + 0.5f))) : x;

    // From x, that Repeated put at `at`, to the border of the next one, and a little more so that the ray comes over it
    public static float ToNext(float x, float at, float spacing, int n)
    {
        if (spacing <= 0) return 1000000;
        var cell = Math.Floor(x / spacing + 0.5f);
        var up = cell < n ? Math.Max(spacing * 0.5f - at, 0) : 1000000;
        var down = cell > -n ? Math.Max(spacing * 0.5f + at, 0) : 1000000;
        return Math.Min(up, down) + spacing * 0.01f;
    }

    /// `Noise` の値が、場所 1 あたりに変わる量の上限。
    public static float NoiseSteep(int octaves)
    {
        // Every layer is half as high and twice as dense, so all are as steep as the first
        var size = 1f;
        var all = 0f;
        for (var i = 0; i < octaves; i++)
        {
            all += size;
            size *= 0.5f;
        }
        return 3 * octaves / all;
    }

    /// -1 から 1 の、なめらかな noise を重ねたもの。
    public static float Noise(Vec3 p, int octaves, int seed)
    {
        var size = 1f;
        var sum = 0f;
        var all = 0f;
        for (var i = 0; i < octaves; i++)
        {
            sum += size * Layer(p, seed + i);
            all += size;
            size *= 0.5f;
            p = p * 2;
        }
        return sum / all;
    }

    static float Smooth(float t) => t * t * (3 - 2 * t);

    static float Layer(Vec3 p, int seed)
    {
        var (fx, fy, fz) = (Math.Floor(p.X), Math.Floor(p.Y), Math.Floor(p.Z));
        var (x, y, z) = ((int)fx, (int)fy, (int)fz);
        var (tx, ty, tz) = (Smooth(p.X - fx), Smooth(p.Y - fy), Smooth(p.Z - fz));
        var near = Along(Along(Dot(x, y, z, seed), Dot(x + 1, y, z, seed), tx), Along(Dot(x, y + 1, z, seed), Dot(x + 1, y + 1, z, seed), tx), ty);
        var far = Along(Along(Dot(x, y, z + 1, seed), Dot(x + 1, y, z + 1, seed), tx), Along(Dot(x, y + 1, z + 1, seed), Dot(x + 1, y + 1, z + 1, seed), tx), ty);
        return Along(near, far, tz);
    }

    static float Along(float a, float b, float t) => a + (b - a) * t;

    static float Dot(int x, int y, int z, int seed)
    {
        var h = x * -1918454973 ^ y * -669632447 ^ z * -887442657 ^ seed * -1640531527;
        h ^= h >>> 15;
        h *= 739982445;
        h ^= h >>> 12;
        h *= 695872825;
        h ^= h >>> 15;
        return (h & 16777215) / 16777215f * 2 - 1;
    }
}
