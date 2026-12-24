// Flappy Bird with a cube: space or a click makes it jump. The sounds are made in the code too.
// Run: lub samples/17_flappy/Flappy17.csproj
using Lub;
using Lubx;

// The same as V in data/cube.vs.slang. A shader begins a float4 at a multiple of 16 bytes: Pad fills the gap.
record struct Vertex(Vec3 Position, float Pad, Color Color);

class Flappy17 : IGame
{
    const float PlayerX = -2;
    const float PlayerSize = 0.4f;
    const float Gravity = 8;
    const float FlapSpeed = 3;
    // The cube dies this far above or below the middle of the screen
    const float Ceiling = 3;

    // One pair of pipes comes in on the right again and again, with its gap at another height
    const float PipeWidth = 0.8f;
    const float PipeLength = 5;
    const float PipeSpeed = 2;
    const float PipeStart = 5;
    const float PipeEnd = -3;
    const float Gap = 2;

    // The corners of a cube with sides of 1
    List<Vertex> cube = [];

    float time = 0;
    float playerY = 0;
    float velocityY = 0;
    float pipeX = PipeStart;
    float gapY = 0;
    int score = 0;
    bool dead = false;

    public void Init()
    {
        cube = Cube();
    }

    public void Frame(float dt)
    {
        time += dt;

        // null when one of the files can not be read
        if (Assets.Shader("cube_shader", "data/cube.vs.slang", "data/cube.fs.slang") is not { } shader) return;
        var vertices = Gfx.UseBuffer("cube_verts", cube, 1);

        // A finger on a touch screen is the left mouse button
        var flap = Input.KeyPressed(Key.Space) || Input.MousePressed();
        if (!dead) Fly(dt, flap);
        else if (flap) Restart();

        var camera = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 0, -8), Target = Vec3.Zero });
        var player = Mat4.Translate(new Vec3(PlayerX, playerY, 0)) * Mat4.RotateY(-time * 3) * Mat4.Scale(Vec3.Splat(PlayerSize));
        var pipe = Mat4.Scale(new Vec3(PipeWidth, PipeLength, PipeWidth));
        var fromGap = (Gap + PipeLength) / 2;
        var pipeAbove = Mat4.Translate(new Vec3(pipeX, gapY + fromGap, 0)) * pipe;
        var pipeBelow = Mat4.Translate(new Vec3(pipeX, gapY - fromGap, 0)) * pipe;

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.15f) });
        List<Mat4> models = [player, pipeAbove, pipeBelow];
        foreach (var model in models)
            Gfx.Draw(shader, cube.Count, [new Binding("verts", vertices), new Binding("mvp", camera * model)],
                new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    // One frame of a cube that is alive
    void Fly(float dt, bool flap)
    {
        if (flap)
        {
            velocityY = FlapSpeed;
            Audio.Play(Sfx.Blip(300, 700, 0.09f, 0.4f));
        }
        velocityY -= Gravity * dt;
        playerY += velocityY * dt;

        pipeX -= PipeSpeed * dt;
        if (pipeX < PipeEnd)
        {
            pipeX = PipeStart;
            gapY = Math.Sin(time * 1.7f) * 1.5f;
            score++;
            Audio.Play(Sfx.Blip(660, 990, 0.12f, 0.35f));
        }

        // The cube is taken for one that does not turn
        var atPipe = Math.Abs(pipeX - PlayerX) < (PipeWidth + PlayerSize) / 2;
        var inGap = Math.Abs(playerY - gapY) < (Gap - PlayerSize) / 2;
        dead = Math.Abs(playerY) > Ceiling || (atPipe && !inGap);
        if (dead) Audio.Play(Sfx.Noise(0.3f, 0.5f));

        // The faster the cube moves, the louder and higher the wind. A voice sounds for as long as it is declared
        // in every frame, and fades out by itself after that.
        var wind = Math.Min(1, Math.Abs(velocityY) * 0.25f);
        Audio.Voice("wind", Sfx.Noise(0.3f, 0.5f), volume: 0.05f * wind, pitch: 0.5f + wind, loop: true);
    }

    void Restart()
    {
        dead = false;
        playerY = 0;
        velocityY = 0;
        pipeX = PipeStart;
        score = 0;
    }

    // Six sides, each with a color of its own
    static List<Vertex> Cube()
    {
        List<Vertex> cube = [];
        AddSide(cube, Vec3.Right, Vec3.Up, new Color(0.2f, 0.3f, 1));
        AddSide(cube, -Vec3.Right, Vec3.Up, new Color(1, 0.3f, 0.2f));
        AddSide(cube, Vec3.Right, -Vec3.Forward, new Color(0.2f, 1, 0.3f));
        AddSide(cube, Vec3.Right, Vec3.Forward, new Color(1, 1, 0.2f));
        AddSide(cube, -Vec3.Forward, Vec3.Up, new Color(0.2f, 1, 1));
        AddSide(cube, Vec3.Forward, Vec3.Up, new Color(1, 0.2f, 1));
        return cube;
    }

    // Two triangles. `right` and `up` are directions along the side, and it looks away from the middle of the cube.
    static void AddSide(List<Vertex> cube, Vec3 right, Vec3 up, Color color)
    {
        var outward = right.Cross(up);
        var a = outward - right - up;
        var b = outward + right - up;
        var c = outward + right + up;
        var d = outward - right + up;
        List<Vec3> corners = [a, b, c, a, c, d];
        foreach (var corner in corners) cube.Add(new Vertex(corner * 0.5f, 0, color));
    }
}
