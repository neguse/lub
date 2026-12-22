using Lub;

// A lane of real size, in meters: x to the right, y up, and z from the foul line to the pins.
static class Lane
{
    public const float HalfWidth = 0.533f; // 41.5 in
    public const float GutterWidth = 0.235f;
    public const float PinZ = 18.29f; // From the foul line to the 1 pin, 60 ft
    public const float DeckEnd = 19.96f; // Behind the pins, where the pit starts
    public const float OilEnd = 12.2f; // 40 ft
    const float pitEnd = 21.0f;
    const float wallX = HalfWidth + GutterWidth + 0.03f;
    const float pitHalfWidth = HalfWidth + GutterWidth + 0.06f;

    // The friction of two things that touch is sqrt(a * b).
    // The 0.2 of the ball makes about 0.04 of the oil and 0.17 of the dry boards, as on a real lane.
    const float oil = 0.008f;
    const float dry = 0.15f;

    static readonly Color gutterColor = new Color(0.16f, 0.17f, 0.19f);
    static readonly Color wallColor = new Color(0.11f, 0.18f, 0.25f);

    // The approach and the boards have no color: the hall draws them with its other lanes.
    public static readonly List<LanePart> Parts = [
        // The approach
        new LanePart(new Vec3(0, -0.06f, -1.25f), new Vec3(HalfWidth + GutterWidth + 0.12f, 0.06f, 1.25f), 0.3f, 0.1f, null),
        // The boards with oil, and the dry ones up to the end of the pin deck
        new LanePart(new Vec3(0, -0.06f, OilEnd * 0.5f), new Vec3(HalfWidth, 0.06f, OilEnd * 0.5f), oil, 0.08f, null),
        new LanePart(new Vec3(0, -0.06f, (OilEnd + DeckEnd) * 0.5f), new Vec3(HalfWidth, 0.06f, (DeckEnd - OilEnd) * 0.5f), dry, 0.08f, null),
        // The gutters
        new LanePart(new Vec3(-(HalfWidth + GutterWidth * 0.5f), -0.104f, DeckEnd * 0.5f), new Vec3(GutterWidth * 0.5f, 0.05f, DeckEnd * 0.5f), 0.3f, 0.1f, gutterColor),
        new LanePart(new Vec3(HalfWidth + GutterWidth * 0.5f, -0.104f, DeckEnd * 0.5f), new Vec3(GutterWidth * 0.5f, 0.05f, DeckEnd * 0.5f), 0.3f, 0.1f, gutterColor),
        // The walls
        new LanePart(new Vec3(-wallX, 0.08f, pitEnd * 0.5f), new Vec3(0.03f, 0.22f, pitEnd * 0.5f), 0.2f, 0.3f, wallColor),
        new LanePart(new Vec3(wallX, 0.08f, pitEnd * 0.5f), new Vec3(0.03f, 0.22f, pitEnd * 0.5f), 0.2f, 0.3f, wallColor),
        // The floor of the pit, and the cushion at its end
        new LanePart(new Vec3(0, -0.58f, (DeckEnd + pitEnd) * 0.5f), new Vec3(pitHalfWidth, 0.05f, (pitEnd - DeckEnd) * 0.5f + 0.2f), 0.9f, 0.02f, new Color(0.05f, 0.05f, 0.07f)),
        new LanePart(new Vec3(0, -0.15f, pitEnd + 0.05f), new Vec3(pitHalfWidth, 0.45f, 0.05f), 0.6f, 0.05f, new Color(0.08f, 0.08f, 0.10f)),
        // The board above the pins, which stops the ones that fly
        new LanePart(new Vec3(0, 0.95f, 19.3f), new Vec3(pitHalfWidth, 0.35f, 1.0f), 0.3f, 0.1f, new Color(0.10f, 0.17f, 0.25f)),
    ];

    public static void Declare(WorldRef3d world)
    {
        for (var i = 0; i < Parts.Count; i++)
        {
            var part = Parts[i];
            var body = Phys3d.Body(world, $"static:{i}", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = part.Center });
            _ = Phys3d.Shape(body, "solid", new BoxShape3d { HalfSize = part.HalfSize },
                new ShapeOptions { Friction = part.Friction, Restitution = part.Restitution });
        }
    }

    // How the body with that key stands and moves now. null when there is none.
    public static BodyState3d? StateOf(this WorldRef3d world, string key) =>
        Phys3d.FindBody(world, key) is { } body ? Phys3d.BodyState(body) : null;
}

// A box that never moves. The one table is what the ball hits and what is drawn, so the two cannot differ.
record struct LanePart(Vec3 Center, Vec3 HalfSize, float Friction, float Restitution, Color? Color);
