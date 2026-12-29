// ConfigOptions.MaxPixelDensity below 1 is an error: the picture has at least a px for each unit of the window's coordinates.
using Lub;

class TestMaxPixelDensityLimit : IGame
{
    public void Init()
    {
        Check.Error("less than a px for each unit", "MaxPixelDensity must be >= 1");
        App.Config(new ConfigOptions { MaxPixelDensity = 0.5f });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Check.Pass();
    }
}
