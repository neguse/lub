// Voice keys are distinguished up to the same length as gfx keys; a key that is too long is not truncated but is an error.
// Plays at volume 0 so that no sound is output.
using Lub;

class TestAudioVoiceKey : IGame
{
    int frame = 0;
    int baseline = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        List<float> pcm = [];
        for (int i = 0; i < 4800; i++)
            pcm.Add(0);
        var snd = Audio.UseSound("voice_key_snd", pcm, 1, 48000, 1);
        if (frame == 1)
        {
            baseline = Audio.Info().Voices;
            return;
        }
        // Two keys whose first 100 characters are the same and that differ only in the last character.
        var prefix = $"game_a/{Lists.Repeat("x", 93).Join("")}";
        Check.That(Audio.Voice($"{prefix}1", snd, volume: 0, loop: true), "the first voice must start");
        Check.That(Audio.Voice($"{prefix}2", snd, volume: 0, loop: true), "the second voice must start");
        if (frame < 5)
            return;
        Check.That(Audio.Info().Voices == baseline + 2, $"long keys that differ at the end must be two voices, got {Audio.Info().Voices - baseline}");
        if (frame > 5)
        {
            Check.Pass();
            return;
        }
        Check.Error("a key longer than the limit", "key must be 1 to 255 bytes");
        _ = Audio.Voice(Lists.Repeat("k", 300).Join(""), snd, volume: 0, loop: true);
    }
}
