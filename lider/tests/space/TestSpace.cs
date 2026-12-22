// Position where a ray points at a board curved along the cylinder (ScreenShape.HitBoard).
//   - A ray from the origin toward the angle of the board's center hits the board's center (0.5, 0.5)
//   - Shifting only the angle moves u in proportion to the angle span (where a flat board would shift by tan)
//   - The height is determined by the height of the hit point
//   - Pointing outside the board does not hit
//   - A ray starting slightly away from the origin (at the eye position) also hits the same place on the cylinder
using Lub;
using LiderCore;

class TestSpace : IGame
{
    LiderTest lider = new LiderTest { };
    bool ran = false;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    static Ray Toward(Vec3 origin, float angle, float y, float r)
    {
        var target = new Vec3(r * Math.Sin(angle), y, r * Math.Cos(angle));
        return new Ray(origin, target - origin);
    }

    void Near(Vec2? uv, float u, float v, string what)
    {
        Test.Check(uv is { } hit && Math.Abs(hit.X - u) <= 0.002f && Math.Abs(hit.Y - v) <= 0.002f, $"{what}: hit at {(uv is { } at ? $"{at.X},{at.Y}" : "nothing")}, want {u},{v}");
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var r = Space.R;
        var a = 0.4f;
        var w = 1.6f;
        var h = 0.8f;
        var span = w / r;
        var o = new Vec3(0, 0, 0);
        Near(ScreenShape.Cylinder.HitBoard(Toward(o, a, 0, r), a, 0, r, w, h), 0.5f, 0.5f, "center");
        Near(ScreenShape.Cylinder.HitBoard(Toward(o, a + span * 0.4f, 0, r), a, 0, r, w, h), 0.9f, 0.5f, "toward the right edge");
        Near(ScreenShape.Cylinder.HitBoard(Toward(o, a - span * 0.25f, h * 0.25f, r), a, 0, r, w, h), 0.25f, 0.25f, "up and left");
        Test.Check(ScreenShape.Cylinder.HitBoard(Toward(o, a + span * 0.6f, 0, r), a, 0, r, w, h) == null, "a ray outside the board hit it");
        var eye = new Vec3(0.032f, 0.05f, -0.02f);
        Near(ScreenShape.Cylinder.HitBoard(Toward(eye, a, 0, r), a, 0, r, w, h), 0.5f, 0.5f, "from the eye");
        Test.Pass();
    }
}
