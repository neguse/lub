// Feedback sounds for actions. There are no sound assets; waveforms are synthesized at startup.
// Volume follows the impact on the user, not the size of the action (fixed > applied > error > save > move > keystroke).
// Waveforms are normalized to a peak amplitude of 1 and played at the Play volume (1 is the loudest sound) multiplied by Loudest. They must not stand out over the game's sounds.
// Repeated sounds vary in pitch, and all of them have a strong attack and a short tail.
using Lub;

namespace LiderCore;

class Cues
{
    const int Rate = 44100;
    public const string Key = "key";
    public const string Save = "save";
    public const string Land = "land";
    public const string Error = "error";
    public const string Fixed = "fixed";
    public const string Move = "move";

    // Peak amplitude of a sound played at volume 1 (game sounds peak at about 0.1 to 0.3)
    public const float Loudest = 0.1f;

    // Name of the last sound played
    public string Last = "";
    // Per sound name, the largest peak amplitude played
    public Dictionary<string, float> Peaks = [];
    // The waveforms, made with the first Declare, and the sounds declared from them
    Dictionary<string, List<float>> waves = [];
    Dictionary<string, SoundRef> sounds = [];
    Random random = new Random { Seed = 54321 };
    // Bump when the waveforms change (lub does not reload a sound with the same key and version, even when lider starts over)
    const int WaveVersion = 2;

    // Called every frame while lider is shown (sounds are discarded when the declaration lapses)
    public void Declare()
    {
        if (waves.Count == 0)
            Build();
        foreach (var (key, value) in waves.Pairs())
        {
            // With the same version the waveform is not read. If it was discarded, it is passed again
            sounds[key] = Audio.KeepSound($"lider_cue_{key}", WaveVersion) ?? Audio.UseSound($"lider_cue_{key}", value, 1, Rate, WaveVersion);
        }
    }

    public void Play(string name, float volume, float pitch = 1)
    {
        Last = name;
        if (sounds.GetOrNull(name) is not { } sound)
            return;
        // The peak of every waveform is 1
        var peak = volume * Loudest;
        _ = Audio.Play(sound, volume: peak, pitch: pitch);
        if (Peaks.GetOrNull(name) is not { } loudest || peak > loudest)
            Peaks[name] = peak;
    }

    // Pseudo-random number from 0 to 1
    public float Random() => random.NextSingle();

    void Build()
    {
        waves[Key] = Wave(0.04f, t => (Random() * 2 - 1) * Math.Exp(-t * 130) * 0.7f + Math.Sin(t * 1200) * Math.Exp(-t * 70) * 0.4f);
        waves[Save] = Wave(0.09f, t => Math.Sin(t * t * 16000 + t * 1900) * Math.Exp(-t * 28) * 0.8f);
        waves[Land] = Wave(0.26f, t => (Math.Sin(t * 5530) + 0.6f * Math.Sin(t * 8290)) * Math.Exp(-t * 15) * 0.6f
            + (t < 0.012f ? (Random() * 2 - 1) * 0.8f : 0));
        waves[Error] = Wave(0.17f, t => (t < 0.06f || (t > 0.09f && t < 0.15f) ? (Math.Sin(t * 820) > 0 ? 0.7f : -0.7f) : 0) * Math.Exp(-t * 6));
        waves[Fixed] = Wave(0.62f, t => Fanfare(t));
        waves[Move] = Wave(0.07f, t => Math.Sin(t * t * 19000 + t * 3100) * Math.Exp(-t * 45));
        foreach (var (_, data) in waves.Pairs())
        {
            var peak = 0.0f;
            foreach (var v in data)
                peak = Math.Max(peak, Math.Abs(v));
            for (var i = 0; i < data.Count; i++)
                data[i] /= peak;
        }
    }

    // 4 notes rising upward
    static float Fanfare(float t)
    {
        List<float> notes = [523, 659, 784, 1047];
        var v = 0.0f;
        for (var i = 0; i < notes.Count; i++)
        {
            var at = t - i * 0.075f;
            if (at >= 0)
                v += Math.Sin(at * notes[i] * 6.2832f) * Math.Exp(-at * (i == notes.Count - 1 ? 6 : 14));
        }
        return v * 0.45f;
    }

    static List<float> Wave(float seconds, Func<float, float> at)
    {
        List<float> data = [];
        var n = (int)(seconds * Rate);
        for (var i = 0; i < n; i++)
        {
            var v = at((float)i / Rate);
            // Avoids a click at the end
            data.Add(v * Math.Min(1, (n - i) / 200.0f));
        }
        return data;
    }
}
