using Lub;
using Lubx;

// How someone stands: where the hands and the feet are, and how the trunk is turned. Rig makes the bones of it.
// Twist turns the trunk around y and Lean bends it to the front (rad). Drop lifts the hip and Shift moves it to the front (m).
// The hands are where they are, also when the trunk turns. The elbows point to their places, which go with the trunk.
// BallAt is 0 when the ball is in the left hand, the one with the glove, and 1 when it is in the right one.
// AsMade leaves every bone where it is in the model.
record struct Pose(float Twist, float Lean, float Drop, float Shift, float HeadPitch, float HeadYaw, float KneeSpread, float BallAt, bool AsMade,
    Vec3 LeftHand, Vec3 RightHand, Vec3 LeftElbow, Vec3 RightElbow, Vec3 LeftFoot, Vec3 RightFoot)
{
    // Upright, with the arms down.
    public static Pose Rest() => new Pose(0, 0, 0, 0, 0, 0, 0.25f, 0, false,
        Body.Wrist.On(Side.Left), Body.Wrist, new Vec3(-0.60f, 1.05f, -0.15f), new Vec3(0.60f, 1.05f, -0.15f),
        Body.Ankle.On(Side.Left), Body.Ankle);

    public Vec3 Hand(Side side) => side == Side.Right ? RightHand : LeftHand;

    public Vec3 Elbow(Side side) => side == Side.Right ? RightElbow : LeftElbow;

    public Vec3 Foot(Side side) => side == Side.Right ? RightFoot : LeftFoot;

    public Mat4 Trunk() => Mat4.Translate(new Vec3(0, Drop, Shift))
        * Bones.PivotRot(new Vec3(0, Body.WaistY, 0), Mat4.RotateY(Twist) * Mat4.RotateX(Lean));

    // From this pose (t = 0) to another one (t = 1).
    public Pose Lerp(Pose to, float t)
    {
        var pose = new Pose(MathUtil.Lerp(Twist, to.Twist, t), MathUtil.Lerp(Lean, to.Lean, t), MathUtil.Lerp(Drop, to.Drop, t),
            MathUtil.Lerp(Shift, to.Shift, t), MathUtil.Lerp(HeadPitch, to.HeadPitch, t), MathUtil.Lerp(HeadYaw, to.HeadYaw, t),
            MathUtil.Lerp(KneeSpread, to.KneeSpread, t), MathUtil.Lerp(BallAt, to.BallAt, t), false,
            LeftHand, RightHand, LeftElbow.Lerp(to.LeftElbow, t), RightElbow.Lerp(to.RightElbow, t),
            LeftFoot.Lerp(to.LeftFoot, t), RightFoot.Lerp(to.RightFoot, t));
        // The hands move as the trunk sees them. A straight way would lead through the body.
        var here = Trunk().Inverse();
        var there = to.Trunk().Inverse();
        var trunk = pose.Trunk();
        return pose with
        {
            LeftHand = trunk.MulPoint(here.MulPoint(LeftHand).Lerp(there.MulPoint(to.LeftHand), t)),
            RightHand = trunk.MulPoint(here.MulPoint(RightHand).Lerp(there.MulPoint(to.RightHand), t)),
        };
    }
}

// The bones of someone in a pose, and what he holds. All of it as seen from the place where he stands.
class Rig
{
    public Dictionary<string, Mat4> Matrices = [];
    public Vec3 LeftHand = Vec3.Zero;
    public Vec3 RightHand = Vec3.Zero;
    // Where the ball is while he has it
    public Vec3 Ball = Vec3.Zero;

