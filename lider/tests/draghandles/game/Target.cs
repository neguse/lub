// The file ../TestDragHandles.cs pulls the vectors and rotations of.
using Lub;

class Boat
{
    const float Deck = 2;
    public Vec3 At = new Vec3(0.17f, 0.56f, -0.40f);
    public Quat Way = new Quat(0, 0, 0, 1);

    public static Quat Heel() => Quat.FromAxisAngle(new Vec3(0, 0, 1), 0.25f);

    // Nobody is on deck
    static readonly List<string> Crew = [
        "Ada",
        "Bea",
        "Cid",
        "Dan",
        "Eva",
        "Fay",
        "Gil",
        "Hal",
        "Ida",
        "Jan",
        "Kay",
        "Lea",
        "Max",
        "Nia",
        "Ole",
        "Pia",
        "Rob",
        "Sam",
        "Tea",
        "Uli",
        "Val",
    ];

    // At the lower edge of the window
    public Vec3 Mast = new Vec3(0, Deck + 1.5f, 0);
}
