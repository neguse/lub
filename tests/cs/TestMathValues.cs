using Lub;

// Vec and Mat4 are values; assignment and argument passing make independent copies.
class TestMathValues : IGame
{
    static void Bump(Vec3 v)
    {
        v = v with { X = 100 };
    }

    static void SetCorner(Mat4 m)
    {
        m = m with { M33 = 100 };
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var a = new Vec3(1, 2, 3);
        var b = a;
        b = b with { X = 9 };
        Check.That(a.X == 1, "a copy must not write back");

        Bump(a);
        Check.That(a.X == 1, "an argument must be a copy");

        List<Vec2> list = [new Vec2(1, 2)];
        var e = list[0];
        e = e with { X = 9 };
        Check.That(list[0].X == 1, "a list element read must be a copy");

        var m = Mat4.Identity;
        var n = m;
        n = n with { M00 = 9 };
        Check.That(m.M00 == 1, "a Mat4 copy must not write back");
        SetCorner(m);
        Check.That(m.M33 == 1, "a Mat4 argument must be a copy");

        Check.That(new Mat4(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0).M00 == 0, "new Mat4() is zero");
        Check.That(Mat4.Zero.M33 == 0, "Zero is zero");

        var t = Mat4.Translate(new Vec3(1, 2, 3));
        List<float> values = t.ToList();
        Check.That(values.Count == 16, "ToList has 16 values");
        Check.That(values[3] == 1 && values[7] == 2 && values[11] == 3, "ToList is row-major");
        var round = Mat4.FromList(values, 0);
        Check.That(round.M03 == 1 && round.M13 == 2 && round.M23 == 3 && round.M33 == 1, "FromList reads row-major");

        var inv = t.Inverse() * t;
        Check.That(inv.M00 == 1 && inv.M03 == 0, "Inverse * m is identity");
        var tr = t.Transpose();
        Check.That(tr.M30 == 1 && tr.M31 == 2 && tr.M32 == 3, "Transpose swaps rows and columns");

        Vec3? none = null;
        Check.That((none ?? new Vec3(7, 0, 0)).X == 7, "Vec3? holds null");

        Check.Pass();
    }
}
