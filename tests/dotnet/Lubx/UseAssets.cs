using Lub;
using Lubx;

namespace UseLubx;

/// `Assets` と `Sfx`: file と式から作る資源。
class UseAssets
{
    int asked = 0;

    /// 全部の file が読めたら true。
    public bool Frame()
    {
        var wav = Assets.Wav("use_wav", "sounds/test_audio_decode.wav");
        var ogg = Assets.Ogg("use_ogg", "sounds/test_vorbis_decode.ogg");
        var shader = Assets.Shader("use_shader", "shapes/shapes.vs.slang", "shapes/shapes.fs.slang");
        Sounds();
        return wav != null && ogg != null && shader != null;
    }

    void Sounds()
    {
        var blip = Sfx.Blip(420, 260, 0.06f, 0.3f);
        Check.That(blip == Sfx.Blip(420, 260, 0.06f, 0.3f), "the same blip is the same sound");
        Check.That(blip != Sfx.Blip(420, 300, 0.06f, 0.3f), "another blip is another sound");
        Check.That(Sfx.Noise(0.05f, 0.2f) != Sfx.Noise(0.05f, 0.2f, 7), "another seed is another sound");

        // The first frame makes the wave, and no other one asks for it again
        var before = asked;
        var voice = new Voice { };
        _ = Sfx.Synth("use_synth", 0.01f, 1, (t, u) => Ask(voice, t, u), 20);
        _ = Sfx.Synth("use_synth", 0.01f, 1, (t, u) => Ask(voice, t, u), 20);
        Check.That(asked == Sfx.Rate / 100 && (before == 0 || before == asked), "a wave is asked for each sample once");
    }

    float Ask(Voice voice, float t, float u)
    {
        asked += 1;
        return voice.Sample(t, u);
    }
}

/// 前の値を覚えておく波形。
class Voice
{
    float low = 0;

    public float Sample(float t, float u)
    {
        var saw = t * 220 % 1 * 2 - 1;
        low += (saw - low) * (0.5f - 0.4f * u);
        return low;
    }
}
