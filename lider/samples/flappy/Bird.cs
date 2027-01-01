// The bird falls all the time, and a flap sends it up.
using Lub;

class Bird
{
    public const float X = -2;
    public const float Size = 0.4f;
    const float Gravity = 8;
    const float FlapSpeed = 3;

    static readonly Color Alive = new Color(1, 0.8f, 0.2f);
    static readonly Color Dead = new Color(0.9f, 0.3f, 0.25f);

    public float Y = 0;
    public float VelocityY = 0;
    float spin = 0;

    public void Reset()
    {
        Y = 0;
        VelocityY = 0;
    }

    // Goes up and down a little in its place, before the round
    public void Hover(float dt)
    {
        spin += dt;
        Y = Math.Sin(spin * 4) * 0.15f;
    }

    public void Flap()
    {
        VelocityY = FlapSpeed;
    }

    public void Step(float dt)
    {
        VelocityY -= Gravity * dt;
        Y += VelocityY * dt;
        spin += dt * 3;
    }

    public void Draw(View view, bool dead)
    {
        var model = Mat4.Translate(new Vec3(X, Y, 0)) * Mat4.RotateY(-spin) * Mat4.Scale(Vec3.Splat(Size));
        Gpu.Draw(Render.CubeVertices, (i, k) => Render.Cube(i, view.Camera * model, dead ? Dead : Alive), color => color, Render.Options);
    }
}
