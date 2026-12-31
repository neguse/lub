// Two types with a member of the same name.
class Radar
{
    public int Range = 3;
    public int Sweep(int angle, int speed) => angle * speed;
}

class Siren
{
    public int Range = 5;
}
