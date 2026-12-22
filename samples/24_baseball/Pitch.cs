using Lub;

// What the batter does with a pitch: he lets it pass, or swings.
enum Swing { None, Miss, Foul, Fair }

// A pitch, drawn by lot before it is thrown: where it goes, and what the batter does.
// Target is where it crosses the plate, x to the side and y up. Fair is where the ball goes when he hits it into the field.
// Whether someone catches it then, or the runner is faster, is not in here: that comes out of the play itself.
record struct Pitch(Vec2 Target, bool InZone, Swing Swing, Drive Fair)
{
    // The ball meets the bat a little before the plate
    public const float ContactZ = 0.42f;
    // Where the catcher has his hands
    public const float GloveZ = -2;

    public Vec3 Contact() => new Vec3(Target.X, Target.Y, ContactZ);

    public static Pitch Draw(Random random)
    {
        var inZone = random.Chance(0.62f);
        var target = inZone ? new Vec2(random.Between(-0.20f, 0.20f), random.Between(0.60f, 1.10f)) : DrawBall(random);
        var swing = Swing.None;
        if (random.Chance(inZone ? 0.80f : 0.26f))
        {
            var luck = random.NextSingle();
            swing = luck < 0.24f ? Swing.Miss : luck < 0.58f ? Swing.Foul : Swing.Fair;
        }
        return new Pitch(target, inZone, swing, swing == Swing.Fair ? Drive.DrawFair(random) : new Drive(0, 0, 0));
    }

    // A pitch just outside of the zone: beside it, or below or above it.
    static Vec2 DrawBall(Random random)
    {
        if (random.Chance(0.5f)) return new Vec2(random.Side() * random.Between(0.28f, 0.45f), random.Between(0.45f, 1.25f));
        var x = random.Between(-0.35f, 0.35f);
        return new Vec2(x, random.Chance(0.5f) ? random.Between(0.15f, 0.42f) : random.Between(1.28f, 1.55f));
    }
}

// How a ball leaves the bat: Speed in m/s, Launch up from the ground and Spray to the side of first base, both in degrees.
record struct Drive(float Speed, float Launch, float Spray)
{
    public static Drive DrawFair(Random random) => new Drive(
        23 + 23 * Math.Pow(random.NextSingle(), 0.7f), random.Between(-6, 42), random.Between(-38, 38));

    // Outside of the lines or to the back.
    public static Drive DrawFoul(Random random) => new Drive(
        random.Between(16, 34), random.Between(15, 70), random.Side() * random.Between(50, 130));

    public Vec3 Velocity()
    {
        var up = MathUtil.Radians(Launch);
        var side = MathUtil.Radians(Spray);
        return new Vec3(Speed * Math.Cos(up) * Math.Sin(side), Speed * Math.Sin(up), Speed * Math.Cos(up) * Math.Cos(side));
    }
}

// What the lots above need of Random.
static class Lots
{
    public static bool Chance(this Random random, float probability) => random.NextSingle() < probability;

    public static float Between(this Random random, float low, float high) => low + (high - low) * random.NextSingle();

    public static float Side(this Random random) => random.Chance(0.5f) ? -1 : 1;
}
