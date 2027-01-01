// Flappy Bird in several files, to run behind lider. Space or a click makes the bird flap.
// The rules are those of samples/17_flappy, with many pipes.
// When nobody flaps for a while, Pilot does it, so that the game goes on while its code is edited.
using Lub;

enum Phase { Ready, Play, Over }

class Flappy : IGame
{
    // The bird dies this far above or below the middle
    const float Ceiling = 3;
    // Seconds before the next round can begin
    const float OverWait = 1;

    static readonly Color Soil = new Color(0.45f, 0.35f, 0.25f);

    Phase phase = Phase.Ready;
    Bird bird = new Bird { };
    PipeField field = new PipeField { };
    Pilot pilot = new Pilot { };
    Render render = new Render { };
    int score = 0;
    int best = 0;
    // Seconds since the end of the round
    float overFor = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
    }

    public void Frame(float dt)
    {
        var manual = Input.KeyPressed(Key.Space) || Input.MousePressed();
        Step(dt, pilot.Flap(manual, dt, bird, field.Next()));

        foreach (var view in render.Views())
        {
            Gfx.BeginPass(new PassOptions { Target = view.Target, ClearColor = Render.Background });
            Draw(view);
            Gfx.EndPass();
        }
    }

    void Step(float dt, bool flap)
    {
        switch (phase)
        {
            case Phase.Ready:
                bird.Hover(dt);
                if (flap || pilot.InCharge())
                {
                    phase = Phase.Play;
                    bird.Flap();
                }
                break;
            case Phase.Play:
                if (flap) bird.Flap();
                bird.Step(dt);
                score += field.Step(dt);
                if (Math.Abs(bird.Y) > Ceiling || field.Hits(bird))
                {
                    phase = Phase.Over;
                    best = Math.Max(best, score);
                    overFor = 0;
                }
                break;
            case Phase.Over:
                overFor += dt;
                if ((flap || pilot.InCharge()) && overFor >= OverWait) Restart();
                break;
        }
    }

    void Restart()
    {
        phase = Phase.Ready;
        score = 0;
        bird.Reset();
        field.Reset();
    }

    void Draw(View view)
    {
        var ground = Mat4.Translate(new Vec3(0, -Ceiling - 2.5f, 0)) * Mat4.Scale(new Vec3(14, 5, 1.5f));
        Gpu.Draw(Render.CubeVertices, (i, k) => Render.Cube(i, view.Camera * ground, Soil), color => color, Render.Options);
        field.Draw(view);
        bird.Draw(view, phase == Phase.Over);
    }
}
