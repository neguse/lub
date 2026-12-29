// The game ../TestDragNumber.cs opens in lider. It takes its numbers from Target.cs, and counts its frames and the keys that reach it.
using Lub;

class Game : IGame
{
    public int Frames = 0;
    public float Speed = 0;
    public int Cells = 0;
    public int Ws = 0;
    public int Zs = 0;
    public int Escapes = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Frames++;
        Speed = Tuned.Speed;
        Cells = Tuned.Cells;
        foreach (var e in Input.Events())
            if (e is KeyDownEvent key)
            {
                Ws += key.Key == Key.W ? 1 : 0;
                Zs += key.Key == Key.Z ? 1 : 0;
                Escapes += key.Key == Key.Escape ? 1 : 0;
            }
    }
}
