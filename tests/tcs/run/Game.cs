// Runs 60 times.
// A game: Init once, then Frame. The game goes on after a bug in one frame.
using Lub;

namespace GameRuns;

class Ball
{
    public required float X;
    public required float Speed;
    public List<float> Trail = [];

    public void Step(float dt)
    {
        X += Speed * dt;
        if (X > 1)
        {
            X = 2 - X;
            Speed = -Speed;
        }
        Trail.Add(X);
        if (Trail.Count > 5) Trail.RemoveAt(0);
    }
}

class Bouncing : IGame
{
    List<Ball> balls = [];
    Dictionary<string, int> seen = [];
    int frame = 0;

    public void Init()
    {
        for (var i = 1; i <= 3; i++) balls.Add(new Ball { X = 0, Speed = i * 0.5f });
        Console.WriteLine($"init {balls.Count}");
    }

    public void Frame(float dt)
    {
        frame++;
        foreach (var ball in balls) ball.Step(dt);
        var name = $"{frame % 7}";
        seen[name] = (seen.GetOrNull(name) ?? 0) + 1;
        if (frame % 20 == 0) Console.WriteLine($"{balls[frame / 20].X}");
        Console.WriteLine($"{frame}: {balls.Select(ball => $"{ball.X:F3}/{ball.Trail.Count}").Join(" ")} {seen.Pairs().Select(one => $"{one.Key}{one.Value}").Join("")}");
        if (frame % 10 == 0) balls[frame % 3] = new Ball { X = 0.5f, Speed = 0.25f };
    }
}
