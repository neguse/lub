using Lub;

// Where the camera is, what it looks at, and how much it sees (the angle from top to bottom).
record struct View(Vec3 Eye, Vec3 Target, float Fov)
{
    public View Lerp(View to, float t) =>
        new View(Eye.Lerp(to.Eye, t), Target.Lerp(to.Target, t), MathUtil.Lerp(Fov, to.Fov, t));

    // The place the camera is on its way to. ball is where the ball is, and time turns the camera around the pins at the end.
    public static View Of(Stage stage, Throw aim, Vec3? ball, float time) => stage switch
    {
        Stage.Aim or Stage.Angle or Stage.Hook or Stage.Power =>
            new View(new Vec3(aim.X * 0.35f, 0.46f, -1.8f), new Vec3(aim.X * 0.25f, 0.20f, 8), MathUtil.Radians(43)),
        Stage.Roll => OfRolling(ball),
        Stage.Settle or Stage.Score => new View(BesidePins, new Vec3(0, 0.22f, Lane.PinZ + 0.3f), MathUtil.Radians(28)),
        Stage.End => new View(
            new Vec3(Math.Sin(time * 0.25f) * 2.8f, 1.5f, Lane.PinZ - 1.2f + Math.Cos(time * 0.25f) * 2.8f),
            new Vec3(0, 0.2f, Lane.PinZ), MathUtil.Radians(45)),
    };

    static readonly Vec3 BesidePins = new Vec3(-0.82f, 0.64f, 15.9f);

    // Behind the ball for most of the way, then beside the pins before it gets there.
    static View OfRolling(Vec3? ball) => ball is { } at && at.Z < 14
        ? new View(new Vec3(at.X * 0.7f, 0.40f, at.Z - 1.8f), new Vec3(at.X * 0.8f, 0.16f, at.Z + 3.5f), MathUtil.Radians(42))
        : new View(BesidePins, new Vec3(0.05f, 0.25f, Lane.PinZ + 0.3f), MathUtil.Radians(30));
}
