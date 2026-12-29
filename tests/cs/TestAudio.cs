// Lifecycle test of the audio core API.
// In environments without a real device it falls back to the miniaudio null backend, and the mixer runs the same way.
// All voices use volume 0 so that no sound is output (the lifecycle is independent of volume).
// snd is a resource declared every frame by key; when its declarations stop, it is swept after ConfigOptions.ResourceSweepAfterFrames.
using Lub;

class TestAudio : IGame
{
    const int SweepFrames = 10;
    // Audio advances by wall-clock time, so wait deadlines are kept in seconds, not frames (with fast frames, a frame-count deadline runs out in a short time).
    const float PhaseTimeoutSeconds = 20;
    // The wav used as decode input (330 Hz, 22050 Hz, mono, 2205 frames) and a file that is not audio.
    // iOS apps cannot write to their own bundle, so the wav is placed in data instead of being created at runtime.
    const string WavPath = "data/test_audio_decode.wav";
    const string BogusPath = "data/test_indexed_draw.vs.slang";

    static readonly SoundRef none = new SoundRef(0);

    string phase = "init";
    int phaseFrame = 0;
    float phaseSeconds = 0;
    int baselineVoices = 0;
    List<float> pcmLong = []; // For the 2s loop
    List<float> pcmShort = []; // ~2ms oneshot
    SoundRef sndLong = new SoundRef(0);
    SoundRef sndShort = new SoundRef(0);
    SoundRef sndSwept = new SoundRef(0);

