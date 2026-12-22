namespace Lubx;

using Lub;
using TinySystem;

/// 効果音を式から作る。
/// 同じ引数の音は同じ波形になり、1 度だけ作って使い回す。
/// 鳴らすときは `Audio.Play(Sfx.Blip(420, 260, 0.06f, 0.3f))` のように渡す。
static class Sfx
{
    /// 1 秒の sample の数。
    public const int Rate = 44100;

    static Dictionary<string, SfxWave> waves = [];

    /// ピッという音。
    /// 高さが freq0 から freq1 (Hz) へ動きながら、dur 秒で消えていく。
    public static SoundRef Blip(float freq0, float freq1, float dur, float vol)
    {
        var key = $"blip:{freq0}:{freq1}:{dur}:{vol}";
        if (waves.GetOrNull(key) is { } made) return Declare(key, made);
        var count = SampleCount(dur);
        List<float> samples = [];
        var phase = 0f;
        for (var i = 0; i < count; i++)
        {
            var u = (float)i / count;
            phase += (freq0 + (freq1 - freq0) * u) / Rate;
            var square = phase % 1 < 0.5f ? 1f : -1f;
            samples.Add(square * Math.Exp(-5 * u) * vol);
        }
        return Keep(key, new SfxWave(1, samples));
    }

    /// ザッという音。
    /// dur 秒で消えていく。seed を変えると、別のザッになる。
    public static SoundRef Noise(float dur, float vol, int seed = 0x12345678)
    {
        var key = $"noise:{dur}:{vol}:{seed}";
        if (waves.GetOrNull(key) is { } made) return Declare(key, made);
        var count = SampleCount(dur);
        List<float> samples = [];
        var random = new Random { Seed = seed };
        var held = 0f;
        for (var i = 0; i < count; i++)
        {
            // A value is held for 16 samples, which takes away the highest tones
            if (i % 16 == 0) held = random.NextSingle() * 2 - 1;
            var u = (float)i / count;
            samples.Add(held * Math.Exp(-4 * u) * vol);
        }
        return Keep(key, new SfxWave(1, samples));
    }

    /// 自分の式で音を作る。
    /// wave は、始めからの秒と、全体のどこか (0 から 1) を受けて、-1 から 1 の値を返す。始めから順に、1 sample に 1 度ずつ呼ばれる。
    /// 前の値を覚えておく波形は、覚える object を作り、そのメソッドを呼ぶ `(t, u) => voice.Sample(t, u)` を渡す。
    /// version は波形の番号で、式を直したら変える。同じ key と version の間は、wave を呼ばずに前の波形を使う。
    /// fadeSamples は、終わりの何 sample で 0 まで下げるか。途中で切れる波形のプツッという音を消す。
    public static SoundRef Synth(
        string key, float dur, int version, Func<float, float, float> wave, int fadeSamples = 0)
    {
        if (waves.GetOrNull(key) is { } made && made.Version == version) return Declare(key, made);
        var count = SampleCount(dur);
        var fade = Math.Min(fadeSamples, count);
        List<float> samples = [];
        for (var i = 0; i < count; i++)
        {
            var value = Math.Clamp(wave((float)i / Rate, (float)i / count), -1, 1);
            var untilEnd = count - 1 - i;
            samples.Add(untilEnd < fade ? value * ((float)untilEnd / fade) : value);
        }
        return Keep(key, new SfxWave(version, samples));
    }

    static int SampleCount(float dur) => (int)(dur * Rate);

    static SoundRef Keep(string key, SfxWave wave)
    {
        waves[key] = wave;
        return Declare(key, wave);
    }

    // The runtime reads the samples only when the sound is not there.
    static SoundRef Declare(string key, SfxWave wave) => Audio.UseSound(key, wave.Samples, 1, Rate, wave.Version);
}

/// `Sfx` が作った波形。
record struct SfxWave(int Version, List<float> Samples);
