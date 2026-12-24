// Bowling.
// Run: lub samples/25_bowling/Bowling25.csproj
//
// The lane, the ball and the pins have the size and the weight of real ones, and after the throw only the physics moves them.
// The front two thirds of the lane are oiled.
// There a ball that turns to the side only slides, and it starts to curve on the dry boards behind them, as a real hook does.
//
// A throw takes four presses of space or of the mouse: position, angle, hook and power.
// When nobody presses for four seconds, the game plays by itself.
//
// This file has the course of the game. The rest is in the files beside it:
// Throw (what the presses set), ScoreSheet (the rules), AutoPlayer, Lane, Rack and Ball (what the physics knows, and the models),
// View (the camera), Scene and Hall (the picture) and Hud.

using Lub;
using Lubx;

// The four presses of a throw, and what comes after it.
enum Stage { Aim, Angle, Hook, Power, Roll, Settle, Score, End }

class Bowling25 : IGame
{
    public const int Width = 960;
    public const int Height = 540;

    FixedStep step = new FixedStep { };
    float time = 0;

    Stage stage = Stage.Aim;
    int stageTicks = 0;
    Throw aim = new Throw(0, 0, 0, 0);
    AutoPlayer auto = new AutoPlayer { };

    Rack rack = new Rack { };
    ScoreSheet sheet = new ScoreSheet { };
    AfterRoll next = AfterRoll.KeepPins;
    bool inGutter = false;
    int stalledTicks = 0;

    View view = new View(new Vec3(0, 0.46f, -1.8f), new Vec3(0, 0.20f, 8), MathUtil.Radians(38));
    Scene scene = new Scene { };
    Hud hud = new Hud { };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
        rack.SetUp();
    }

    public void Frame(float dt)
    {
        if (App.JustLoaded()) scene.MakeModels();
        var world = Phys3d.World("bowling", new WorldOptions3d
        {
            Gravity = new Vec3(0, -9.81f, 0),
            FixedDt = step.TickDt(),
            Substeps = 8,
            MaxSteps = 1,
        });
        step.Add(dt);
        while (step.Next()) Tick(world);

        scene.Draw(world, stage, aim, rack, view);
        // The scene is on the screen already, and the text goes on top of it
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        hud.Draw(stage, aim, sheet, auto.Playing);
        Gfx.EndPass();
    }

    void Tick(WorldRef3d world)
    {
        time += step.TickDt();
        hud.Tick(step.TickDt());
        Phys3d.Begin(world);
        Advance(world);
        Lane.Declare(world);
        rack.Declare(world);
        if (stage == Stage.Roll || stage == Stage.Settle) Ball.Declare(world, aim);
        Phys3d.Step(world, step.TickDt());

        Vec3? ball = world.StateOf(Ball.Key) is { } state ? state.Position : null;
        var pace = stage >= Stage.Roll ? 9 : 5;
        view = view.Lerp(View.Of(stage, aim, ball, time), pace * step.TickDt());
    }

    void Enter(Stage entered)
    {
        stage = entered;
        stageTicks = 0;
    }

    void Advance(WorldRef3d world)
    {
        stageTicks++;
        var pressed = step.KeyPressed(Key.Space) || step.MousePressed();
        if (pressed) pressed = !auto.TakeOver();
        switch (stage)
        {
            case Stage.Aim:
                if (auto.Playing && stageTicks == 1) auto.ChooseThrow();
                aim = aim with { X = 0.42f * Math.Sin(stageTicks * 0.030f) };
                if (pressed || auto.Presses(stage, aim))
                {
                    aim = aim with { Angle = 0, Hook = 0 };
                    Enter(Stage.Angle);
                }
                else if (!auto.Playing)
                {
                    auto.Wait();
                }
                break;
            case Stage.Angle:
                aim = aim with { Angle = 0.10f * Math.Sin(stageTicks * 0.045f) };
                if (Locks(pressed)) Enter(Stage.Hook);
                break;
            case Stage.Hook:
                aim = aim with { Hook = 38 * Math.Sin(stageTicks * 0.05f) };
                if (Locks(pressed)) Enter(Stage.Power);
                break;
            case Stage.Power:
                aim = aim with { Power = 0.5f - 0.5f * Math.Cos(stageTicks * 0.055f) };
                if (Locks(pressed)) LetGo();
                break;
            case Stage.Roll:
                Roll(world);
                break;
            case Stage.Settle:
                // The pins need some time to fall, and one that wobbles for long is not waited for
                if (stageTicks > 45 && rack.Speed(world) < 0.08f || stageTicks > 300) Count(world);
                break;
            case Stage.Score:
                if (stageTicks > 90) Prepare();
                break;
            case Stage.End:
                if (stageTicks > 360) StartAgain();
                break;
        }
    }

    // A press that comes right after the last one does not count, so that one press does not lock two things.
    bool Locks(bool pressed) => (pressed || auto.Presses(stage, aim)) && stageTicks > 8;

    void LetGo()
    {
        inGutter = false;
        stalledTicks = 0;
        Enter(Stage.Roll);
    }

    void Roll(WorldRef3d world)
    {
        var over = stageTicks > 780;
        if (world.StateOf(Ball.Key) is { } ball)
        {
            var at = ball.Position;
            if (Math.Abs(at.X) > Lane.HalfWidth + 0.02f && at.Y < 0.09f) inGutter = true;
            // A ball that stops before the pins will not get there any more
            var speed = new Vec2(ball.Velocity.X, ball.Velocity.Z).Length();
            stalledTicks = speed < 0.12f && at.Z < Lane.DeckEnd - 0.6f ? stalledTicks + 1 : 0;
            var inPit = at.Y < -0.25f;
            if (inPit || stalledTicks > 50) over = true;
        }
        if (over) Enter(Stage.Settle);
    }

    void Count(WorldRef3d world)
    {
        var fallen = rack.Sweep(world);
        var cleared = rack.Standing().Count == 0;
        var frame = sheet.Frame;
        next = sheet.Add(fallen, cleared);
        hud.Announce(NameOf(fallen, sheet.Marks(frame)));
        Enter(Stage.Score);
    }

    // marks is how the frame stands on the sheet, with this roll at its end. Ten pins after a gutter ball are a spare.
    string NameOf(int fallen, string marks)
    {
        if (marks.EndsWith("X")) return "STRIKE!";
        if (marks.EndsWith("/")) return "SPARE!";
        if (fallen == 0) return inGutter ? "GUTTER" : "NO PINS";
        return $"{fallen} PINS";
    }

    void Prepare()
    {
        if (next == AfterRoll.NewPins) rack.SetUp();
        Enter(next == AfterRoll.GameOver ? Stage.End : Stage.Aim);
    }

    void StartAgain()
    {
        sheet = new ScoreSheet { };
        rack.SetUp();
        Enter(Stage.Aim);
    }
}
