using Lub;
using Lubx;

// One of the ten pins.
class Pin
{
    public required string Key;
    public required Vec3 Spot;
    // Not swept away yet.
    public bool Standing = true;
}

// The ten pins, in four rows with the 1 pin in front.
class Rack
{
    const float Spacing = 0.3048f; // 12 in between two pins of a row
    const float RowDepth = 0.2639f; // 12 in * sin 60 degrees
    const float Density = 620; // 1.5 kg, a quarter of the ball

    public List<Pin> Pins = [];
    // Another number puts up all pins again, also the ones that still stand
    int sets = 0;

    public void SetUp()
    {
        sets++;
        Pins = [];
        for (var row = 0; row < 4; row++)
        {
            for (var i = 0; i <= row; i++)
            {
                var spot = new Vec3((i - row * 0.5f) * Spacing, 0.001f, Lane.PinZ + row * RowDepth);
                Pins.Add(new Pin { Key = $"pin:{Pins.Count}", Spot = spot });
            }
        }
    }

    public List<Pin> Standing() => Pins.Where(pin => pin.Standing);

    // A round foot, a ball for the belly, a stick for the neck and a ball for the head.
    // All are of one density, and the wide foot brings the center of mass down to where a real pin has it (0.16 m).
    public void Declare(WorldRef3d world)
    {
        var options = new ShapeOptions { Version = sets, Density = Density, Friction = 0.35f, Restitution = 0.3f };
        foreach (var pin in Standing())
        {
            var body = Phys3d.Body(world, pin.Key, new BodyOptions3d
            {
                Type = Phys3dBodyType.Dynamic,
                Version = sets,
                LinearDamping = 0.02f,
                AngularDamping = 0.05f,
                Position = pin.Spot,
            });
            Phys3d.Shape(body, "base", new CylinderShape3d { Height = 0.10f, Radius = 0.051f, CenterY = 0.05f }, options);
            Phys3d.Shape(body, "belly", new SphereShape3d { Radius = 0.0605f, Center = new Vec3(0, 0.155f, 0) }, options);
            Phys3d.Shape(body, "neck", new CapsuleShape3d(new Vec3(0, 0.21f, 0), new Vec3(0, 0.31f, 0), 0.032f), options);
            Phys3d.Shape(body, "head", new SphereShape3d { Radius = 0.040f, Center = new Vec3(0, 0.335f, 0) }, options);
        }
    }

    // The speed of the fastest pin (m/s).
    public float Speed(WorldRef3d world)
    {
        var fastest = 0f;
        foreach (var pin in Standing())
        {
            if (world.StateOf(pin.Key) is { } state) fastest = Math.Max(fastest, state.Velocity.Length());
        }
        return fastest;
    }

    // Takes away the pins that have fallen, and gives their number.
    // A pin that slid and still stands stays where it is, as on a real lane.
    public int Sweep(WorldRef3d world)
    {
        var fallen = 0;
        foreach (var pin in Standing())
        {
            if (world.StateOf(pin.Key) is { } state && IsUpright(state)) continue;
            pin.Standing = false;
            fallen++;
        }
        return fallen;
    }

    static bool IsUpright(BodyState3d pin)
    {
        var turned = pin.Rotation;
        // The y part of the direction in which the head points
        var up = 1 - 2 * (turned.X * turned.X + turned.Z * turned.Z);
        return up >= 0.72f && pin.Position.Y >= -0.05f && pin.Position.Y <= 0.15f;
    }

    // What one sees of a pin, of the same size as its shapes in the physics.
    public static SdfShape PinShape()
    {
        var foot = Sdf.Capsule(new Vec3(0, 0.030f, 0), new Vec3(0, 0.090f, 0), 0.051f);
        var belly = Sdf.Sphere(0.0605f).Move(new Vec3(0, 0.155f, 0));
        var shoulder = Sdf.Sphere(0.046f).Move(new Vec3(0, 0.20f, 0));
        var neck = Sdf.Capsule(new Vec3(0, 0.22f, 0), new Vec3(0, 0.30f, 0), 0.034f);
        var head = Sdf.Sphere(0.040f).Move(new Vec3(0, 0.335f, 0));
        var body = foot.Smin(belly, 0.03f).Smin(shoulder, 0.035f).Smin(neck, 0.045f).Smin(head, 0.025f);
        return Stripe(body, 0.265f).Union(Stripe(body, 0.298f)).Union(body.Paint(Color.Hex(0xFFF8E9), 0, 0.18f));
    }

    static SdfShape Stripe(SdfShape body, float y) =>
        body.Intersect(Sdf.Box(new Vec3(0.1f, 0.008f, 0.1f)).Move(new Vec3(0, y, 0))).Paint(Color.Hex(0xD53242), 0, 0.18f);
}
