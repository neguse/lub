// The game of 09_breakout with depth: boxes and spheres, seen by a camera that sways a little.
// The arrow keys or A and D move the paddle, space starts the ball, and R starts again.
// Run: lub samples/10_breakout3d/Breakout3d10.csproj
using Lub;
using Lubx;

// The same as V in data/10_breakout3d.vs.slang
record struct Vertex(Vec3 Position, float Pad, Color Color);

// The game itself is flat. x goes to the right, y up, and z only into the picture.
record struct Box(float Left, float Bottom, float Right, float Top);

record struct Brick(Box Box, Color Color);

class Breakout3d10 : IGame
{
    const int Columns = 9;
    const float BrickGapX = 0.035f;
    const float BrickGapY = 0.03f;
    const float BricksLeft = -0.83f;
    const float BricksRight = 0.83f;
    const float BricksTop = 0.70f;
    const float BrickWidth = (BricksRight - BricksLeft - BrickGapX * (Columns - 1)) / Columns;
    const float BrickHeight = 0.075f;
    const float BrickDepth = 0.16f;

    const float PaddleY = -0.76f;
    const float PaddleWidth = 0.38f;
    const float PaddleHeight = 0.055f;
    const float PaddleDepth = 0.24f;
    const float PaddleSpeed = 1.55f;
    // How far the middle of the paddle can go to a side
    const float PaddleReach = 1 - PaddleWidth * 0.5f - 0.05f;

    const float BallRadius = 0.035f;
    const float BallSpeedX = 0.58f;
    const float BallSpeedY = 0.85f;
    // Seconds after which the ball starts by itself
    const float BallWait = 1;

    const float WallX = 0.95f;
    const float WallTop = 0.88f;

    // One row of bricks for each, from the top
    static readonly List<Color> RowColors = [
        new Color(0.95f, 0.24f, 0.28f),
        new Color(0.98f, 0.55f, 0.15f),
        new Color(0.98f, 0.86f, 0.22f),
        new Color(0.22f, 0.70f, 0.40f),
        new Color(0.16f, 0.58f, 0.88f),
    ];

    // The game goes on in steps of 1/60 second, so it plays alike on every screen
    FixedStep step = new FixedStep { };
    float time = 0;

    // Those that are left
    List<Brick> bricks = [];
    float paddleX = 0;
    float ballX = 0;
    float ballY = 0;
    float velocityX = 0;
    float velocityY = 0;
    // The ball lies on the paddle, and has done so for `waited` seconds
    bool onPaddle = true;
    float waited = 0;
    int lives = 3;
    int score = 0;

    public void Init()
    {
        Restart();
    }

