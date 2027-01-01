// A game to begin with: Flappy Bird with a cube. Space or a click makes it jump.
//   lub Game.csproj                      runs it. Save this file, and the running game changes.
//   lub export web Game.csproj -o dist   makes a web page of it. lub --help has the other targets.
// The paths of files are as seen from this directory.
using Lub;
using Lubx;

record struct Vertex(Vec3 Position, Color Color);

// A pair of pipes, one above and one below the gap
record struct Pipe(float X, float GapY);

// lub makes one object of this class. What the game remembers from frame to frame stands in its fields.
class Game : IGame
{
    const float Gravity = 8;
    const float FlapSpeed = 3;
    // The cube dies this far above or below the middle of the screen
    const float Ceiling = 3;

    const float PipeSpeed = 2;
    const float PipeStart = 5;
    const float PipeEnd = -3;
    const float HalfGap = 1;

    // The corners of a cube with sides of 1
    List<Vertex> cube = [];

    float time = 0;
    float playerY = 0;
    float velocityY = 0;
    Pipe pipe = new Pipe(PipeStart, 0);
    int score = 0;
    bool dead = false;

    // Runs once, before the first frame
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
        cube = Cube();
    }

    // Runs for every picture. dt is the time since the one before, in seconds: what moves, moves by its speed times dt.
    public void Frame(float dt)
    {
        time += dt;

        // A finger on a touch screen is the left mouse button
        var flap = Input.KeyPressed(Key.Space) || Input.MousePressed();
        if (!dead) Fly(dt, flap);
        else if (flap) Restart();

        var camera = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 0, -8), Target = Vec3.Zero });
        var pipeSize = Mat4.Scale(new Vec3(0.8f, 5, 0.8f));
        // From the corners of the cube to the screen, for each of the three that are drawn
        List<Mat4> places = [
            camera * Mat4.Translate(new Vec3(-2, playerY, 0)) * Mat4.RotateY(-time * 3) * Mat4.Scale(Vec3.Splat(0.4f)),
            camera * Mat4.Translate(new Vec3(pipe.X, pipe.GapY + 3.5f, 0)) * pipeSize,
            camera * Mat4.Translate(new Vec3(pipe.X, pipe.GapY - 3.5f, 0)) * pipeSize,
        ];

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.15f) });
        // The GPU runs two functions: one for corner i of cube k, and one for each pixel, which gets the color that the corners pass
        Gpu.Draw(cube.Count, (i, k) => Corner(cube[i], places[k]), color => color,
            new DrawOptions { Cull = GfxCull.None }, many: places.Count);
        Gfx.EndPass();
    }

    static Corner<Color> Corner(Vertex vertex, Mat4 place) =>
        new Corner<Color>(place * Vec4.FromVec3(vertex.Position, 1), vertex.Color);

    // One frame of a cube that is alive
    void Fly(float dt, bool flap)
    {
        if (flap) velocityY = FlapSpeed;
        velocityY -= Gravity * dt;
        playerY += velocityY * dt;

        pipe = pipe with { X = pipe.X - PipeSpeed * dt };
        if (pipe.X < PipeEnd)
        {
            pipe = new Pipe(PipeStart, Math.Sin(time * 1.7f) * 1.5f);
            score++;
        }

        var atPipe = Math.Abs(pipe.X) < 1;
        var outsideGap = playerY > pipe.GapY + HalfGap || playerY < pipe.GapY - HalfGap;
        dead = Math.Abs(playerY) > Ceiling || (atPipe && outsideGap);
    }

    void Restart()
    {
        dead = false;
        playerY = 0;
        velocityY = 0;
        pipe = pipe with { X = PipeStart };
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
        foreach (var corner in corners) cube.Add(new Vertex(corner * 0.5f, color));
    }
}
