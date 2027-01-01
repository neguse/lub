// The pipes come in on the right, in pairs: one above and one below the gap for the bird.
using Lub;

class Pipe
{
    public const float Width = 0.8f;
    const float Gap = 2;
    const float Length = 5;

    static readonly Color Green = new Color(0.35f, 0.8f, 0.4f);

    public required float X;
    // The middle of the gap
    public required float GapY;
    // Whether the bird has got a point for it
    public bool Passed = false;

    public bool Hits(Bird bird)
    {
        if (Math.Abs(X - Bird.X) > (Width + Bird.Size) * 0.5f) return false;
        var room = (Gap - Bird.Size) * 0.5f;
        return bird.Y > GapY + room || bird.Y < GapY - room;
    }

    public void Draw(View view)
    {
        var size = Mat4.Scale(new Vec3(Width, Length, Width));
        var above = Mat4.Translate(new Vec3(X, GapY + (Gap + Length) * 0.5f, 0)) * size;
        Gpu.Draw(Render.CubeVertices, (i, k) => Render.Cube(i, view.Camera * above, Green), color => color, Render.Options);
        var below = Mat4.Translate(new Vec3(X, GapY - (Gap + Length) * 0.5f, 0)) * size;
        Gpu.Draw(Render.CubeVertices, (i, k) => Render.Cube(i, view.Camera * below, Green), color => color, Render.Options);
    }
}

class PipeField
{
    const float Speed = 2;
    const float Spacing = 4;
    const float StartX = 7;
    const float EndX = -7;

    // From left to right
    List<Pipe> pipes = [];
    float time = 0;

    public void Reset()
    {
        pipes.Clear();
    }

    // Moves the pipes and says how many of them the bird has passed in this frame
    public int Step(float dt)
    {
        time += dt;
        foreach (var pipe in pipes) pipe.X -= Speed * dt;
        if (pipes.Count > 0 && pipes[0].X < EndX) pipes.RemoveAt(0);
        if (pipes.Count == 0 || pipes[pipes.Count - 1].X < StartX - Spacing)
            pipes.Add(new Pipe { X = StartX, GapY = Math.Sin(time * 1.7f) * 1.5f });

        var passed = 0;
        foreach (var pipe in pipes)
        {
            if (pipe.Passed || pipe.X >= Bird.X) continue;
            pipe.Passed = true;
            passed++;
        }
        return passed;
    }

    // The first pipe that is not behind the bird
    public Pipe? Next() => pipes.FirstOrNull(pipe => pipe.X + Pipe.Width * 0.5f > Bird.X - Bird.Size * 0.5f);

    public bool Hits(Bird bird) => pipes.Any(pipe => pipe.Hits(bird));

    public void Draw(View view)
    {
        foreach (var pipe in pipes) pipe.Draw(view);
    }
}
