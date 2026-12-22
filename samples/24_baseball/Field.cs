using Lub;

// The field in meters: home plate is at 0, z goes on to second base, and x to the side of first base.
static class Field
{
    // How far first base is to the side, and as far forward. That makes 27.43 m from base to base.
    public const float BaseOffset = 19.4f;
    public const float MoundZ = 18.44f;
    public const float FenceRadius = 76;
    public const float FenceHeight = 3;
    // The number of home plate for a runner who comes back to it. For the batter it is 0.
    public const int HomeAgain = 4;

    public static Vec3 Base(int number) => number switch
    {
        1 => new Vec3(BaseOffset, 0, BaseOffset),
        2 => new Vec3(0, 0, BaseOffset * 2),
        3 => new Vec3(-BaseOffset, 0, BaseOffset),
        _ => Vec3.Zero,
    };

    // The place on the ground below.
    public static Vec3 Ground(this Vec3 at) => new Vec3(at.X, 0, at.Z);

    // The angle around y of someone who looks in that direction.
    public static float Yaw(this Vec3 direction) => Math.Atan2(direction.X, direction.Z);
}
