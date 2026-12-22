// It does not compile. Without a window nobody is there to correct it, so lub says why and ends.
using Lub;

class Game : IGame
{
    int frame = "none"; // error: this is a string, not an int

    public void Init() { }

    public void Frame(float dt)
    {
        frame += 1;
    }
}
