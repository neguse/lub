// A baseball match that plays by itself. There is nothing to do but to watch.
// Run: lub samples/24_baseball/Baseball24.csproj
//
// What a pitcher throws and how a ball leaves the bat is drawn by lot. All the rest comes out of the play:
// the ball flies with gravity and drag, a fielder has it when his glove gets to it, and a runner is out when the ball is at the base before him.
//
// F2 opens a view of the player, in which every motion can be looked at from all sides.
//
// The files beside this one, from the rules to the picture:
// Match (the course from pitch to pitch), Play (what happens after a hit), ScoreBoard, Pitch (the lots), Ball, Field (the sizes),
// Batting, Fielding, FielderPoses and Runners (the players),
// Body, Pose and Motions (how a player is made and how he moves),
// Director (the camera), Scene, Stadium and Hud (the picture), ModelView (what F2 opens).

using Lub;
using Lubx;

class Baseball24 : IGame
{
    public const int Width = 960;
    public const int Height = 540;

    FixedStep step = new FixedStep { };
    Match match = new Match { };
    Director director = new Director { };
    Scene scene = new Scene { };
    Hud hud = new Hud { };
    ModelView modelView = new ModelView { };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
        match.SetUp();
    }

    public void Frame(float dt)
    {
        if (App.JustLoaded()) scene.MakeMeshes();
        if (Input.KeyPressed(Key.F2)) modelView.IsOpen = !modelView.IsOpen;
        if (modelView.IsOpen)
        {
            modelView.Draw(scene, match.Batter.Contact, dt);
            return;
        }
        step.Add(dt);
        while (step.Next())
        {
            match.Tick(step.TickDt());
            director.Tick(match, step.TickDt());
        }
        scene.Draw(match, director.Shot);
        // The scene is on the screen already, and the text goes on top of it
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        hud.Draw(match.Board, match.Runners);
        Gfx.EndPass();
    }
}
