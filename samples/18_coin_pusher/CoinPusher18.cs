// Coin pusher: a pusher slides over a shelf full of coins and shoves them onto a tray, and what falls over the front edge of the tray is won.
// The front third of the tray has no walls, and coins that fall off its sides are lost.
// Once in a while a coin drops by itself, and every few times it is a large one that counts five.
// The score lies in front of the tray as coins: a row of tens and a row of ones.
//
// Run: lub samples/18_coin_pusher/CoinPusher18.csproj
// Click or tap: drop a coin there. Left and right (or A and D) move the marker, space drops.

using Lub;
using Lubx;

// Glow is for how many ticks the edge of the tray glows when such a coin is won.
record struct CoinKind(int Value, float Radius, float Height, Color Color, int Glow);

class Coin
{
    public required CoinKind Kind;
    // One of 0 to MaxCoins - 1 that no other coin has. It names the body in the physics.
    public required int Slot;
    // How many coins came before it. It tells the body from the one that had the slot before.
    public required int Number;
    public required Vec3 Start;
    // Where it is now
    public required Mat4 Pose;
    // Ticks for which it is still bright after a hit
    public int Flash = 0;
    public bool Fallen = false;
}

// A box that stands still
record struct Block(string Key, Vec3 Center, Vec3 HalfSize, float Friction, Color Color);

class CoinPusher18 : IGame
{
    const int MaxCoins = 80;
    static readonly CoinKind Normal = new CoinKind(1, 0.17f, 0.07f, new Color(0.85f, 0.68f, 0.2f), 16);
    static readonly CoinKind Bonus = new CoinKind(5, 0.27f, 0.1f, new Color(1, 0.9f, 0.35f), MaxGlow);
    const int MaxGlow = 45;

    // Coins drop along this line, up to DropRange to both sides
    const float DropY = 1.35f;
    const float DropZ = -1;
    const float DropRange = 1.3f;
    // Ticks between two coins that drop by themselves, and how many of these there are for one bonus coin
    const int AutoInterval = 75;
    const int BonusEvery = 6;

    static readonly Color Gray = new Color(0.42f, 0.45f, 0.5f);
    static readonly Color Dark = new Color(0.22f, 0.24f, 0.28f);
    static readonly Color Cabinet = new Color(0.16f, 0.17f, 0.21f);

    // The physics and the picture are made from the same boxes. +z is toward the player.
    static readonly List<Block> Blocks =
    [
        // The pusher slides on the shelf, and coins fall from it onto the tray, which is not deep, so that they soon reach its front edge
        new Block("shelf", new Vec3(0, 0.3f, -1.7f), new Vec3(1.5f, 0.3f, 0.9f), 0.45f, Gray),
        new Block("tray", new Vec3(0, 0.05f, -0.15f), new Vec3(1.5f, 0.05f, 0.65f), 0.22f, Gray),
        // Beside the shelf, beside the back of the tray, and behind both
        new Block("wall:0", new Vec3(-1.58f, 0.5f, -1.7f), new Vec3(0.08f, 0.5f, 0.9f), 0.2f, Dark),
        new Block("wall:1", new Vec3(1.58f, 0.5f, -1.7f), new Vec3(0.08f, 0.5f, 0.9f), 0.2f, Dark),
        new Block("wall:2", new Vec3(-1.58f, 0.28f, -0.35f), new Vec3(0.08f, 0.28f, 0.45f), 0.2f, Dark),
        new Block("wall:3", new Vec3(1.58f, 0.28f, -0.35f), new Vec3(0.08f, 0.28f, 0.45f), 0.2f, Dark),
        new Block("wall:4", new Vec3(0, 0.8f, -2.68f), new Vec3(1.5f, 0.8f, 0.08f), 0.2f, Dark),
    ];
    static readonly Vec3 PusherHalfSize = new Vec3(1.45f, 0.22f, 0.55f);

