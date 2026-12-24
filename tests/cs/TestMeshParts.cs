// The triangles of Mesh.PartsMesh have a fixed order, because a shape that is seen through shows which of them are drawn first:
// a box has the faces +x, -x, +y, -y, +z, -z, and a cylinder has its whole side, then the upper lid, then the lower one.
// The parts of a list come one behind another, and a part that can not be made is an error.
using Lub;
using Lubx;

class TestMeshParts : IGame
{
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame += 1;
        if (frame == 2)
        {
            Check.Pass();
            return;
        }
        var box = Shapes.Box(Vec3.Zero, Vec3.One, Color.White);
        var cylinder = Shapes.Cylinder(new Vec3(5, 0, 0), 1, 2, Color.White, 8);
        Expect("a box", [box], "+x -x +y -y +z -z");
        Expect("a cylinder", [cylinder], "side +y -y");
        Expect("both", [cylinder, box], "side +y -y +x -x +y -y +z -z");
        var mesh = Mesh.PartsMesh([box, cylinder]);
        Check.That(mesh.BoundsMin == new Vec3(-1, -1, -1) && mesh.BoundsMax == new Vec3(6, 1, 1), $"the bounds are {mesh.BoundsMin} and {mesh.BoundsMax}");
        Check.Error("a cylinder with two sides", "a cylinder can not have 2 sides");
        _ = Mesh.PartsMesh([Shapes.Cylinder(Vec3.Zero, 1, 1, Color.White, 2)]);
    }

    // The directions in which the triangles look, one after another, each said once while it stays.
    static void Expect(string what, List<MeshPart> parts, string wanted)
    {
        var mesh = Mesh.PartsMesh(parts);
        List<string> seen = [];
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var name = NameOf(mesh.Normals[mesh.Indices[i]], parts[0].Kind == MeshPartKind.Cylinder && i < 8 * 6);
            if (seen.Count == 0 || seen[seen.Count - 1] != name) seen.Add(name);
        }
        var got = seen.Join(" ");
        Check.That(got == wanted, $"{what}: {got}, and not {wanted}");
    }

    static string NameOf(Vec3 normal, bool isSide)
    {
        if (isSide) return normal.Y == 0 ? "side" : "lid";
        if (normal.X != 0) return normal.X > 0 ? "+x" : "-x";
        if (normal.Y != 0) return normal.Y > 0 ? "+y" : "-y";
        return normal.Z > 0 ? "+z" : "-z";
    }
}
