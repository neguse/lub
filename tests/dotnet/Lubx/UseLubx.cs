using Lub;

namespace UseLubx;

class UseLubxGame : IGame
{
    UseFixedStep fixedStep = new UseFixedStep { };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
        fixedStep.Init();
    }

    public void Frame(float dt)
    {
        fixedStep.Frame(dt);
    }
}
