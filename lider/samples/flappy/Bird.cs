// The bird. It falls under gravity and gains upward speed when it jumps.
using Lub;

class Bird
{
    public const float X = -2.0f;
    public const float Size = 0.4f;
    const float Gravity = 8.0f;
    const float FlapSpeed = 3.0f;

    public float Y = 0;
    public float Vy = 0;
    public int Flaps = 0;
    float spin = 0;

    public void Reset()
    {
        Y = 0;
        Vy = 0;
        Flaps = 0;
    }

    // Before the start, it bobs up and down slightly in place
    public void Hover(float dt)
    {
        spin += dt;
        Y = Math.Sin(spin * 4) * 0.15f;
    }

    public void Flap()
    {
        Vy = FlapSpeed;
        Flaps++;
    }

    public void Step(float dt)
    {
        Vy -= Gravity * dt;
        Y += Vy * dt;
        spin += dt * 3;
    }

    public void Draw(Mat4 vp, bool dead)
    {
        var model =
            Mat4.Translate(new Vec3(X, Y, 0))
            * Mat4.RotateY(-spin)
            * Mat4.Scale(new Vec3(Size, Size, Size));
        // TODO(tcs): the shader is an argument of its own now
        // TODO(tcs): Shader of DrawOptions is gone
        Gfx.Draw(Render.Opts.Shader, 36, Render.Cube(vp * model, dead ? Render.DeadColor : Render.BirdColor), Render.Opts);
    }
}
