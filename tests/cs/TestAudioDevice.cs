// The game goes on while the sound device opens, and what it asks of its sounds is answered all the same.
// The word opens= says when the device opens:
//   late     when this test says so: the sound service of the runner (tests/c/sound_service.c) answers when the file Answer is there.
//            Until then the dt of the frames moves the voices on, and from then on the device does.
//   soon     in its own time, on the sound service of the machine.
//   never    under --fixed-dt, however fast the sound service is. What the game sees in each frame is written, for the runner to compare the runs.
//   at-once  in the call that asks for it, on the web, which has no thread to open it on.
// The sounds are silence, so that nothing is heard.
using Lub;

class TestAudioDevice : IGame
{
    const string Answer = "save/sound/answer.txt";
    // Without a device the frames mix at this rate
    const int RateWithoutDevice = 48000;
    const int BlipSamples = 4800; // 0.1 s
    const float TimeoutSeconds = 20;
    const int WrittenFrames = 60;

    List<float> silence = [];
    string opens = "";
    string phase = "before the answer";
    int frame = 0;
    float seconds = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        opens = Words.Value("opens") ?? "";
        if (opens == "soon") phase = "after the answer";
        for (var i = 0; i < BlipSamples; i++) silence.Add(0);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        seconds += dt;
        if (opens == "late" || opens == "soon") OnceItIsOpen();
        else if (opens == "never") Never();
        else if (opens == "at-once") AtOnce();
        else Check.Fail("no word opens= that this test knows");
    }

    void OnceItIsOpen()
    {
        // Two sounds of the same samples are one, and it is there from the first frame to the last
        var sound = Audio.UseSound("blip", silence, 1, 48000, 1);
        Audio.Voice("music", sound, loop: true);
        Check.That(Audio.VoicePlaying("music"), $"{phase}: the music stopped");
        var info = Audio.Info();
        if (phase == "before the answer")
        {
            Check.That(!info.Device && info.Rate == RateWithoutDevice, $"nobody has answered yet, and there is a device of {info.Rate} Hz");
            if (frame == 1) Audio.Play(sound);
            else if (info.Voices == 1)
            {
                // The blip came to its end while the device opens
                if (Io.SaveText(Answer, "yes") is { } error) Check.Fail(error);
                Next("after the answer");
            }
        }
        else if (phase == "after the answer")
        {
            if (info.Device)
            {
                Check.That(info.Rate > 0, "a device without a rate");
                Audio.Play(sound);
                Next("on the device");
            }
        }
        else
        {
            Check.That(info.Device, "the device went away");
            if (info.Voices == 1) Check.Pass();
        }
        if (seconds > TimeoutSeconds) Check.Fail($"{phase}: nothing happened, with {info.Voices} voices");
    }

    void Next(string next)
    {
        phase = next;
        seconds = 0;
    }

    void Never()
    {
        var sound = Audio.UseSound("blip", silence, 1, 48000, 1);
        // Another one every 10 frames, each 6 frames long at 60 frames per second
        Audio.Voice($"blip {frame / 10}", sound);
        var info = Audio.Info();
        Check.That(!info.Device && info.Rate == RateWithoutDevice, $"there is a device of {info.Rate} Hz");
        Console.WriteLine($"frame {frame}: {info.Voices} voices, playing {Audio.VoicePlaying($"blip {frame / 10}")}");
        if (frame == WrittenFrames) Check.Pass();
    }

    void AtOnce()
    {
        var info = Audio.Info();
        Check.That(info.Device && info.Rate > 0, "the first question about the device was answered before it was open");
        Check.Pass();
    }
}
