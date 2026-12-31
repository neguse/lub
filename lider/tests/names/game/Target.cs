// The game of TestNames.
using Lub;

class Game : IGame
{
    Radar radar = new Radar { };
    Siren siren = new Siren { };
    int found = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        var turn = radar.Sweep(speed: 2, angle: found);
        found = siren.Range + radar.Range;
        List<int> all = [turn, found];
        // The siren is quiet
        found = Math.Max(all.Count(one => one > turn), 1);
        found = 0 + 12345;

    }
}
