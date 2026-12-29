// Why: a few lines of code next to the shape that they make.
// The numbers change by themselves or by the sliders, and each time the shape is made anew.
using Lub;
using Lubx;

// A number of the shape that can be tuned.
class Knob
{
    public required string Name;
    public required float Low;
    public required float High;
    public required float Value;
    public float ChangedAt = -99;
}

// The code on the page: plain text, a call of Sdf, and a number that shows the value of its knob.
record struct Call(string Text);
union Piece(string, Call, Knob);

class Why : IScene
{
    // Over the middle of the pedestal
    static readonly Vec3 Center = new Vec3(2.6f, 1.75f, 0);
    static readonly Vec3 Pedestal = new Vec3(2.6f, 0.2f, 0);
    static readonly Color Ember = new Color(2.6f, 1, 0.28f);
    // Of the code
    const float Size = 17;
    const float Leading = 27;

    Knob ball = new Knob { Name = "sphere r", Low = 0.35f, High = 0.9f, Value = 0.62f };
    Knob box = new Knob { Name = "box size", Low = 0.15f, High = 0.6f, Value = 0.4f };
    Knob lift = new Knob { Name = "box lift", Low = 0, High = 1.2f, Value = 0.8f };
    Knob blend = new Knob { Name = "smin k", Low = 0, High = 0.6f, Value = 0.25f };
    Knob ring = new Knob { Name = "torus R", Low = 0.25f, High = 0.9f, Value = 0.5f };
    Knob tube = new Knob { Name = "torus r", Low = 0.03f, High = 0.25f, Value = 0.12f };

    Mesh3d mesh = new Mesh3d { Key = "why" };
    Random random = new Random { Seed = 1 };
    // When a knob was turned last, when a hand last did it, and when sparks last flew for it
    float changedAt = -99;
    float touchedAt = -99;
    float sparkedAt = -99;
    float nextTurn = 0;

    float moveSpeed = 0.8f;
    float spinSpeed = 0.9f;
    // How far the shape has come on its way, and around itself
    float way = 0;
    float yaw = 0;

    public int Steps() => 1;

    public Shot Shot(int step) => new Shot(new Vec3(0.4f, 2.6f, -10), new Vec3(0, 1.5f, 0));

    public void Load() { }

    public void Enter(Stage stage)
    {
        nextTurn = stage.Time + 1.2f;
    }

    List<Knob> Knobs() => [ball, box, lift, blend, ring, tube];

    // The page shows this expression, so Code has the same words
    SdfShape Shape() => Sdf.Sphere(ball.Value)
        .Smin(Sdf.Box(Vec3.Splat(box.Value))
            .Move(new Vec3(0, lift.Value, 0)), blend.Value)
        .Subtract(Sdf.Torus(ring.Value, tube.Value));

    List<List<Piece>> Code() => [
        ["var shape = ", new Call("Sdf.Sphere("), ball, ")"],
        ["    .Smin(", new Call("Sdf.Box("), "Vec3.Splat(", box, "))"],
        ["        .Move(new Vec3(0, ", lift, ", 0)), ", blend, ")"],
        ["    .Subtract(", new Call("Sdf.Torus("), ring, ", ", tube, "));"],
        [new Call("mesh.SetSdf(shape, 56);"), "  // remeshed on change"],
    ];

    void Turn(Knob knob, float value, float time)
    {
        if (Math.Abs(knob.Value - value) < 0.0001f) return;
        knob.Value = value;
        knob.ChangedAt = time;
        changedAt = time;
    }

    Vec3 Position() =>
        new Vec3(Math.Sin(way) * 0.8f, Math.Sin(way * 2) * 0.22f, Math.Cos(way) * 0.5f);

    float Pitch() => Math.Sin(yaw * 0.7f) * 0.4f;

    public void Draw(Stage stage)
    {
        var time = stage.Time;
        // When no hand is on the sliders, a number changes every so often
        if (stage.IsCurrent && time - touchedAt > 4 && time > nextTurn)
        {
            nextTurn = time + 0.9f;
            var knob = random.Pick(Knobs());
            var value = MathUtil.Lerp(knob.Low, knob.High, 0.15f + random.NextSingle() * 0.7f);
            Turn(knob, Math.Round(value * 100) / 100, time);
        }
        way += stage.Dt * moveSpeed;
        yaw += stage.Dt * spinSpeed;

        // SetSdf makes a new mesh only when the shape has changed
        var shape = Shape().Paint(Color.Hex(0xF3DEC9));
        mesh.SetSdf(shape, 56);
        var center = Center + Position();
        if (changedAt > sparkedAt && time - sparkedAt > 0.3f)
        {
            sparkedAt = time;
            stage.Throw(
                new Shower
                {
                    Count = 26,
                    Speed = 3.5f,
                    Up = 2.5f,
                    Gravity = 4,
                    Seconds = 0.9f,
                    Size = 0.04f,
                    Width = 1.2f,
                },
                center + new Vec3(0, 0.2f, -0.5f));
        }

        var pulse = 1 - MathUtil.Saturate((time - changedAt) / 0.6f);
        var bright = 1.15f + pulse * 0.9f;
        stage.Draw(mesh,
            Mat4.Translate(center) * Mat4.RotateY(yaw) * Mat4.RotateX(Pitch())
                * Mat4.Scale(Vec3.Splat(1.5f)),
            new Color(bright, bright * 0.92f + pulse * 0.1f, bright * 0.85f));
        DrawPedestal(stage, pulse);
    }

