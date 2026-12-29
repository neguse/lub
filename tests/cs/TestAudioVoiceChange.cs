// A key of Voice that changes its sound starts anew, also after its first sound came to the end, and also when no voice was free at that moment.
// What Audio refuses leaves nothing behind.
// Plays at volume 0 so that no sound is output.
using Lub;

class TestAudioVoiceChange : IGame
{
    const int MostVoices = 64;
    const float TimeoutSeconds = 20;

    int frame = 0;
    float seconds = 0;
    int refused = 0;
    string phase = "end";
    AudioInfo first = new AudioInfo(false, 0, 0, 0);

    static List<float> Zeros(int count)
    {
        List<float> values = [];
        for (int i = 0; i < count; i++)
            values.Add(0);
        return values;
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    void Next(string next)
    {
        phase = next;
        seconds = 0;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        seconds += dt;
        if (seconds > TimeoutSeconds)
        {
            Check.Fail($"{phase}: nothing happened");
            return;
        }
        if (frame == 1)
        {
            first = Audio.Info();
            Check.That(first.Rate > 0, "no rate before the first sound");
            Check.Error("a sound with an empty key", "key must be 1 to 255 bytes");
            _ = Audio.UseSound("", Zeros(10), 1, 48000, 1);
            return;
        }
        if (frame == 2)
            Check.That(Audio.Info().Sounds == 0, "a sound that was refused is still there");
        var blip = Audio.UseSound("blip", Zeros(100), 1, 48000, 1);
        var low = Audio.UseSound("low", Zeros(4800), 1, 48000, 1);
        var high = Audio.UseSound("high", Zeros(4801), 1, 48000, 1);

        if (phase == "end")
        {
            Audio.Voice("changing", blip, volume: 0);
            var info = Audio.Info();
            // Only a device that has opened since then is another answer
            Check.That(info.Device || (!first.Device && info.Rate == first.Rate), "the first sound changed what Info says about the device");
            if (!Audio.VoicePlaying("changing")) Next("change after the end");
        }
        else if (phase == "change after the end")
        {
            Audio.Voice("changing", low, volume: 0, loop: true);
            Check.That(Audio.VoicePlaying("changing"), "a key whose first sound had ended does not play the second");
            Next("fill");
        }
        else if (phase == "fill")
        {
            for (int i = 0; i < MostVoices; i++)
                Audio.Voice($"voice {i}", low, volume: 0, loop: true);
            if (Audio.VoicePlaying($"voice {MostVoices - 1}")) Next("change without a free voice");
        }
        else if (phase == "change without a free voice")
        {
            // The voice that the key had is still fading out, and no other is free.
            Audio.Voice("voice 0", high, volume: 0, loop: true);
            for (int i = 1; i < MostVoices; i++)
                Audio.Voice($"voice {i}", low, volume: 0, loop: true);
            // Far longer than the fading out takes
            if (seconds < 1) return;
            Check.That(Audio.VoicePlaying("voice 0"), "a key that changed its sound without a free voice stays silent");
            Next("refuse");
        }
        else
        {
            var zero = 0f;
            var nan = zero / zero;
            refused++;
            if (refused == 1)
            {
                Check.Error("a pitch that is not a number", "audio_play: a value must not be NaN or infinite");
                Audio.Play(low, volume: 0, pitch: nan);
            }
            else if (refused == 2)
            {
                Check.Error("a pan that is infinite", "audio_voice: a value must not be NaN or infinite");
                Audio.Voice("changing", low, volume: 0, pan: 1 / zero, loop: true);
            }
            else if (refused == 3)
            {
                Check.Error("a volume that is not a number", "audio_master_volume: a value must not be NaN or infinite");
                Audio.MasterVolume(nan);
            }
            else
            {
                Check.Pass();
            }
        }
    }
}
