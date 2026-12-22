using Lub;

// What the four presses of a throw have set.
// X is where the ball starts (m, to the right), and Angle which way it goes (rad, to the right).
// Hook is how fast it turns around its own way (rad/s, a positive one curves to the left).
// Power is from 0 to 1.
record struct Throw(float X, float Angle, float Hook, float Power)
{
    // How much the ball rolls when it is let go: with 1 it would not slide at all.
    const float rolling = 0.5f;

    public float Speed() => 5.6f + 3.9f * Power;

    public Vec3 Velocity() => new Vec3(Math.Sin(Angle) * Speed(), 0, Math.Cos(Angle) * Speed());

    // It rolls slower than it moves, and turns around its way on top of that.
    // On the oil the hook only slides, and the friction of the dry boards makes a curve of it.
    public Vec3 Spin()
    {
        var roll = rolling * Speed() / Ball.Radius;
        var right = Math.Sin(Angle);
        var forward = Math.Cos(Angle);
        return new Vec3(roll * forward + Hook * right, 0, -roll * right + Hook * forward);
    }
}