    static void DrawPedestal(Stage stage, float pulse)
    {
        var time = stage.Time;
        stage.Draw(stage.Hexagon,
            Mat4.Translate(Pedestal) * Mat4.RotateY(time * 0.2f)
                * Mat4.Scale(new Vec3(1.9f, 0.16f, 1.9f)),
            new Color(0.15f, 0.17f, 0.2f));
        var bead = Mat4.Scale(new Vec3(0.05f, 0.02f, 0.13f));
        for (var i = 0; i < 36; i++)
        {
            var angle = i / 36f * Kit.Turn + time * 0.3f;
            var glow = 0.6f + pulse * 3 + 0.4f * Math.Sin(angle * 3 - time * 4);
            var place = Pedestal + Kit.OnRing(angle, 1.75f, 0.1f);
            var model = Mat4.Translate(place) * Mat4.RotateY(-angle) * bead;
            stage.Draw(stage.Cube, model, Ember.Times(glow));
        }
        var floor = new Color(0.06f, 0.065f, 0.08f);
        stage.DrawBox(new Vec3(0, Pedestal.Y - 0.16f, 3), new Vec3(16, 0.05f, 12), floor);
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        hud.Write(hud.Mono, "Why lub", 96, 150, 22, Hud.Accent);
        hud.Write(hud.Bold, "Not the AI-averaged game.", 96, 222, 44, Hud.Fg);
        hud.Write(hud.Bold, "The one tuned by hand.", 96, 278, 44, Hud.Accent);
        var hint = "Change a number and the shape follows, while it runs.";
        hud.Write(hud.Sans, hint, 96, 326, 19, Hud.Soft);
        hud.Fill(new Area(96, 356, 600, 190), new Color(0.045f, 0.052f, 0.065f, 0.9f));
        hud.Fill(new Area(96, 356, 3, 190), Hud.Accent);
        var y = 392f;
        foreach (var line in Code())
        {
            WriteCode(hud, line, y, stage.Time);
            y += Leading;
        }
        if (stage.HasLanded) ShowPanel(stage);
    }

    static void WriteCode(Hud hud, List<Piece> line, float y, float time)
    {
        var x = 120f;
        foreach (var piece in line)
        {
            var text = piece switch
            {
                string plain => plain,
                Call call => call.Text,
                Knob knob => $"{knob.Value:F2}f",
            };
            var color = piece switch
            {
                string => Color.Hex(0xC9CFD8),
                Call => Color.Hex(0x8FB8DE),
                Knob => new Color(0.85f, 0.66f, 0.47f),
            };
            var width = hud.WidthOf(hud.Mono, text, Size);
            if (piece is Knob turned)
            {
                // A number that has just changed is lit up
                var fresh = 1 - MathUtil.Saturate((time - turned.ChangedAt) / 0.8f);
                color = color.Lerp(new Color(1, 0.54f, 0.22f), fresh);
                var light = Hud.Accent with { A = 0.3f * fresh };
                if (fresh > 0) hud.Fill(new Area(x - 3, y - 17, width + 6, 23), light);
            }
            hud.Write(hud.Mono, text, x, y, Size, color);
            x += width;
        }
    }

    void ShowPanel(Stage stage)
    {
        if (stage.Hud.PlaceUi("tune it", new Area(96, 572, 400, 268)) is not { } title) return;
        if (Ui.BeginWindow(title))
        {
            var at = Position();
            Ui.Text($"pos    {at.X:F2}, {at.Y:F2}, {at.Z:F2}");
            Ui.Text($"rot    yaw {Degrees(yaw)}  pitch {Degrees(Pitch())}  (deg)");
            moveSpeed = Ui.SliderFloat("move speed", moveSpeed, 0, 15);
            spinSpeed = Ui.SliderFloat("spin speed", spinSpeed, 0, 25);
            Ui.Separator();
            foreach (var knob in Knobs())
            {
                var value = Ui.SliderFloat(knob.Name, knob.Value, knob.Low, knob.High);
                if (Math.Abs(value - knob.Value) > 0.0001f) touchedAt = stage.Time;
                Turn(knob, value, stage.Time);
            }
        }
        Ui.EndWindow();
    }

    // From 0 to 359
    static int Degrees(float angle) => (int)(Kit.Fraction(angle / Kit.Turn) * 360);
}
