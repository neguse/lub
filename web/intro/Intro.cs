// lub, introduced by a lub game.
// Seven pages stand side by side in one world, and the camera flies from one to the next.
//   lub Intro.csproj                      runs it, and takes in each change of this code
//   lub export web Intro.csproj -o out    makes one HTML page of it
using Lub;

class Intro : IGame
{
    // Seconds of a flight to another page, and to the next stop of the same page
    const float FarFlight = 1.5f;
    const float NearFlight = 1;

    static readonly List<IScene> Scenes = [
        new Cover { }, new Why { }, new PathScene { }, new Respect { }, new Stack { },
        new Try { }, new Source { },
    ];
    static readonly List<Key> Onward = [Key.Right, Key.Space, Key.Enter, Key.PageDown];
    static readonly List<Key> Backward = [Key.Left, Key.Backspace, Key.PageUp];

    Stage stage = new Stage { };
    // The deck is this line of stops, and we are at one of them
    List<Stop> stops = [];
    int at = 0;
    // Seconds since we turned to this page
    float pageTime = 0;

    // The camera of the last frame
    Shot camera = new Shot(Vec3.Zero, Vec3.Forward);
    // The flight to where we are: how much of it is done, where it began,
    // and the stop that it leaves when that is on another page
    float flown = 1;
    Shot start = new Shot(Vec3.Zero, Vec3.Forward);
    Stop? left = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Hud.W, Height = Hud.H });
    }

    public void Frame(float dt)
    {
        if (App.JustLoaded()) Load();
        pageTime += dt;
        stage.Begin(dt);
        Steer();
        Fly(dt);

        // lub export runs one frame and packs what it used, so this frame has to show every stop
        var shown = App.Exporting() ? stops : [stops[at]];
        stage.Open(camera);
        if (left is { } leaving) SceneAt(leaving, false).Draw(stage);
        foreach (var stop in shown) SceneAt(stop, true).Draw(stage);
        stage.Close();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        // The words wait until the camera is almost there
        var hud = stage.Hud;
        hud.Alpha = MathUtil.Saturate((pageTime - (IsFlying() ? 0.9f : 0)) / 0.45f);
        foreach (var stop in shown) SceneAt(stop, true).Overlay(stage);
        hud.Alpha = 1;
        DrawBar(hud);
        hud.End();
        Ui.Render();
        Gfx.EndPass();

        if (stage.Asked is { } step) Go(StopOf(new Stop(stops[at].Page, step)));
        // A press that nobody took turns the page
        if (hud.TakePress()) Go(at + 1);
    }

    void Load()
    {
        stage.Load();
        stops = [];
        for (var page = 0; page < Scenes.Count; page++)
        {
            var scene = Scenes[page];
            scene.Load();
            for (var step = 0; step < scene.Steps(); step++) stops.Add(new Stop(page, step));
        }
        at = Math.Min(at, stops.Count - 1);
    }

    // The scene of a stop, with the stage set for it
    IScene SceneAt(Stop stop, bool isCurrent)
    {
        stage.Set(stop, isCurrent, !IsFlying());
        return Scenes[stop.Page];
    }

    int StopOf(Stop wanted) => stops.IndexOrNull(stop => stop == wanted) ?? at;

    bool IsFlying() => flown < 1;

    // ---- the flight

    void Go(int to)
    {
        if (to < 0 || to >= stops.Count || to == at) return;
        var from = stops[at];
        at = to;
        // A flight begins where the camera is, even in the middle of another one
        start = camera;
        flown = 0;
        if (stops[at].Page == from.Page) return;
        left = from;
        pageTime = 0;
        Scenes[stops[at].Page].Enter(stage);
    }

    void Fly(float dt)
    {
        var stop = stops[at];
        var goal = Scenes[stop.Page].Shot(stop.Step).Move(Stage.Place(stop.Page));
        flown = Math.Min(1, flown + dt / (left == null ? NearFlight : FarFlight));
        if (!IsFlying())
        {
            left = null;
            camera = goal;
            return;
        }
        // The camera rises on its way, higher on a longer one
        var height = left == null ? 0.6f : Math.Abs(goal.Target.X - start.Target.X) * 0.16f;
        var part = Kit.EaseInOut(flown);
        var up = Vec3.Up * (Math.Sin(part * Math.PI) * height);
        var way = start.Lerp(goal, part);
        camera = way with { Eye = way.Eye + up, Target = way.Target + up * 0.4f };
    }

    // ---- the keys, and the bar at the bottom: an arrow to each side of a dash for each page

    const float BarY = 858;
    const float Dash = 30;
    const float DashGap = 10;
    // The dash of the current page is this much longer
    const float Longer = 22;

    static float BarLeft() => (Hud.W - Scenes.Count * (Dash + DashGap) + DashGap - Longer) * 0.5f;

    static float ArrowX(bool onward) => onward ? Hud.W - BarLeft() + 46 : BarLeft() - 46;

    static Area ArrowArea(bool onward) => new Area(ArrowX(onward) - 22, BarY - 22, 44, 44);

    Area DashArea(int page)
    {
        var current = stops[at].Page;
        var x = BarLeft() + page * (Dash + DashGap) + (page > current ? Longer : 0);
        return new Area(x, BarY - 12, page == current ? Dash + Longer : Dash, 24);
    }

    void Steer()
    {
        if (Onward.Any(key => Input.KeyPressed(key))) Go(at + 1);
        if (Backward.Any(key => Input.KeyPressed(key))) Go(at - 1);
        if (Input.KeyPressed(Key.Home)) Go(0);
        if (Input.KeyPressed(Key.End)) Go(stops.Count - 1);

        var hud = stage.Hud;
        if (hud.Pressed(ArrowArea(true))) Go(at + 1);
        if (hud.Pressed(ArrowArea(false))) Go(at - 1);
        for (var page = 0; page < Scenes.Count; page++)
        {
            if (hud.Pressed(DashArea(page))) Go(StopOf(new Stop(page, 0)));
        }
    }

    void DrawBar(Hud hud)
    {
        var current = stops[at].Page;
        for (var page = 0; page < Scenes.Count; page++)
        {
            var area = DashArea(page);
            var color = page == current ? Hud.Accent : hud.Over(area) ? Hud.Dim : Hud.Line;
            hud.Fill(area with { Y = BarY - 3, H = 6 }, color);
        }
        DrawArrow(hud, "<", false, at > 0);
        DrawArrow(hud, ">", true, at < stops.Count - 1);
        var count = $"{current + 1} / {Scenes.Count}";
        hud.Write(hud.Mono, count, ArrowX(true) + 40, BarY + 5, 15, Hud.Dim);
    }

    static void DrawArrow(Hud hud, string sign, bool onward, bool leadsOn)
    {
        var x = ArrowX(onward);
        hud.Disc(x, BarY, 21, Hud.Button with { A = leadsOn ? 0.95f : 0.35f });
        var color = hud.Over(ArrowArea(onward)) ? Hud.Accent : Hud.Fg;
        hud.Write(hud.Mono, sign, onward ? x - 6 : x - 7, BarY + 7, 22, color);
    }
}
