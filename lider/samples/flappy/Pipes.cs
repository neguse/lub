// Pipes that scroll in from the right. Between the upper and lower pipe is a gap the bird can pass through.
using Lub;

class Pipe
{
    public const float Width = 0.8f;
    public const float Gap = 2.0f;
    const float Length = 5.0f;

    public required float X;
    public required float GapY;
    public bool Passed = false;

    public bool Hits(Bird bird)
    {
        if (Math.Abs(X - Bird.X) > (Width + Bird.Size) * 0.5f)
            return false;
        var room = (Gap - Bird.Size) * 0.5f;
        return bird.Y > GapY + room || bird.Y < GapY - room;
    }

    public void Draw(Mat4 vp)
    {
        var scale = Mat4.Scale(new Vec3(Width, Length, Width));
        var top = Mat4.Translate(new Vec3(X, GapY + (Gap + Length) * 0.5f, 0)) * scale;
        // TODO(tcs): the shader is an argument of its own now
        // TODO(tcs): Shader of DrawOptions is gone
        Gfx.Draw(Render.Opts.Shader, 36, Render.Cube(vp * top, Render.PipeColor), Render.Opts);
        var bottom =
            Mat4.Translate(new Vec3(X, GapY - (Gap + Length) * 0.5f, 0)) * scale;
        // TODO(tcs): the shader is an argument of its own now
        // TODO(tcs): Shader of DrawOptions is gone
        Gfx.Draw(Render.Opts.Shader, 36, Render.Cube(vp * bottom, Render.PipeColor), Render.Opts);
    }
}

class PipeField
{
    const float Speed = 2.0f;
    const float Spacing = 4.0f;
    const float SpawnX = 7.0f;
    const float EndX = -7.0f;

    public List<Pipe> Pipes = [];
    float t = 0;

    public void Reset()
    {
        Pipes.Clear();
    }

    // Scrolls the pipes and returns the number of pipes that passed the bird
    public int Step(float dt)
    {
        t += dt;
        foreach (var pipe in Pipes)
            pipe.X -= Speed * dt;
        // TODO(tcs): there is no RemoveAll any more: a loop, or Where, Select, OrderBy
        Pipes.RemoveAll(p => p.X < EndX);
        if (Pipes.Count == 0 || Pipes[Pipes.Count - 1].X < SpawnX - Spacing)
            Pipes.Add(new Pipe { X = SpawnX, GapY = Math.Sin(t * 1.7f) * 1.5f });
        var passed = 0;
        foreach (var pipe in Pipes)
        {
            if (!pipe.Passed && pipe.X < Bird.X)
            {
                pipe.Passed = true;
                passed++;
            }
        }
        return passed;
    }

    // The nearest pipe the bird has not fully passed yet
    public Pipe? Next()
    {
        foreach (var pipe in Pipes)
        {
            if (pipe.X + Pipe.Width * 0.5f > Bird.X - Bird.Size * 0.5f)
                return pipe;
        }
        return null;
    }

    public bool Hits(Bird bird)
    {
        foreach (var pipe in Pipes)
        {
            if (pipe.Hits(bird))
                return true;
        }
        return false;
    }

    public void Draw(Mat4 vp)
    {
        foreach (var pipe in Pipes)
            pipe.Draw(vp);
    }
}
