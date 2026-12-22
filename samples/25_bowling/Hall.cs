using Lub;
using Lubx;

// The hall around the lane, as one mesh: five lanes side by side, the machines behind the pins, the lamps and the walls.
static class Hall
{
    static readonly Color navy = new Color(0.095f, 0.15f, 0.23f);
    static readonly Color brass = new Color(0.70f, 0.53f, 0.29f);
    static readonly Color blue = new Color(0.35f, 0.72f, 0.90f);
    // Brighter than white, so that it glows
    static readonly Color lamp = new Color(2.1f, 1.75f, 1.20f);

    public static MeshData Model()
    {
        List<float> hall = [];
        Shapes.Box(hall, 0, 2.5f, 22, 16, 6, 0.3f, navy);
        for (var lane = -2; lane <= 2; lane++)
        {
            var x = lane * 2.25f;
            AddBoards(hall, x);
            if (lane != 0)
            {
                Shapes.Box(hall, x - 0.7f, -0.06f, 9, 0.31f, 0.06f, 23, navy);
                Shapes.Box(hall, x + 0.7f, -0.06f, 9, 0.31f, 0.06f, 23, navy);
            }
            AddMachine(hall, x);
            for (var i = 0; i < 4; i++)
            {
                var z = 1f + i * 5;
                Shapes.Box(hall, x, 4.65f, z, 0.42f, 0.16f, 3.2f, brass);
                Shapes.Box(hall, x, 4.54f, z, 0.27f, 0.035f, 3.0f, lamp);
            }
        }
        // The lamp above the pins
        Shapes.Box(hall, 0, 0.57f, 18.30f, 1.2f, 0.025f, 0.045f, lamp);
        AddWall(hall, -1);
        AddWall(hall, 1);

        var mesh = Shapes3d.FromInterleaved(hall);
        // What lies on the floor is polished
        mesh.MetalRough = mesh.Positions.Select(at => new Vec2(0, at.Y < 0.03f ? 0.22f : 0.65f));
        return mesh;
    }

    // The 39 boards of a lane, each of nine pieces that differ a little in color.
    static void AddBoards(List<float> hall, float laneX)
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
                Shapes.Quad(hall, new Vec3(x - half, 0, near), new Vec3(x - half, 0, far), new Vec3(x + half, 0, far),
                    new Vec3(x + half, 0, near), Vec3.Up, wood);
            }
        }
    }

    // The front of the machine that sets up the pins, with five bars on it.
    static void AddMachine(List<float> hall, float x)
    {
        Shapes.Box(hall, x, 1.15f, 20.8f, 2.05f, 1.55f, 0.18f, navy);
        Shapes.Box(hall, x, 1.86f, 20.68f, 1.90f, 0.04f, 0.05f, brass);
        Shapes.Box(hall, x, 0.45f, 20.68f, 1.90f, 0.025f, 0.05f, blue);
        for (var bar = 0; bar < 5; bar++)
        {
            var height = 0.4f + (2 - Math.Abs(bar - 2)) * 0.18f;
            Shapes.Box(hall, x - 0.64f + bar * 0.32f, 1.15f, 20.67f, 0.055f, height, 0.03f, brass);
        }
    }

    // side is -1 for the left wall and 1 for the right one.
    static void AddWall(List<float> hall, int side)
    {
        Shapes.Box(hall, side * 6.3f, 2.2f, 9, 0.22f, 4.4f, 26, navy);
        for (var rib = 0; rib < 14; rib++) Shapes.Box(hall, side * 6.16f, 2.2f, -3 + rib * 1.9f, 0.10f, 4.4f, 0.10f, brass);
        // The strip of light along the lane
        Shapes.Box(hall, side * (Lane.HalfWidth + Lane.GutterWidth + 0.04f), 0.31f, 10, 0.025f, 0.018f, 20, lamp);
    }
}
