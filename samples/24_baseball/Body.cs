using Lub;
using Lubx;

enum Side { Right, Left }

// The body that all players share: 1.8 m high, looking along z.
// The joints are those of the right side, which is +x, in the pose in which the model is made. The left ones mirror them.
static class Body
{
    public static readonly Vec3 Shoulder = new Vec3(0.28f, 1.42f, 0);
    public static readonly Vec3 Elbow = new Vec3(0.42f, 1.15f, 0.03f);
    public static readonly Vec3 Wrist = new Vec3(0.55f, 0.88f, 0.06f);
    public static readonly Vec3 Hip = new Vec3(0.13f, 0.90f, 0);
    public static readonly Vec3 Knee = new Vec3(0.14f, 0.51f, 0.03f);
    public static readonly Vec3 Ankle = new Vec3(0.15f, 0.12f, 0);
    public const float WaistY = 0.95f;
    public const float NeckY = 1.50f;

    static readonly Color Skin = Color.Hex(0xEFB68A);
    static readonly Color Ink = Color.Hex(0x172C43);
    static readonly Color Pants = Color.Hex(0xF5EDDA);

    // The place on that side of the body, from the one on the right side.
    public static Vec3 On(this Vec3 right, Side side) => side == Side.Right ? right : right with { X = -right.X };

    // The name of a bone that there is on both sides.
    public static string Bone(string name, Side side) => side == Side.Right ? $"{name}_r" : $"{name}_l";

    public static SdfShape Model(Color jersey)
    {
        var legs = Sdf.Capsule(new Vec3(-0.13f, 0.89f, 0), new Vec3(0.13f, 0.89f, 0), 0.145f)
            .Paint(Pants).Bone("hips", new Vec3(0, 0.90f, 0));
        foreach (var side in Enum.GetValues<Side>())
        {
            legs = legs.Smin(Thigh(side), 0.02f).Smin(Shin(side, jersey), 0.02f).Smin(Foot(side), 0.015f);
        }
        var body = Torso(jersey).Smin(Head(jersey), 0.025f);
        foreach (var side in Enum.GetValues<Side>())
        {
            body = body.Smin(UpperArm(side, jersey), 0.02f).Smin(Forearm(side), 0.02f);
        }
        return body.Smin(legs, 0.025f);
    }

    static SdfShape Thigh(Side side) =>
        Sdf.Capsule(Hip.On(side), Knee.On(side), 0.11f).Paint(Pants).Bone(Bone("thigh", side), Hip.On(side));

    static SdfShape Shin(Side side, Color sock)
    {
        var ankle = Ankle.On(side);
        return Sdf.Capsule(Knee.On(side), ankle, 0.095f).Paint(Pants)
            .Union(Sdf.Capsule(ankle + new Vec3(0, 0.02f, 0), ankle + new Vec3(0, 0.13f, 0), 0.097f).Paint(sock))
            .Bone(Bone("shin", side), Knee.On(side));
    }

    static SdfShape Foot(Side side)
    {
        var ankle = Ankle.On(side);
        return Sdf.Capsule(ankle + new Vec3(0, -0.035f, -0.025f), ankle + new Vec3(0, -0.035f, 0.14f), 0.085f)
            .Paint(Ink).Bone(Bone("foot", side), ankle);
    }

    static SdfShape Torso(Color jersey)
    {
        var chest = Sdf.Capsule(new Vec3(0, 0.98f, 0), new Vec3(0, 1.35f, 0), 0.23f)
            .Intersect(Sdf.Box(Vec3.Splat(0.4f)).Move(new Vec3(0, 1.36f, 0))).Paint(jersey, 0, 0.7f);
        var buttons = Sdf.Box(new Vec3(0.027f, 0.22f, 0.012f)).Move(new Vec3(0, 1.20f, 0.226f)).Paint(Color.Hex(0xFFF1D7));
        var belt = Sdf.Box(new Vec3(0.23f, 0.045f, 0.18f)).Move(new Vec3(0, 0.98f, 0)).Paint(Ink);
        return chest.Union(buttons).Union(belt).Bone("torso", new Vec3(0, WaistY, 0));
    }

    static SdfShape Head(Color jersey)
    {
        var face = Sdf.Sphere(0.225f).Move(new Vec3(0, 1.66f, 0)).Paint(Skin, 0, 0.65f);
        var cap = Sdf.Sphere(0.233f).Move(new Vec3(0, 1.73f, -0.018f))
            .Subtract(Sdf.Box(new Vec3(0.4f, 0.3f, 0.4f)).Move(new Vec3(0, 1.38f, 0))).Paint(jersey, 0, 0.45f);
        var brim = Sdf.Box(new Vec3(0.21f, 0.028f, 0.14f)).Move(new Vec3(0, 1.77f, 0.19f)).Paint(jersey);
        var eyes = Sdf.Sphere(0.030f).Move(new Vec3(0.084f, 1.66f, 0.202f)).MirrorX().Paint(Ink);
        var nose = Sdf.Sphere(0.047f).Move(new Vec3(0, 1.60f, 0.216f)).Paint(Skin);
        var ears = Sdf.Sphere(0.058f).Move(new Vec3(0.222f, 1.63f, 0)).MirrorX().Paint(Skin);
        return face.Union(cap).Union(brim).Union(eyes).Union(nose).Union(ears).Bone("head", new Vec3(0, NeckY, 0));
    }

    static SdfShape UpperArm(Side side, Color sleeve)
    {
        var shoulder = Shoulder.On(side);
        var elbow = Elbow.On(side);
        return Sdf.Capsule(shoulder, elbow, 0.080f).Paint(Skin)
            .Union(Sdf.Capsule(shoulder, shoulder.Lerp(elbow, 0.48f), 0.105f).Paint(sleeve))
            .Bone(Bone("upper_arm", side), shoulder);
    }

    static SdfShape Forearm(Side side)
    {
        var wrist = Wrist.On(side);
        return Sdf.Capsule(Elbow.On(side), wrist, 0.075f).Paint(Skin)
            .Smin(Sdf.Sphere(0.10f).Move(wrist).Paint(Skin), 0.02f)
            .Bone(Bone("forearm", side), Elbow.On(side));
    }
}