    static List<float> Sine(float freq, int rate, int frames)
    {
        List<float> t = [];
        for (int i = 0; i < frames; i++)
            t.Add(Math.Sin(2 * Math.PI * freq * i / rate) * 0.5f);
        return t;
    }

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
            ResourceSweepAfterFrames = SweepFrames,
        });
        pcmLong = Sine(220, 48000, 96000);
        pcmShort = Sine(440, 48000, 100);
    }

    void Fail(string message)
    {
        Check.Fail($"{phase}: {message}");
    }

    void SetPhase(string next)
    {
        phase = next;
        phaseFrame = 0;
        phaseSeconds = 0;
    }

    bool TimedOut()
    {
        return phaseSeconds > PhaseTimeoutSeconds;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.02f, 0.03f, 0.04f) });
        Gfx.EndPass();

        // The wav is read from a file, so wait until it is ready (Bytes is a view valid for the frame)
        if (Io.LoadBytes(WavPath).Data is not { } wav)
            return;
        phaseFrame++;
        phaseSeconds += dt;

        // Declaration every frame.
        // If the version is the same, the runtime does not read the data.
        sndLong = Audio.UseSound("long", pcmLong, 1, 48000, 1);
        sndShort = Audio.UseSound("short", pcmShort, 1, 48000, 1);
        if (Audio.Decode(wav) is not { } decoded)
        {
            Check.Fail("decode failed");
            return;
        }
        var sndDecoded = Audio.UseSound("decoded", decoded.Samples, decoded.Channels, decoded.Rate, 1);

        if (phase == "init")
        {
            Check.That(sndLong != none && sndShort != none, "snd creation failed");
            Check.That(sndLong != sndShort, "distinct content must get distinct snd");
            // Content dedupe: declaring the same waveform under a different key gives the same handle (the key to hot reload)
            var again = Audio.UseSound("long_again", Sine(220, 48000, 96000), 1, 48000, 1);
            Check.That(again == sndLong, $"content dedupe failed: {again} vs {sndLong}");
            // Pure decode function: wav bytes -> pcm (view valid for the frame) -> snd
            Check.That(decoded.Channels == 1 && decoded.Rate == 22050, $"decode meta mismatch: ch={decoded.Channels} rate={decoded.Rate}");
            Check.That(sndDecoded != none, "snd from decoded bytes failed");
            if (Io.LoadBytes(BogusPath).Data is not { } bogus)
            {
                phaseFrame--;
                return;
            }
            var decoded2 = Audio.Decode(bogus);
            Check.That(decoded2 == null, "bogus decode must return nil");
            Check.That(Audio.Info().Sounds == 3, $"expected 3 snds, got {Audio.Info().Sounds}");

            SetPhase("bogus");
            return;
        }

        if (phase == "bogus")
        {
            if (phaseFrame == 1)
            {
                Check.Error("play of a sound that was never declared", "sound 999999 is not declared");
                Audio.Play(new SoundRef(999999));
            }
            if (phaseFrame == 2)
            {
                Check.Error("a voice of a sound that was never declared", "sound 999999 is not declared");
                Audio.Voice("bogus", new SoundRef(999999), loop: true);
            }
            SetPhase("oneshot");
            return;
        }

        if (phase == "oneshot")
        {
            // A short oneshot is released automatically at the end of its samples
            if (phaseFrame == 1)
            {
                baselineVoices = Audio.Info().Voices;
                Audio.Play(sndShort, volume: 0);
                Check.That(Audio.Info().Voices == baselineVoices + 1, "oneshot voice not spawned");
                return;
            }
            if (Audio.Info().Voices <= baselineVoices)
            {
                SetPhase("declared");
                return;
            }
            if (TimedOut())
                Fail("oneshot voice did not end");
            return;
        }

        if (phase == "declared")
        {
            // A looping declared voice lives as long as it keeps being declared, and its pitch/volume can be updated every frame (this also checks that a negative pitch = reverse playback can be declared)
            Audio.Voice("bgm", sndLong, volume: 0, pitch: 1 + 0.001f * phaseFrame, loop: true);
            Audio.Voice("scratch", sndLong, volume: 0, pitch: -0.5f, loop: true);
            if (phaseFrame == 1)
            {
                Check.That(Audio.Info().Voices >= 2, "declared voices not spawned");
                return;
            }
            if (phaseFrame >= 20)
            {
                Check.That(Audio.VoicePlaying("bgm") && Audio.VoicePlaying("scratch"), "declared voices died while declared");
                SetPhase("undeclare");
            }
            return;
        }

        if (phase == "undeclare")
        {
            // Keep declaring only "bgm" and stop declaring "scratch" → it fades out and is released
            Audio.Voice("bgm", sndLong, volume: 0, loop: true);
            if (phaseFrame == 2)
                Check.That(!Audio.VoicePlaying("scratch"), "a voice that is not declared any more still plays");
            if (Audio.Info().Voices == 1)
            {
                SetPhase("tombstone");
                return;
            }
            if (TimedOut())
                Fail($"undeclared voice did not fade out: voices={Audio.Info().Voices}");
            return;
        }

        if (phase == "tombstone")
        {
            // When a non-loop declared voice finishes naturally, it does not retrigger even if the same key keeps being declared (scratch retriggers are done by changing the key).
            // sndShort is 100 frames @48kHz ≈ 2ms, but the audio callback period grows with load, so "until it ends" is waited for by voice count, not frame count.
            Audio.Voice("bgm", sndLong, volume: 0, loop: true);
            Audio.Voice("blip", sndShort, volume: 0);
            if (Audio.Info().Voices == 1)
            {
                SetPhase("tombstone_hold");
                return;
            }
            if (TimedOut())
                Fail($"blip voice did not end: voices={Audio.Info().Voices}");
            return;
        }

        if (phase == "tombstone_hold")
        {
            // Keep declaring after it ends.
            // Retriggers happen on the game thread side, synchronously with the Voice call, so if voices stays 1, it has not retriggered
            Audio.Voice("bgm", sndLong, volume: 0, loop: true);
            Audio.Voice("blip", sndShort, volume: 0);
            Check.That(Audio.Info().Voices == 1, $"ended declared key must not retrigger: voices={Audio.Info().Voices}");
            Check.That(Audio.VoicePlaying("bgm") && !Audio.VoicePlaying("blip"), "VoicePlaying does not tell the voice that ended from the one that goes on");
            if (phaseFrame >= 60)
            {
                // "long_again" has not been declared since init, but "long" keeps declaring the same snd, so the snd stays alive even after a sweep
                Check.That(Audio.Info().Sounds == 3, $"shared snd must survive: snds={Audio.Info().Sounds}");
                SetPhase("sweep");
            }
            return;
        }

        if (phase == "sweep")
        {
            Audio.Voice("bgm", sndLong, volume: 0, loop: true);
            if (phaseFrame == 1)
            {
                // Declare for just 1 frame and play.
                // A snd whose declarations stopped is retired by the sweep, and its PCM is reclaimed after the playing voice ends
                sndSwept = Audio.UseSound("swept", Sine(550, 48000, 4800), 1, 48000, 1);
                Check.That(sndSwept != none, "snd for sweep test failed");
                Audio.Play(sndSwept, volume: 0);
                Check.That(Audio.Info().Sounds == 4, $"expected 4 snds, got {Audio.Info().Sounds}");
                return;
            }
            if (phaseFrame <= SweepFrames)
            {
                // Still declared as long as the sweep has not come
                Audio.Play(sndSwept, volume: 0);
                return;
            }
            var info = Audio.Info();
            if (info.Voices == 1 && info.Sounds == 3)
            {
                SetPhase("swept");
                Check.Error("play of a swept sound", $"sound {sndSwept.Id} is not declared");
                Audio.Play(sndSwept);
                return;
            }
            if (TimedOut())
                Fail($"swept snd not reclaimed: voices={info.Voices} snds={info.Sounds}");
            return;
        }

        Check.Pass();
    }
}
