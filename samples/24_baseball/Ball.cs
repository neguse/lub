using Lub;

// The ball in the air and on the ground. Bounces counts what it has hit since the bat, and OverFence says that it is a home run.
record struct Ball(Vec3 Position, Vec3 Velocity, int Bounces, bool Rolling, bool OverFence)
{
    // Three times as large as a real one, or nobody would see it
    public const float Radius = 0.115f;
    public const float Gravity = 9.8f;
    // With this a ball that falls gets no faster than 42 m/s
    const float Drag = 0.0055f;

    public static Ball From(Vec3 position, Vec3 velocity) => new Ball(position, velocity, 0, false, false);

    // The ball a short time later.
    public Ball Step(float dt)
    {
        var slowed = 1 / (1 + Drag * Velocity.Length() * dt);
        var velocity = Velocity * slowed - new Vec3(0, Gravity * dt, 0);
        var position = Position + velocity * dt;
        var bounces = Bounces;
        var rolling = Rolling;
        if (position.Y < Radius && velocity.Y < 0)
        {
            position = position with { Y = Radius };
            var bouncesUp = velocity.Y <= -1;
            if (bouncesUp) bounces++;
            else rolling = true;
            velocity = new Vec3(velocity.X * 0.72f, bouncesUp ? -velocity.Y * 0.42f : 0, velocity.Z * 0.72f);
        }
        if (rolling)
        {
            position = position with { Y = Radius };
            var speed = velocity.Ground().Length();
            velocity = speed > 0 ? velocity.Ground() * (Math.Max(0, speed - 2.6f * dt) / speed) : Vec3.Zero;
        }
        var moved = new Ball(position, velocity, bounces, rolling, OverFence);
        return moved.IsAtFence() ? moved.MeetFence() : moved;
    }

    // Only between the foul lines, and once it is over the fence nothing stops it any more.
    bool IsAtFence() =>
        !OverFence && Position.Z > 0 && Math.Abs(Position.X) < Position.Z + 2 && Position.Ground().Length() > Field.FenceRadius - Radius;

    Ball MeetFence()
    {
        if (Position.Y > Field.FenceHeight) return this with { OverFence = Bounces == 0 };
        var outward = Position.Ground() / Position.Ground().Length();
        var speed = Velocity.Dot(outward);
        if (speed <= 0) return this;
        var foot = outward * (Field.FenceRadius - Radius);
        return this with
        {
            Position = foot with { Y = Position.Y },
            Velocity = Velocity - outward * (1.4f * speed),
            Bounces = Bounces + 1,
        };
    }

    // A pitch is too short for the drag to matter.
    public Ball Glide(float dt)
    {
        var position = Position + (Velocity * dt - new Vec3(0, 0.5f * Gravity * dt * dt, 0));
        var velocity = Velocity - new Vec3(0, Gravity * dt, 0);
        if (position.Y >= Radius) return this with { Position = position, Velocity = velocity };
        return this with { Position = position with { Y = Radius }, Velocity = velocity with { Y = Math.Abs(velocity.Y) * 0.30f } };
    }

    // How long a pitch still takes to that z. Below 0 when it is past it.
    public float TimeTo(float z) => (z - Position.Z) / Velocity.Z;

    // The place on the ground where it comes down first, or below which it hits the fence.
    public Vec3 Landing(float dt)
    {
        var ball = this;
        for (var time = 0f; time < 12 && ball.Bounces == Bounces && !ball.Rolling; time += dt) ball = ball.Step(dt);
        return ball.Position.Ground();
    }
}
