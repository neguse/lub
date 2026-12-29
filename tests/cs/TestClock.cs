// The clock, and with it the dt of a frame, steps by less than the 1 ms of the date. At 144 Hz a frame takes 6.94 ms, and a dt of whole milliseconds makes what moves tremble.
using Lub;

class TestClock : IGame
{
    const int Frames = 30;
    const int Steps = 50;
    int frame = 0;
    // The farthest that a dt was from whole milliseconds, in ms
    float farthest = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        // The dt of the first frame is not measured
        if (frame > 1) farthest = Math.Max(farthest, Math.Abs(dt * 1000 - Math.Round(dt * 1000)));
        if (frame < Frames) return;
        Check.That(farthest > 0.001f, "each dt was whole milliseconds");

        // The least of many, since what else runs on the machine makes a step longer
        float least = 1;
        float last = Sys.Seconds();
        int steps = 0;
        while (steps < Steps)
        {
            float now = Sys.Seconds();
            if (now == last) continue;
            least = Math.Min(least, now - last);
            last = now;
            steps++;
        }
        Check.That(least < 0.0005f, $"the clock steps by {least * 1000} ms");
        Check.Pass();
    }
}
