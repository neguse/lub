// The game that ../TestResize.cs opens in lider. It remembers the size that it was last told, and counts the frames in which its picture has another one.
using Lub;

class Game : IGame
{
    public int Width = 0;
    public int Height = 0;
    public int Events = 0;
    public int Wrong = 0;

    public void Init()
    {
        Width = Gfx.Size().Width;
        Height = Gfx.Size().Height;
    }

    public void Frame(float dt)
    {
        foreach (var e in Input.Events())
            if (e is WindowResizeEvent size)
            {
                Width = size.Width;
                Height = size.Height;
                Events++;
            }
        if (Gfx.Size().Width != Width || Gfx.Size().Height != Height)
            Wrong++;
    }
}
