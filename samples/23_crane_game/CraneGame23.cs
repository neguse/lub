// A crane game with two claws.
// Run: lub samples/23_crane_game/CraneGame23.csproj
//
// Nothing but contact, friction and weight acts on the prizes: no force pulls one to the claws, and none is ever fixed to them.
// The machine is built like a real one. A carriage on rails carries a head on a single wire, and a coil in the head closes the claws.
//
// Hold space, or the lit button, to move to the right, and once more to move back. The crane does the rest, and cannot go back.
//
// This file has the course of a play. The rest is in the files beside it:
// Field (what stands still), Crane and Claw (the machine), Bears (the prizes), Demo (plays by itself),
// Scene (the picture), Panel (the buttons and the text) and Settings (the window of the owner).

using Lub;
using Lubx;

// A play goes through all of them in this order.
enum Stage { Idle, MoveRight, Ready, MoveBack, Descend, Grab, Lift, Carry, Release, Reset }

class CraneGame23 : IGame
{
    FixedStep step = new FixedStep { };
    Stage stage = Stage.Idle;
    int stageTicks = 0;

    Crane crane = new Crane { };
    Bears bears = new Bears { };
    Demo demo = new Demo { };
    Settings settings = new Settings { };
    int prizes = 0;
    int plays = 0;
    int glowTicks = 0;

    Scene scene = new Scene { };
    Panel panel = new Panel { };
    bool sideView = false;
    // The button on the screen that the mouse went down on
    MoveButton? grabbed = null;
    bool held = false;
    // Waits for the next tick
    bool pressed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 960, Height = 720 });
    }

    public void Frame(float dt)
    {
        if (App.JustLoaded()) scene.MakeModels();
        var (width, height) = Gfx.Size();
        var layout = new PanelLayout(width, height);
        ReadInput(layout);

        var world = Phys3d.World("crane_game", new WorldOptions3d
        {
            Gravity = new Vec3(0, -9.81f, 0),
            FixedDt = step.TickDt(),
            Substeps = 8,
            MaxSteps = 1,
        });
        step.Add(dt);
        while (step.Next()) Tick(world);

        scene.Draw(world, crane, bears, new SceneView(sideView, settings.Inspect, glowTicks / 60f));
        // The scene is on the screen already, and the panel goes on top of it
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        panel.Draw(layout, new PanelText(Lit(), held, sideView, demo.On, Hint(), prizes, plays));
        settings.Draw();
        Ui.Render();
        Gfx.EndPass();
    }

    // The button that can be pressed now.
    MoveButton? Lit()
    {
        if (demo.Playing) return null;
        if (stage == Stage.Idle || stage == Stage.MoveRight) return MoveButton.Right;
        if (stage == Stage.Ready || stage == Stage.MoveBack) return MoveButton.Back;
        return null;
    }

    void ReadInput(PanelLayout layout)
    {
        var mouse = Input.MousePos();
        var click = Input.MousePressed() && !Ui.WantCaptureMouse();
        if (Input.KeyPressed(Key.F2)) settings.Open = !settings.Open;
        if (Input.KeyPressed(Key.Tab) || click && PanelLayout.Inside(layout.View(), mouse)) sideView = !sideView;
        if (click && PanelLayout.Inside(layout.Demo(), mouse)) demo.Toggle(stage == Stage.Idle);

        if (!Input.MouseDown()) grabbed = null;
        held = false;
        if (Lit() is not { } button) return;
        var over = PanelLayout.Inside(layout.Move(button), mouse);
        if (click && over) grabbed = button;
        held = Input.KeyDown(Key.Space) || grabbed == button && over;
        if (Input.KeyPressed(Key.Space) || click && grabbed == button)
        {
            pressed = true;
            // Someone plays now
            demo.On = false;
        }
    }

    void Tick(WorldRef3d world)
    {
        if (glowTicks > 0) glowTicks--;
        Phys3d.Begin(world);
        Field.Declare(world);
        crane.Declare(world, Pull(), step.TickDt());
        bears.Declare(world);
        Advance(world);
        pressed = false;
        Phys3d.Step(world, step.TickDt());

        var won = bears.TakeOut(world);
        if (won > 0) glowTicks = 60;
        prizes += won;
        bears.Restock();
    }

    // The force of the coil that closes the claws.
    float Pull() => stage switch
    {
        Stage.Grab or Stage.Lift => settings.GrabForce,
        Stage.Carry => settings.HoldForce,
        _ => 0,
    };

    void Enter(Stage entered)
    {
        stage = entered;
        stageTicks = 0;
    }

    void Advance(WorldRef3d world)
    {
        stageTicks++;
        var dt = step.TickDt();
        var holds = demo.Playing ? demo.Holds(stage, crane) : held;
        switch (stage)
        {
            case Stage.Idle:
                if (pressed || demo.Wait(world, bears))
                {
                    plays++;
                    Enter(Stage.MoveRight);
                }
                break;
            case Stage.MoveRight:
                if (holds) crane.MoveRight(dt);
                else if (stageTicks > 5) Enter(Stage.Ready);
                break;
            case Stage.Ready:
                if (pressed || demo.Playing) Enter(Stage.MoveBack);
                // After seven seconds a real machine goes on by itself too
                else if (stageTicks > 420) Enter(Stage.Descend);
                break;
            case Stage.MoveBack:
                if (holds) crane.MoveBack(dt);
                else if (stageTicks > 5) Enter(Stage.Descend);
                break;
            case Stage.Descend:
                // The head still swings from the way here
                if (stageTicks > 15) crane.PayOut(dt);
                crane.FeelWire(world);
                if (crane.HasLanded() && stageTicks > 40 || crane.IsAtBottom()) Enter(Stage.Grab);
                break;
            case Stage.Grab:
                // The claws close, and settle on what they hold
                if (stageTicks > 100) Enter(Stage.Lift);
                break;
            case Stage.Lift:
                if (crane.WindUp(dt)) Enter(Stage.Carry);
                break;
            case Stage.Carry:
                if (crane.MoveHome(dt)) Enter(Stage.Release);
                break;
            case Stage.Release:
                if (stageTicks > 70) Enter(Stage.Reset);
                break;
            case Stage.Reset:
                if (stageTicks <= 40) break;
                demo.EndPlay();
                Enter(Stage.Idle);
                break;
        }
    }

    string Hint()
    {
        if (Lit() is { } button)
        {
            return button == MoveButton.Right ? "Hold 1 to move right. Release to stop."
                : "Hold 2 to move back. Release to grab.";
        }
        if (!demo.Playing) return $"The crane is {NameOf(stage)}.";
        return demo.On ? $"DEMO  /  {NameOf(stage)}" : $"Finishing this play  /  {NameOf(stage)}";
    }

    static string NameOf(Stage stage) => stage switch
    {
        Stage.Idle => "idle",
        Stage.MoveRight => "move right",
        Stage.Ready => "ready",
        Stage.MoveBack => "move back",
        Stage.Descend => "descend",
        Stage.Grab => "grab",
        Stage.Lift => "lift",
        Stage.Carry => "carry",
        Stage.Release => "release",
        Stage.Reset => "reset",
    };
}
