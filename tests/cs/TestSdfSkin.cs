// The weights of a mesh out of an Sdf with bones: skinK is how wide the weights of two parts mix where they meet.
// With 0 they do not mix, and each vertex goes with the part that is nearest.
using Lub;
using Lubx;

class TestSdfSkin : IGame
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
        var left = Sdf.Sphere(0.5f).Move(new Vec3(-0.3f, 0, 0)).Bone("left", new Vec3(-0.3f, 0, 0));
        var right = Sdf.Sphere(0.5f).Move(new Vec3(0.3f, 0, 0)).Bone("right", new Vec3(0.3f, 0, 0));
        var both = left.Union(right);
        Check.That(Mixed(Sdf.ToMesh(both, 24, 0)) == 0, $"without a width, {Mixed(Sdf.ToMesh(both, 24, 0))} vertices mix two bones");
        var narrow = Mixed(Sdf.ToMesh(both, 24, 0.02f));
        var wide = Mixed(Sdf.ToMesh(both, 24, 0.2f));
        Check.That(0 < narrow && narrow < wide, $"{narrow} vertices mix two bones over 0.02, {wide} over 0.2");
        Check.Error("a negative width", "skinK can not be negative");
        _ = Sdf.ToMesh(both, 24, -1);
    }

    // How many vertices take more than a hundredth from their second bone. The first one is the nearest.
    static int Mixed(MeshData mesh)
    {
        var mixed = 0;
        for (var i = 0; i < mesh.Weights.Count; i += 2)
        {
            var first = mesh.Weights[i];
            var second = mesh.Weights[i + 1];
            Check.That(Math.Abs(first + second - 1) < 0.001f && first >= second, $"the weights of vertex {i / 2} are {first} and {second}");
            if (second > 0.01f) mixed++;
        }
        return mixed;
    }
}
