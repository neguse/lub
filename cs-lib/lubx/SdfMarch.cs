namespace Lubx;

using Lub;
using TinySystem;

/// 光線が形の面に当たった所。
record struct SdfHit(Vec3 At, Vec3 Normal, SdfSurface Surface);

/// `SdfPoint` の関数で書いた形を、画素ごとに光線を進めて (レイマーチングで) 描くための関数。
/// どれも普通の関数なので、CPU からも呼べる。銃弾やマウスの当たりは、絵と同じ `Hit` で調べられる。
static class SdfMarch
{
    // How many steps a ray takes at most. One that goes along close to a surface needs many, and when they run out nobody knows what it would have met.
    const int Steps = 256;

    /// from から way (長さ 1) へ光線を進め、形の面に着くまでの長さを返す。near から far までに面が無ければ null。
    /// 1 歩の長さは `SdfSurface.Free()` である。だから面を通り抜けず、何も無い所は大きく進む。
    public static float? March(Func<SdfPoint, SdfSurface> shape, Vec3 from, Vec3 way, float near, float far)
    {
        var t = near;
        for (var i = 0; i < Steps; i++)
        {
            if (t > far) return null;
            var here = shape(new SdfPoint(from + way * t));
            // Less than what one pixel sees of the surface
            if (here.Distance < t * 0.0004f) return t;
            t += here.Free();
        }
        return null;
    }

    /// 面の向き。size だけ離れた 4 点の距離の差から決める。
    public static Vec3 Normal(Func<SdfPoint, SdfSurface> shape, Vec3 at, float size)
    {
        var sum = Vec3.Zero;
        // A loop and not 4 calls, so that the shape stands in the shader once
        for (var i = 0; i < 4; i++)
        {
            var corner = new Vec3((i + 3 >> 1 & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i & 1) * 2 - 1);
            sum += corner * shape(new SdfPoint(at + corner * size)).Distance;
        }
        return sum * (1 / Math.Sqrt(Math.Max(sum.LengthSq(), 0.000000000001f)));
    }

    /// at から toLight へ向かう光が、どれだけ届くか (0 から 1)。形のそばを通る光は弱まり、影の縁がぼける。
    public static float Light(Func<SdfPoint, SdfSurface> shape, Vec3 at, Vec3 toLight, float near, float far, float softness)
    {
        var light = 1f;
        var t = near;
        for (var i = 0; i < Steps; i++)
        {
            if (t > far) return light;
            var here = shape(new SdfPoint(at + toLight * t));
            if (here.Distance < 0.001f) return 0;
            light = Math.Min(light, here.Distance / here.Steep / (t * softness));
            t += Math.Max(here.Free(), 0.02f);
        }
        return light;
    }

    // ---- 形を包む箱。画素はこの箱の上だけで光線を進める

    static readonly List<Vec3> Sides = [new Vec3(1, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, -1, 0), new Vec3(0, 0, 1), new Vec3(0, 0, -1)];

    /// 箱の面を作る角の数。
    public const int Corners = 36;

    /// 箱の i 番目の角。奥の面だけが見えるので、カメラが箱の中にあってもよい。
    public static Corner<Vec3> Corner(int i, Vec3 low, Vec3 high, Mat4 viewProjection)
    {
        var side = Sides[i / 6];
        var (x, y) = (i % 6) switch { 0 => (0, 0), 1 or 3 => (0, 1), 2 or 5 => (1, 0), _ => (1, 1) };
        var across = new Vec3(side.Y, side.Z, side.X);
        var box = side + across * (x * 2 - 1) + side.Cross(across) * (y * 2 - 1);
        var at = low + (high - low) * ((box + Vec3.One) * 0.5f);
        return new Corner<Vec3>(viewProjection * Vec4.FromVec3(at, 1), at);
    }

    /// eye から、箱の奥の面の点 back へ向かう光線が、形のどこに当たるか。
    public static SdfHit? Hit(Func<SdfPoint, SdfSurface> shape, Vec3 low, Vec3 high, Vec3 eye, Vec3 back)
    {
        var to = back - eye;
        var far = to.Length();
        var way = to * (1 / far);
        // Where it comes into the box
        var a = (low - eye) / way;
        var b = (high - eye) / way;
        var near = a.Min(b);
        if (March(shape, eye, way, Math.Max(Math.Max(near.X, 0.05f), Math.Max(near.Y, near.Z)), far) is not { } t) return null;
        var at = eye + way * t;
        return new SdfHit(at, Normal(shape, at, t * 0.0005f), shape(new SdfPoint(at)));
    }

    /// その場所が画面でどれだけ奥か。pixel が `Pixel` の Depth に入れて答える。
    public static float Depth(Vec3 at, Mat4 viewProjection)
    {
        var place = viewProjection * Vec4.FromVec3(at, 1);
        return place.Z / place.W;
    }
}