    FixedStep step = new FixedStep { };
    int ticks = 0;
    // From the oldest to the newest
    List<Coin> coins = [];
    int coinsMade = 0;
    int autoDrops = 0;
    int score = 0;
    Mat4 pusherPose = Mat4.Identity;
    // The x at which the next coin drops
    float dropX = 0;
    // Ticks for which the marker is still larger after a drop, and the edge of the tray still glows after a win
    int markerPulse = 0;
    int glow = 0;

    Renderer3d renderer = new Renderer3d { Key = "cp18" };
    Mesh3d cube = new Mesh3d { Key = "cp_cube" };
    Mesh3d cylinder = new Mesh3d { Key = "cp_cyl" };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
        FillTable();
    }

    // An empty table is dull for minutes. The denser it is, the sooner one more coin pushes another over the edge.
    // The remainders scatter the coins a little, in the same way every time.
    void FillTable()
    {
        for (var i = 0; i < 10; i++)
        {
            var row = i / 5;
            AddCoin(Normal, new Vec3(
                -1.2f + i % 5 * 0.6f + i * 137 % 23 * 0.01f,
                0.75f + row * 0.12f,
                -1.15f + row * 0.28f));
        }
        for (var i = 0; i < 18; i++)
        {
            var row = i / 6;
            AddCoin(Normal, new Vec3(
                -1.1f + i % 6 * 0.44f + i * 251 % 17 * 0.01f,
                0.25f + row * 0.02f,
                -0.42f + row * 0.36f + i * 89 % 13 * 0.01f));
        }
        for (var i = 0; i < 4; i++)
        {
            AddCoin(Normal, new Vec3(-0.85f + i * 0.57f + i * 173 % 11 * 0.01f, 0.22f, 0.34f));
        }
    }

    public void Frame(float dt)
    {
        if (App.JustLoaded())
        {
            cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
            cylinder.SetParts([Shapes.Cylinder(Vec3.Zero, 1, 1, Color.White, 24)]);
        }
        BeginPicture();
        if (renderer.ViewProj is { } viewProj) FollowPointer(viewProj);

        step.Add(dt);
        while (step.Next()) Tick();

        DrawMachine();
        DrawCoins();
        DrawScore();
        DrawMarker();
        renderer.End();
    }

    // --- Game ---

    // The marker goes where the pointer goes, and stays where the keys have moved it while the pointer rests.
    void FollowPointer(Mat4 viewProj)
    {
        if (Input.MouseDelta() == Vec2.Zero && !Input.MousePressed()) return;
        // The line on which coins drop is parallel to the screen, so two of its points tell where all the others are
        var a = viewProj * new Vec4(-1, DropY, DropZ, 1);
        var b = viewProj * new Vec4(1, DropY, DropZ, 1);
        var from = a.X / a.W;
        var to = b.X / b.W;
        var pointer = Input.MousePos().X / Gfx.Size().Width * 2 - 1;
        dropX = Math.Clamp(-1 + 2 * (pointer - from) / (to - from), -DropRange, DropRange);
    }

    void Tick()
    {
        markerPulse = Math.Max(markerPulse - 1, 0);
        glow = Math.Max(glow - 1, 0);
        coins = coins.Where(coin => !coin.Fallen);
        foreach (var coin in coins) coin.Flash = Math.Max(coin.Flash - 1, 0);

        DropCoins();
        Simulate();
        ticks++;
    }

    void DropCoins()
    {
        // The camera looks along -z, so +x is on the left of the screen
        if (Input.KeyDown(Key.Left) || Input.KeyDown(Key.A)) dropX = Math.Min(dropX + 0.04f, DropRange);
        if (Input.KeyDown(Key.Right) || Input.KeyDown(Key.D)) dropX = Math.Max(dropX - 0.04f, -DropRange);
        if (step.MousePressed() || step.KeyPressed(Key.Space))
        {
            AddCoin(Normal, new Vec3(dropX, DropY, DropZ));
            markerPulse = 8;
        }
        if (ticks % AutoInterval == 10)
        {
            autoDrops++;
            var x = -1 + ticks * 7919 % 2000 / 1000.0f;
            AddCoin(autoDrops % BonusEvery == 0 ? Bonus : Normal, new Vec3(x, DropY, DropZ));
        }
    }

    // When there are too many coins, the oldest one makes room.
    void AddCoin(CoinKind kind, Vec3 start)
    {
        if (coins.Count == MaxCoins) coins.RemoveAt(0);
        var slot = 0;
        while (coins.Any(coin => coin.Slot == slot)) slot++;
        coins.Add(new Coin
        {
            Kind = kind,
            Slot = slot,
            Number = coinsMade,
            Start = start,
            Pose = Mat4.Translate(start),
        });
        coinsMade++;
    }

    // --- Physics ---

    void Simulate()
    {
        var world = Phys3d.World("coin_pusher",
            new WorldOptions3d { Gravity = new Vec3(0, -10, 0), FixedDt = step.TickDt() });
        Phys3d.Begin(world);
        foreach (var block in Blocks) DeclareBlock(world, block);
        var pusher = DeclarePusher(world);
        var bodies = coins.Select(coin => DeclareCoin(world, coin));
        Phys3d.Step(world, step.TickDt());

        pusherPose = Renderer3d.PoseMat(Phys3d.BodyState(pusher));
        Dictionary<string, Coin> byKey = [];
        for (var i = 0; i < coins.Count; i++)
        {
            var coin = coins[i];
            var state = Phys3d.BodyState(bodies[i]);
            coin.Pose = Renderer3d.PoseMat(state);
            if (state.Position.Y < -1.2f) Fall(coin, state.Position);
            byKey[BodyKey(coin)] = coin;
        }
        foreach (var contact in Phys3d.Contacts(world, Phys3dEventKind.Begin))
        {
            if (byKey.GetOrNull(contact.A.Body) is { } a) a.Flash = 9;
            if (byKey.GetOrNull(contact.B.Body) is { } b) b.Flash = 9;
        }
    }

    // It counts only when it fell over the front edge.
    void Fall(Coin coin, Vec3 at)
    {
        coin.Fallen = true;
        if (at.Z <= 0.45f) return;
        score += coin.Kind.Value;
        glow = Math.Max(glow, coin.Kind.Glow);
    }

    static void DeclareBlock(WorldRef3d world, Block block)
    {
        var body = Phys3d.Body(world, block.Key, new BodyOptions3d { Position = block.Center });
        Phys3d.Shape(body, "solid",
            new BoxShape3d { HalfSize = block.HalfSize },
            new ShapeOptions { Friction = block.Friction });
    }

    BodyRef3d DeclarePusher(WorldRef3d world)
    {
        var body = Phys3d.Body(world, "pusher",
            new BodyOptions3d { Type = Phys3dBodyType.Kinematic, Position = PusherAt(0) });
        Phys3d.Shape(body, "solid", new BoxShape3d { HalfSize = PusherHalfSize }, new ShapeOptions { Friction = 0.7f });
        // Moved by a target it has a speed, and so it pushes the coins and drags them along
        Phys3d.SetTarget(body, PusherAt(ticks * step.TickDt()), Quat.Identity, step.TickDt());
        return body;
    }

    static Vec3 PusherAt(float seconds) => new Vec3(0, 0.82f, -1.7f + 0.38f * Math.Sin(seconds * 1.35f));

    static string BodyKey(Coin coin) => $"coin:{coin.Slot}";

    static BodyRef3d DeclareCoin(WorldRef3d world, Coin coin)
    {
        var body = Phys3d.Body(world, BodyKey(coin), new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            Version = coin.Number,
            Position = coin.Start,
            Rotation = Quat.FromAxisAngle(Vec3.Up, coin.Slot * 0.61803f % 6.283f),
        });
        Phys3d.Shape(body, "solid",
            new CylinderShape3d { Height = coin.Kind.Height, Radius = coin.Kind.Radius, Sides = 20 },
            new ShapeOptions { Friction = 0.22f, ContactEvents = true });
        return body;
    }

    // --- Picture ---

    // The numbers of the light are given in every frame, so that a change of them is seen as soon as this file is saved.
    void BeginPicture()
    {
        // As dark as an arcade, with a light over the machine
        renderer.Background = new Color(0.035f, 0.045f, 0.06f);
        renderer.Light.Dir = new Vec3(-0.25f, 1, 0.5f);
        renderer.Light.Intensity = 1.2f;
        renderer.Sky.Top = new Color(0.32f, 0.35f, 0.44f);
        renderer.Sky.Bottom = new Color(0.10f, 0.10f, 0.12f);
        renderer.Sky.Intensity = 0.45f;
        renderer.Shadow.Extent = 3;
        // Coins are thin: with the usual number their shadows would begin away from them
        renderer.Shadow.Bias = 0.0001f;
        renderer.Begin(new Camera
        {
            Eye = new Vec3(0, 3.3f, 4.4f),
            Target = new Vec3(0, -0.35f, -0.35f),
            Fov = MathUtil.Radians(44),
            Far = 50,
        });
    }

    void DrawMachine()
    {
        foreach (var block in Blocks) DrawBox(Mat4.Translate(block.Center), block.HalfSize, block.Color);
        // The front of the cabinet, and the shallow box in which the score lies
        DrawBox(Mat4.Translate(new Vec3(0, -0.55f, 0.53f)), new Vec3(1.58f, 0.62f, 0.05f), Cabinet);
        DrawBox(Mat4.Translate(new Vec3(-0.82f, -0.78f, 1.28f)), new Vec3(0.8f, 0.05f, 0.42f), Dark);
        DrawBox(pusherPose, PusherHalfSize, new Color(0.85f, 0.45f, 0.15f));
    }

    void DrawCoins()
    {
        foreach (var coin in coins)
        {
            var light = coin.Flash > 0 ? 0.25f : 0;
            var color = coin.Kind.Color;
            DrawDisc(coin.Pose, coin.Kind.Radius, coin.Kind.Height,
                new Color(color.R + light, color.G + light, color.B + light));
        }
        if (glow > 0)
        {
            // A color above 1 blooms
            var strength = (float)glow / MaxGlow;
            DrawBox(Mat4.Translate(new Vec3(0, 0.13f, 0.53f)), new Vec3(1.5f, 0.025f + 0.06f * strength, 0.05f),
                new Color(1.4f, 1.3f, 0.7f + 0.6f * strength));
        }
    }

    void DrawScore()
    {
        var tens = Math.Min(score / 10, 13);
        for (var i = 0; i < tens; i++)
        {
            DrawDisc(Mat4.Translate(new Vec3(-1.25f + i * 0.21f, -0.62f, 1.08f)), 0.14f, 0.05f, new Color(1, 0.82f, 0.25f));
        }
        for (var i = 0; i < score % 10; i++)
        {
            DrawDisc(Mat4.Translate(new Vec3(-1.25f + i * 0.19f, -0.68f, 1.45f)), 0.09f, 0.035f, new Color(0.85f, 0.68f, 0.2f));
        }
    }

    // A coin of glass where the next one will drop
    void DrawMarker()
    {
        var size = 1 + markerPulse * 0.07f;
        renderer.Draw(cylinder,
            Mat4.Translate(new Vec3(dropX, DropY, DropZ)) * DiscScale(Normal.Radius * size, Normal.Height * size),
            new Draw3dOptions { Tint = new Color(0.55f, 0.78f, 0.95f, 0.55f), Blend = Blends.Alpha });
    }

    // The cube reaches from -1 to 1, so half a size is its scale. The cylinder has the radius 1 and the height 1.
    void DrawBox(Mat4 pose, Vec3 halfSize, Color color)
    {
        renderer.Draw(cube, pose * Mat4.Scale(halfSize), new Draw3dOptions { Tint = color });
    }

    void DrawDisc(Mat4 pose, float radius, float height, Color color)
    {
        renderer.Draw(cylinder, pose * DiscScale(radius, height), new Draw3dOptions { Tint = color });
    }

    static Mat4 DiscScale(float radius, float height) => Mat4.Scale(new Vec3(radius, height, radius));
}