    public static Rig Make(Pose pose)
    {
        var rig = new Rig { };
        var trunk = pose.Trunk();
        var hip = new Vec3(0, pose.Drop, pose.Shift);
        rig.Matrices["torso"] = trunk;
        rig.Matrices["head"] = trunk * Bones.PivotRot(new Vec3(0, Body.NeckY, 0), Mat4.RotateY(pose.HeadYaw) * Mat4.RotateX(pose.HeadPitch));
        rig.Matrices["hips"] = Mat4.Translate(hip);
        rig.RightHand = rig.AddArm(pose, Side.Right, trunk);
        rig.AddLeg(pose, Side.Right, hip);
        rig.LeftHand = rig.AddArm(pose, Side.Left, trunk);
        rig.AddLeg(pose, Side.Left, hip);
        rig.Ball = rig.LeftHand.Lerp(rig.RightHand, pose.BallAt) + new Vec3(0, 0.04f, 0.09f);
        return rig;
    }

    // Gives where the hand is. It does not get to its place when that is further away than the arm is long.
    Vec3 AddArm(Pose pose, Side side, Mat4 trunk)
    {
        var shoulder = trunk.MulPoint(Body.Shoulder.On(side));
        var elbow = pose.AsMade ? Body.Elbow.On(side) : Bend(shoulder, pose.Hand(side), trunk.MulPoint(pose.Elbow(side)),
            Body.Shoulder.Distance(Body.Elbow), Body.Elbow.Distance(Body.Wrist));
        var forearm = Between(Body.Elbow.On(side), Body.Wrist.On(side), elbow, pose.Hand(side));
        Matrices[Body.Bone("upper_arm", side)] = Between(Body.Shoulder.On(side), Body.Elbow.On(side), shoulder, elbow);
        Matrices[Body.Bone("forearm", side)] = forearm;
        return forearm.MulPoint(Body.Wrist.On(side));
    }

    void AddLeg(Pose pose, Side side, Vec3 moved)
    {
        var hip = Body.Hip.On(side) + moved;
        var forward = new Vec3(pose.KneeSpread, hip.Y - 0.15f, 0.65f).On(side);
        var knee = pose.AsMade ? Body.Knee.On(side) : Bend(hip, pose.Foot(side), forward,
            Body.Hip.Distance(Body.Knee), Body.Knee.Distance(Body.Ankle));
        var shin = Between(Body.Knee.On(side), Body.Ankle.On(side), knee, pose.Foot(side));
        Matrices[Body.Bone("thigh", side)] = Between(Body.Hip.On(side), Body.Knee.On(side), hip, knee);
        Matrices[Body.Bone("shin", side)] = shin;
        // The foot stays flat, however the shin stands
        Matrices[Body.Bone("foot", side)] = Mat4.Translate(shin.MulPoint(Body.Ankle.On(side)) - Body.Ankle.On(side));
    }

    // Where the elbow or the knee is, when both ends and the length of the two bones are known. It points to hint.
    static Vec3 Bend(Vec3 start, Vec3 end, Vec3 hint, float upper, float lower)
    {
        var way = end - start;
        var distance = Math.Max(0.001f, way.Length());
        var direction = way / distance;
        var aside = hint - start;
        var bend = (aside - direction * aside.Dot(direction)).Normalize();
        var along = Math.Clamp((upper * upper - lower * lower + distance * distance) / (2 * distance), -upper, upper);
        var height = Math.Sqrt(Math.Max(0, upper * upper - along * along));
        return start + direction * along + bend * height;
    }

    // The matrix that takes a bone from where it is in the model to start, and turns it to end.
    static Mat4 Between(Vec3 madeStart, Vec3 madeEnd, Vec3 start, Vec3 end)
    {
        var from = (madeEnd - madeStart).Normalize();
        var to = (end - start).Normalize();
        var axis = from.Cross(to);
        var cosine = from.Dot(to);
        // Half of the turn is between the two directions. When they are opposite any axis across will do.
        var turn = cosine < -0.9999f
            ? Quat.FromAxisAngle(from.Cross(Vec3.Right).Normalize(), Math.PI)
            : new Quat(axis.X, axis.Y, axis.Z, 1 + cosine).Normalize();
        return Mat4.Translate(start) * turn.ToMat4() * Mat4.Translate(-madeStart);
    }

    // For Draw3dOptions.Bones.
    public List<float> Pack(Mesh3d mesh) => Bones.Pack(mesh.Data, bone => Matrices[bone.Name]);
}
