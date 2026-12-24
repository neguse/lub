// Breakout, a whole game in one file. The arrow keys or A and D move the paddle, space starts the ball, and R starts again.
// Run: lub samples/09_breakout/Breakout09.csproj
using Lub;
using Lubx;

// The same as V in data/09_breakout.vs.slang
record struct Vertex(Vec2 Position, Vec2 Pad, Color Color);

// Everything stands where the shader draws it: (-1, -1) is the lower left of the screen and (1, 1) the upper right
record struct Box(float Left, float Bottom, float Right, float Top);

record struct Brick(Box Box, Color Color);

class Breakout09 : IGame
{
    const int Columns = 11;
    const float BrickGap = 0.018f;
    const float BricksLeft = -0.88f;
    const float BricksRight = 0.88f;
    const float BricksTop = 0.76f;
    const float BrickWidth = (BricksRight - BricksLeft - BrickGap * (Columns - 1)) / Columns;
    const float BrickHeight = 0.06f;

    const float PaddleY = -0.78f;
    const float PaddleWidth = 0.34f;
    const float PaddleHeight = 0.045f;
    const float PaddleSpeed = 1.55f;
    // How far the middle of the paddle can go to a side
    const float PaddleReach = 1 - PaddleWidth * 0.5f - 0.03f;

    const float BallRadius = 0.026f;
    const float BallSpeedX = 0.55f;
    const float BallSpeedY = 0.83f;
    // Seconds after which the ball starts by itself
    const float BallWait = 1;

    const float WallX = 0.96f;
    const float WallTop = 0.90f;

    // One row of bricks for each, from the top
    static readonly List<Color> RowColors = [
        new Color(0.93f, 0.23f, 0.25f),
        new Color(0.96f, 0.62f, 0.16f),
        new Color(0.98f, 0.88f, 0.24f),
        new Color(0.22f, 0.72f, 0.43f),
        new Color(0.14f, 0.63f, 0.86f),
        new Color(0.55f, 0.42f, 0.86f),
    ];

    // The game goes on in steps of 1/60 second, so it plays alike on every screen
    FixedStep step = new FixedStep { };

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
        while (step.Next()) Tick();

        if (Assets.Shader("breakout_shader", "data/09_breakout.vs.slang", "data/09_breakout.fs.slang") is not { } shader) return;

        List<Vertex> vertices = [];
        AddWalls(vertices);
        AddBricks(vertices);
        AddBox(vertices, Paddle(), new Color(0.95f, 0.96f, 0.88f));
        AddCircle(vertices, ballX, ballY, BallRadius, new Color(1, 0.98f, 0.78f));
        AddLivesAndScore(vertices);
        var all = Gfx.FrameData(vertices);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.035f, 0.045f, 0.065f) });
        Gfx.Draw(shader, vertices.Count, [new Binding("verts", all)],
            new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = Blends.Alpha });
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
            var top = BricksTop - row * (BrickHeight + BrickGap);
            for (var column = 0; column < Columns; column++)
            {
                var left = BricksLeft + column * (BrickWidth + BrickGap);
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
        ballY = PaddleY + PaddleHeight * 0.5f + BallRadius + 0.01f;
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
        var paddle = Paddle();
        if (velocityY >= 0 || !BallTouches(paddle)) return;
        var side = (ballX - paddleX) / (PaddleWidth * 0.5f);
        ballY = paddle.Top + BallRadius;
        velocityX = Math.Clamp(side * 0.85f + moved * 2.5f, -0.95f, 0.95f);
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

    Box Paddle() => new Box(
        paddleX - PaddleWidth * 0.5f, PaddleY - PaddleHeight * 0.5f,
        paddleX + PaddleWidth * 0.5f, PaddleY + PaddleHeight * 0.5f);

    static void AddWalls(List<Vertex> vertices)
    {
        var gray = new Color(0.18f, 0.22f, 0.30f);
        AddBox(vertices, new Box(-0.99f, -0.98f, -WallX, 0.93f), gray);
        AddBox(vertices, new Box(WallX, -0.98f, 0.99f, 0.93f), gray);
        AddBox(vertices, new Box(-0.99f, WallTop, 0.99f, 0.93f), gray);
    }

    void AddBricks(List<Vertex> vertices)
    {
        var shine = new Color(1, 1, 1, 0.20f);
        foreach (var brick in bricks)
        {
            var box = brick.Box;
            AddBox(vertices, box, brick.Color);
            AddBox(vertices, new Box(box.Left + 0.006f, box.Top - 0.012f, box.Right - 0.006f, box.Top - 0.006f), shine);
        }
    }

    // Below the paddle: a red point for each life, and a green mark for each brick, up to 12
    void AddLivesAndScore(List<Vertex> vertices)
    {
        for (var i = 0; i < lives; i++)
            AddCircle(vertices, -0.86f + i * 0.07f, -0.92f, 0.018f, new Color(0.92f, 0.34f, 0.36f));
        for (var i = 0; i < Math.Min(score, 12); i++)
        {
            var left = 0.48f + i * 0.035f;
            AddBox(vertices, new Box(left, -0.94f, left + 0.018f, -0.90f), new Color(0.30f, 0.82f, 0.65f));
        }
    }

    static void AddBox(List<Vertex> vertices, Box box, Color color)
    {
        var a = new Vec2(box.Left, box.Bottom);
        var b = new Vec2(box.Right, box.Bottom);
        var c = new Vec2(box.Right, box.Top);
        var d = new Vec2(box.Left, box.Top);
        AddTriangle(vertices, a, b, c, color);
        AddTriangle(vertices, a, c, d, color);
    }

    static void AddCircle(List<Vertex> vertices, float x, float y, float radius, Color color)
    {
        var segments = 20;
        for (var i = 0; i < segments; i++)
        {
            var from = (float)i / segments * Math.PI * 2;
            var to = (float)(i + 1) / segments * Math.PI * 2;
            AddTriangle(vertices, new Vec2(x, y),
                new Vec2(x + Math.Cos(from) * radius, y + Math.Sin(from) * radius),
                new Vec2(x + Math.Cos(to) * radius, y + Math.Sin(to) * radius), color);
        }
    }

    static void AddTriangle(List<Vertex> vertices, Vec2 a, Vec2 b, Vec2 c, Color color)
    {
        vertices.Add(new Vertex(a, Vec2.Zero, color));
        vertices.Add(new Vertex(b, Vec2.Zero, color));
        vertices.Add(new Vertex(c, Vec2.Zero, color));
    }
}