    public void Frame(float dt)
    {
        step.Add(dt);
        while (step.Next())
        {
            time += step.TickDt();
            Tick();
        }

        if (Assets.Shader("breakout3d_shader", "data/10_breakout3d.vs.slang", "data/10_breakout3d.fs.slang")
            is not { } shader) return;

        List<Vertex> vertices = [];
        AddRoom(vertices);
        AddBricks(vertices);
        AddBox(vertices, new Vec3(paddleX, PaddleY, -0.10f), new Vec3(PaddleWidth, PaddleHeight, PaddleDepth),
            new Color(0.94f, 0.96f, 0.86f));
        AddSphere(vertices, new Vec3(ballX, ballY, -0.20f), BallRadius, new Color(1, 0.95f, 0.65f));
        AddLivesAndScore(vertices);
        var all = Gfx.FrameData(vertices);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.025f, 0.032f, 0.048f) });
        Gfx.Draw(shader, vertices.Count, [new Binding("verts", all), new Binding("mvp", Camera(time))],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    void Restart()
    {
        paddleX = 0;
        lives = 3;
        score = 0;
        bricks.Clear();
        for (var row = 0; row < RowColors.Count; row++)
        {
            var top = BricksTop - row * (BrickHeight + BrickGapY);
            for (var column = 0; column < Columns; column++)
            {
                var left = BricksLeft + column * (BrickWidth + BrickGapX);
                bricks.Add(new Brick(new Box(left, top - BrickHeight, left + BrickWidth, top), RowColors[row]));
            }
        }
        PutBallOnPaddle();
    }

    void PutBallOnPaddle()
    {
        onPaddle = true;
        waited = 0;
        FollowPaddle();
    }

    void FollowPaddle()
    {
        ballX = paddleX;
        ballY = PaddleY + PaddleHeight * 0.5f + BallRadius + 0.015f;
    }

    void Tick()
    {
        // The step knows of a key that was pressed in a frame without a tick, Input does not
        if (step.KeyPressed(Key.R)) Restart();

        var direction = 0;
        if (Input.KeyDown(Key.Left) || Input.KeyDown(Key.A)) direction--;
        if (Input.KeyDown(Key.Right) || Input.KeyDown(Key.D)) direction++;
        var before = paddleX;
        paddleX = Math.Clamp(paddleX + direction * PaddleSpeed * step.TickDt(), -PaddleReach, PaddleReach);

        if (onPaddle)
        {
            FollowPaddle();
            waited += step.TickDt();
            if (Input.KeyDown(Key.Space) || waited > BallWait) StartBall();
            return;
        }

        ballX += velocityX * step.TickDt();
        ballY += velocityY * step.TickDt();
        BounceOffWalls();
        BounceOffPaddle(paddleX - before);
        HitBrick();

        if (ballY + BallRadius < -1)
        {
            lives--;
            if (lives > 0) PutBallOnPaddle();
            else Restart();
        }
        else if (bricks.Count == 0)
        {
            Restart();
        }
    }

    // To the middle of the screen
    void StartBall()
    {
        onPaddle = false;
        velocityX = paddleX >= 0 ? -BallSpeedX : BallSpeedX;
        velocityY = BallSpeedY;
    }

    void BounceOffWalls()
    {
        if (ballX - BallRadius < -WallX)
        {
            ballX = -WallX + BallRadius;
            velocityX = Math.Abs(velocityX);
        }
        else if (ballX + BallRadius > WallX)
        {
            ballX = WallX - BallRadius;
            velocityX = -Math.Abs(velocityX);
        }
        if (ballY + BallRadius > WallTop)
        {
            ballY = WallTop - BallRadius;
            velocityY = -Math.Abs(velocityY);
        }
    }

    // The ball flies off to the side of the paddle that it hits, and a paddle that moves pushes it along
    void BounceOffPaddle(float moved)
    {
        var top = PaddleY + PaddleHeight * 0.5f;
        var paddle = new Box(paddleX - PaddleWidth * 0.5f, PaddleY - PaddleHeight * 0.5f, paddleX + PaddleWidth * 0.5f, top);
        if (velocityY >= 0 || !BallTouches(paddle)) return;
        var side = (ballX - paddleX) / (PaddleWidth * 0.5f);
        ballY = top + BallRadius;
        velocityX = Math.Clamp(side * 0.9f + moved * 2.5f, -0.98f, 0.98f);
        velocityY = Math.Abs(velocityY);
    }

    // At most one brick in a tick
    void HitBrick()
    {
        if (bricks.IndexOrNull(brick => BallTouches(brick.Box)) is not { } hit) return;
        BounceOff(bricks[hit].Box);
        bricks.RemoveAt(hit);
        score++;
    }

    // Moves the ball out of the box on the nearest side and sends it away from there
    void BounceOff(Box box)
    {
        var left = ballX + BallRadius - box.Left;
        var right = box.Right - (ballX - BallRadius);
        var bottom = ballY + BallRadius - box.Bottom;
        var top = box.Top - (ballY - BallRadius);
        var nearest = Math.Min(Math.Min(left, right), Math.Min(bottom, top));

        if (nearest == left)
        {
            ballX = box.Left - BallRadius;
            velocityX = -Math.Abs(velocityX);
        }
        else if (nearest == right)
        {
            ballX = box.Right + BallRadius;
            velocityX = Math.Abs(velocityX);
        }
        else if (nearest == bottom)
        {
            ballY = box.Bottom - BallRadius;
            velocityY = -Math.Abs(velocityY);
        }
        else
        {
            ballY = box.Top + BallRadius;
            velocityY = Math.Abs(velocityY);
        }
    }

    // Takes the ball for a square, which is good enough for one so small
    bool BallTouches(Box box) =>
        ballX + BallRadius > box.Left && ballX - BallRadius < box.Right
        && ballY + BallRadius > box.Bottom && ballY - BallRadius < box.Top;

    // Instead of the camera, the room moves: it is turned, and pushed away from the eye at the origin.
    static Mat4 Camera(float time)
    {
        var turn = Mat4.RotateX(-0.18f) * Mat4.RotateY(-0.22f + Math.Sin(time * 0.35f) * 0.025f);
        return Projection() * (Mat4.Translate(new Vec3(0, -0.02f, 3.15f)) * turn);
    }

    // As in 08_gltf: 2.05 is the focal length, and the depth goes from 0 (near) to 1 (far)
    static Mat4 Projection()
    {
        var focal = 2.05f;
        var near = 0.1f;
        var far = 40f;
        return Mat4.Zero with
        {
            M00 = focal / (16f / 9),
            M11 = focal,
            M22 = far / (far - near),
            M23 = -far * near / (far - near),
            M32 = 1,
        };
    }

    // A wall behind the game, and three around it
    static void AddRoom(List<Vertex> vertices)
    {
        var gray = new Color(0.22f, 0.27f, 0.36f);
        AddBox(vertices, new Vec3(0, -0.04f, 0.13f), new Vec3(2.05f, 1.95f, 0.04f), new Color(0.05f, 0.07f, 0.11f));
        AddBox(vertices, new Vec3(-1.02f, -0.02f, -0.02f), new Vec3(0.05f, 1.92f, 0.28f), gray);
        AddBox(vertices, new Vec3(1.02f, -0.02f, -0.02f), new Vec3(0.05f, 1.92f, 0.28f), gray);
        AddBox(vertices, new Vec3(0, 0.93f, -0.02f), new Vec3(2.09f, 0.05f, 0.28f), gray);
    }

    void AddBricks(List<Vertex> vertices)
    {
        foreach (var brick in bricks)
        {
            var box = brick.Box;
            var center = new Vec3((box.Left + box.Right) * 0.5f, (box.Bottom + box.Top) * 0.5f, -0.03f);
            AddBox(vertices, center, new Vec3(box.Right - box.Left, box.Top - box.Bottom, BrickDepth), brick.Color);
        }
    }

    // Below the paddle: a red ball for each life, and a green mark for each brick, up to 12
    void AddLivesAndScore(List<Vertex> vertices)
    {
        for (var i = 0; i < lives; i++)
            AddSphere(vertices, new Vec3(-0.88f + i * 0.08f, -0.94f, -0.15f), 0.025f, new Color(0.95f, 0.32f, 0.36f));
        for (var i = 0; i < Math.Min(score, 12); i++)
            AddBox(vertices, new Vec3(0.48f + i * 0.04f, -0.94f, -0.12f), new Vec3(0.022f, 0.055f, 0.04f),
                new Color(0.26f, 0.82f, 0.62f));
    }

    // There is no light. Each side has a brightness of its own, so that the edges can be seen.
    static void AddBox(List<Vertex> vertices, Vec3 center, Vec3 size, Color color)
    {
        var low = center - size * 0.5f;
        var high = center + size * 0.5f;

        // The digits say which side of x, y and z the corner is on
        var p000 = new Vec3(low.X, low.Y, low.Z);
        var p100 = new Vec3(high.X, low.Y, low.Z);
        var p010 = new Vec3(low.X, high.Y, low.Z);
        var p110 = new Vec3(high.X, high.Y, low.Z);
        var p001 = new Vec3(low.X, low.Y, high.Z);
        var p101 = new Vec3(high.X, low.Y, high.Z);
        var p011 = new Vec3(low.X, high.Y, high.Z);
        var p111 = new Vec3(high.X, high.Y, high.Z);

        AddSide(vertices, p000, p100, p110, p010, Shade(color, 1.05f));
        AddSide(vertices, p101, p001, p011, p111, Shade(color, 0.58f));
        AddSide(vertices, p001, p000, p010, p011, Shade(color, 0.72f));
        AddSide(vertices, p100, p101, p111, p110, Shade(color, 0.82f));
        AddSide(vertices, p010, p110, p111, p011, Shade(color, 1.22f));
        AddSide(vertices, p001, p101, p100, p000, Shade(color, 0.48f));
    }

    static void AddSide(List<Vertex> vertices, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Color color)
    {
        List<Vec3> corners = [a, b, c, a, c, d];
        foreach (var corner in corners) vertices.Add(new Vertex(corner, 0, color));
    }

    static void AddSphere(List<Vertex> vertices, Vec3 center, float radius, Color color)
    {
        var rings = 8;
        var segments = 16;
        for (var ring = 0; ring < rings; ring++)
        {
            var low = -Math.PI * 0.5f + (float)ring / rings * Math.PI;
            var high = -Math.PI * 0.5f + (float)(ring + 1) / rings * Math.PI;
            for (var segment = 0; segment < segments; segment++)
            {
                var from = (float)segment / segments * Math.PI * 2;
                var to = (float)(segment + 1) / segments * Math.PI * 2;
                var a = Direction(from, low);
                var b = Direction(to, low);
                var c = Direction(to, high);
                var d = Direction(from, high);
                List<Vec3> directions = [a, b, c, a, c, d];
                foreach (var direction in directions)
                {
                    // Brighter where it looks up or toward the eye
                    var light = 0.70f + Math.Max(direction.Y, 0) * 0.25f + Math.Max(-direction.Z, 0) * 0.18f;
                    vertices.Add(new Vertex(center + direction * radius, 0, Shade(color, light)));
                }
            }
        }
    }

    // The point of the unit sphere at an angle around y and an angle up from the horizon
    static Vec3 Direction(float around, float up) =>
        new Vec3(Math.Cos(around) * Math.Cos(up), Math.Sin(up), Math.Sin(around) * Math.Cos(up));

    static Color Shade(Color color, float light) => new Color(
        Math.Clamp(color.R * light, 0, 1),
        Math.Clamp(color.G * light, 0, 1),
        Math.Clamp(color.B * light, 0, 1),
        color.A);
}
