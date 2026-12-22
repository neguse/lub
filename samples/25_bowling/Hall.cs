using Lub;
using Lubx;

// The hall around the lane, which is one mesh: five lanes side by side, the machines behind the pins, the lamps and the walls.
static class Hall
{
    static readonly Color Navy = new Color(0.095f, 0.15f, 0.23f);
    static readonly Color Brass = new Color(0.70f, 0.53f, 0.29f);
    static readonly Color Blue = new Color(0.35f, 0.72f, 0.90f);
    // Brighter than white, so that it glows
    static readonly Color Lamp = new Color(2.1f, 1.75f, 1.20f);
    // The floor shows the lamps like a mirror
    const float Polished = 0.22f;

    public static List<MeshPart> Model()
    {
        List<MeshPart> hall = [];
        hall.Add(Block(new Vec3(0, 2.5f, 22), new Vec3(8, 3, 0.15f), Navy));
        for (var lane = -2; lane <= 2; lane++)
        {
            var x = lane * 2.25f;
            AddBoards(hall, x);
            if (lane != 0)
            {
                hall.Add(Shapes.Box(new Vec3(x - 0.7f, -0.06f, 9), new Vec3(0.155f, 0.03f, 11.5f), Navy, roughness: Polished));
                hall.Add(Shapes.Box(new Vec3(x + 0.7f, -0.06f, 9), new Vec3(0.155f, 0.03f, 11.5f), Navy, roughness: Polished));
            }
            AddMachine(hall, x);
            for (var i = 0; i < 4; i++)
            {
                var z = 1f + i * 5;
                hall.Add(Block(new Vec3(x, 4.65f, z), new Vec3(0.21f, 0.08f, 1.6f), Brass));
                hall.Add(Block(new Vec3(x, 4.54f, z), new Vec3(0.135f, 0.0175f, 1.5f), Lamp));
            }
        }
        // The lamp above the pins
        hall.Add(Block(new Vec3(0, 0.57f, 18.30f), new Vec3(0.6f, 0.0125f, 0.0225f), Lamp));
        AddWall(hall, -1);
        AddWall(hall, 1);
        return hall;
    }

    // Everything but the floor is dull.
    static MeshPart Block(Vec3 center, Vec3 halfSize, Color color) => Shapes.Box(center, halfSize, color, roughness: 0.65f);

    // The 39 boards of a lane, each of nine pieces that differ a little in color.
    static void AddBoards(List<MeshPart> hall, float laneX)
    {
        var half = Lane.HalfWidth / 39;
        var length = (Lane.DeckEnd + 2.5f) / 9;
        for (var board = 0; board < 39; board++)
        {
            var x = laneX - Lane.HalfWidth + (board + 0.5f) * (Lane.HalfWidth * 2 / 39);
            for (var piece = 0; piece < 9; piece++)
            {
                var tone = (board * 13 + piece * 7) % 11 * 0.007f;
                var wood = new Color(0.73f + tone, 0.53f + tone, 0.31f + tone);
                var near = -2.5f + piece * length;
                var far = near + length;
                hall.Add(Shapes.Quad(
                    new Vec3(x - half, 0, near), new Vec3(x - half, 0, far), new Vec3(x + half, 0, far), new Vec3(x + half, 0, near),
                    Vec3.Up, wood, roughness: Polished));
            }
        }
    }

    // The front of the machine that sets up the pins, with five bars on it.
    static void AddMachine(List<MeshPart> hall, float x)
    {
        hall.Add(Block(new Vec3(x, 1.15f, 20.8f), new Vec3(1.025f, 0.775f, 0.09f), Navy));
        hall.Add(Block(new Vec3(x, 1.86f, 20.68f), new Vec3(0.95f, 0.02f, 0.025f), Brass));
        hall.Add(Block(new Vec3(x, 0.45f, 20.68f), new Vec3(0.95f, 0.0125f, 0.025f), Blue));
        for (var bar = 0; bar < 5; bar++)
        {
            var height = 0.4f + (2 - Math.Abs(bar - 2)) * 0.18f;
            hall.Add(Block(new Vec3(x - 0.64f + bar * 0.32f, 1.15f, 20.67f), new Vec3(0.0275f, height * 0.5f, 0.015f), Brass));
        }
    }

    // side is -1 for the left wall and 1 for the right one.
    static void AddWall(List<MeshPart> hall, int side)
    {
        hall.Add(Block(new Vec3(side * 6.3f, 2.2f, 9), new Vec3(0.11f, 2.2f, 13), Navy));
        for (var rib = 0; rib < 14; rib++)
            hall.Add(Block(new Vec3(side * 6.16f, 2.2f, -3 + rib * 1.9f), new Vec3(0.05f, 2.2f, 0.05f), Brass));
        // The strip of light along the lane
        hall.Add(Block(new Vec3(side * (Lane.HalfWidth + Lane.GutterWidth + 0.04f), 0.31f, 10), new Vec3(0.0125f, 0.009f, 10), Lamp));
    }
}
