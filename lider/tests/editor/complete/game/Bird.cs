// The bird of the game that TestComplete opens.
class Bird
{
    /// Meters in a second.
    public float Speed = 2;
    public float Size = 1;
    /// How far up it is.
    /// The ground is 0.
    public float Height = 0;
    public void Flap(float strength) { }
    public static Bird Hatch() => new Bird { };
}
