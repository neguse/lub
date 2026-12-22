using Lub;
using Lubx;

// How far the bones are turned, in radians.
record struct DarumaPose(float ArmsUp, float ArmsOut, float Nod);

// The look of a wrestler: a daruma doll with arms, made of spheres and bars that melt into each other. It stands on y = 0 and looks along -z.
static class Daruma
{
    // How many cells the longest side is cut into
    const int Resolution = 56;

    public static MeshData Make(Color body) => Sdf.ToMesh(Model(body), Resolution);

    static SdfShape Model(Color color)
    {
        var leftShoulder = new Vec3(0.40f, 0.76f, -0.06f);
        var rightShoulder = leftShoulder with { X = -0.40f };
        var leftArm = Sdf.Capsule(leftShoulder, new Vec3(0.60f, 0.40f, -0.30f), 0.11f).Bone("arm_l", leftShoulder);
        var rightArm = Sdf.Capsule(rightShoulder, new Vec3(-0.60f, 0.40f, -0.30f), 0.11f).Bone("arm_r", rightShoulder);
        var head = Sdf.Sphere(0.30f).Move(0, 1.02f, 0).Bone("head", new Vec3(0, 0.80f, 0));
        var body = Sdf.Sphere(0.50f).Move(0, 0.52f, 0).Bone("body", new Vec3(0, 0.25f, 0))
            .Smin(head, 0.12f).Smin(leftArm, 0.06f).Smin(rightArm, 0.06f)
            .Paint(color);
        // A sphere in the color of skin, most of it inside of the head, leaves the round window of a daruma face
        var face = Sdf.Sphere(0.20f).Move(0, 1.02f, -0.17f).Paint(Color.Hex(0xF2D1AC));
        var belt = Sdf.Torus(0.40f, 0.10f).Move(0, 0.24f, 0).Paint(Color.Hex(0xF2EEDC));
        var eyes = Sdf.Sphere(0.05f).Move(0.10f, 1.08f, -0.30f).MirrorX().Paint(Color.Hex(0x241F1F), roughness: 0.2f);
        return body.Smin(face, 0.04f).Union(belt).Union(eyes);
    }

    // The matrices of the bones for Draw3dOptions. The physics tilts and moves the whole daruma. Here only the arms and the head move:
    // they show what the wrestler is about to do, and wave about when he falls.
    public static List<float> BoneMatrices(MeshData mesh, Wrestler wrestler, float seconds)
    {
        var pose = wrestler.Up().Y < 0.6f ? Falling(wrestler, seconds) : Standing(wrestler, seconds);
        return Bones.Pack(mesh, (name, x, y, z) => BoneMatrix(name, x, y, z, pose));
    }

    static DarumaPose Falling(Wrestler wrestler, float seconds) => new DarumaPose(
        Math.Sin(seconds * 16 + wrestler.Index * 2.1f) * 0.9f,
        Math.Sin(seconds * 13) * 0.5f,
        Math.Sin(seconds * 12) * 0.25f);

    static DarumaPose Standing(Wrestler wrestler, float seconds)
    {
        var sway = Math.Sin(seconds * 2.3f + wrestler.Index) * 0.08f;
        return wrestler.Tactic switch
        {
            Tactic.Pull or Tactic.Dodge => new DarumaPose(0.7f, 0, 0),
            Tactic.Brace => new DarumaPose(sway, 0, 0),
            Tactic.Push => new DarumaPose(-0.55f * wrestler.Pulse + sway, 0.12f * wrestler.Pulse, wrestler.Pulse * 0.16f),
        };
    }

    // null leaves the bone where it is. (x, y, z) is the joint around which it turns.
    static Mat4? BoneMatrix(string name, float x, float y, float z, DarumaPose pose)
    {
        var arms = Mat4.RotateX(-pose.ArmsUp);
        return name switch
        {
            "arm_l" => Bones.PivotRot(x, y, z, arms * Mat4.RotateZ(-pose.ArmsOut)),
            "arm_r" => Bones.PivotRot(x, y, z, arms * Mat4.RotateZ(pose.ArmsOut)),
            "head" => Bones.PivotRot(x, y, z, Mat4.RotateX(-pose.Nod)),
            _ => null,
        };
    }
}
