// The game ../TestBuildError.cs opens in lider. Reads the value of Target.cs every frame.
using Lub;

class Game : IGame
{
    public int Value = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Value = BuildErrorTarget.Value();
    }
}
