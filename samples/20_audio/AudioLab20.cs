// A sound laboratory: the sliders of a window say how a sound is made, and it is made in the code, sample by sample.
// Run: lub samples/20_audio/AudioLab20.csproj
using Lub;

enum Wave { Square, Saw, Triangle, Sine, Noise }

// What a sound is made from. It goes from one frequency (Hz) to the other while it lasts.
// Decay says how fast it fades, and Duty how much of a period the square wave is up.
record struct Tone(Wave Wave, float From, float To, float Seconds, float Decay, float Duty);

class AudioLab20 : IGame
{
    // Samples in a second
    const int Rate = 44100;

    // The sliders for the tone
    int wave = 0;
    float from = 440;
    float to = 440;
    float seconds = 0.25f;
    float decay = 5;
    float duty = 0.5f;

    // The sliders for how it is played
    float volume = 0.5f;
    float pitch = 1;
    float pan = 0;
    bool playOnChange = true;
    bool looping = false;
    float master = 1;

    // The sound, its samples, and the tone that they were made from. Each new tone is a new version.
    SoundRef? sound = null;
    List<float> samples = [];
    Tone? made = null;
    int version = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        if (Ui.BeginWindow("sound lab"))
        {
            var changed = EditTone();
            Ui.Separator();
            EditPlaying(changed);
            Ui.Separator();
            master = Ui.SliderFloat("master", master, 0, 1);
            Audio.MasterVolume(master);
            var info = Audio.Info();
            Ui.Text($"voices {info.Voices} / snds {info.Sounds} / {info.Rate} Hz");
        }
        Ui.EndWindow();

        // A voice sounds for as long as it is declared in every frame, and fades out after that.
        // It follows the sliders while it sounds.
        if (looping && sound is { } playing)
            _ = Audio.Voice("lab", playing, volume: volume, pitch: pitch, pan: pan, loop: true);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.08f, 0.06f, 0.12f) });
        Ui.Render();
        Gfx.EndPass();
    }

    // Declares the sound, and says whether it is another one than in the last frame
    bool EditTone()
    {
        var waves = Enum.GetValues<Wave>();
        var name = $"{waves[wave]}";
        Ui.Text($"waveform: {name.ToLowerAscii()}");
        wave = Ui.SliderInt("wave", wave, 0, waves.Count - 1);
        from = Ui.SliderFloat("freq start (Hz)", from, 40, 2000);
        to = Ui.SliderFloat("freq end (Hz)", to, 40, 2000);
        seconds = Ui.SliderFloat("duration (s)", seconds, 0.02f, 1);
        decay = Ui.SliderFloat("decay", decay, 0, 12);
        if (waves[wave] == Wave.Square) duty = Ui.SliderFloat("duty", duty, 0.05f, 0.95f);

        var tone = new Tone(waves[wave], from, to, seconds, decay, duty);
        var changed = tone != made;
        if (changed)
        {
            samples = Synthesize(tone);
            made = tone;
            version++;
        }
        // Declared in every frame. The samples are read only when the version is new.
        sound = Audio.UseSound("lab", samples, 1, Rate, version);
        return changed;
    }

    void EditPlaying(bool changed)
    {
        volume = Ui.SliderFloat("volume", volume, 0, 1);
        // As with a record on a turntable: 0 stops the sound, and below 0 it runs backward
        pitch = Ui.SliderFloat("pitch", pitch, -2, 2);
        pan = Ui.SliderFloat("pan", pan, -1, 1);

        var play = Ui.Button("play");
        Ui.SameLine();
        playOnChange = Ui.Checkbox("play on change", playOnChange);
        if (changed && playOnChange && !looping) play = true;
        if (play && sound is { } ready) _ = Audio.Play(ready, volume: volume, pitch: pitch, pan: pan);
        Ui.Separator();

        looping = Ui.Checkbox("loop voice", looping);
    }

    static List<float> Synthesize(Tone tone)
    {
        var count = (int)(tone.Seconds * Rate);
        List<float> samples = [];
        // Where the wave is in its period, from 0 to 1
        var phase = 0f;
        // The noise stays on a random level for a period and takes another one in the next, so it has a pitch too
        var random = 0x2F6E2B1;
        var level = 0f;
        for (var i = 0; i < count; i++)
        {
            var done = (float)i / count;
            phase += (tone.From + (tone.To - tone.From) * done) / Rate;
            if (phase >= 1)
            {
                phase -= 1;
                // Xorshift: three shifts give the next random number
                random ^= random << 13;
                random ^= random >>> 17;
                random ^= random << 5;
                level = (random & 0xFFFF) / 32768f - 1;
            }
            var value = tone.Wave switch
            {
                Wave.Square => phase < tone.Duty ? 1 : -1,
                Wave.Saw => phase * 2 - 1,
                Wave.Triangle => phase < 0.5f ? phase * 4 - 1 : 3 - phase * 4,
                Wave.Sine => Math.Sin(phase * 2 * Math.PI),
                Wave.Noise => level,
            };
            samples.Add(value * Math.Exp(-tone.Decay * done));
        }
        return samples;
    }
}
