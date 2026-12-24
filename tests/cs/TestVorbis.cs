// Lubx.Vorbis.Decode and Lubx.Assets.Ogg.
// test_vorbis_decode.ogg is 22050Hz stereo, 0.2 seconds (4410 frames); the left is a 440Hz sine wave with amplitude 0.5 and the right is silent.
// Checks the channel count, rate, and frame count of the returned PCM, and the RMS of left and right (the RMS of the sine wave is 0.5 / sqrt(2)).
// For bytes that are not ogg, Decode is null.
// test_vorbis_length.ogg is the same file, but its last page tells a length of 0x20000001 frames, which needs 4 GiB and 8 bytes: Decode is null.
using Lub;
using Lubx;

class TestVorbis : IGame
{
    const string OggPath = "data/test_vorbis_decode.ogg";
    const string NotOggPath = "data/test_audio_decode.wav";
    const string LengthPath = "data/test_vorbis_length.ogg";

    // Assembles a little endian f32 from its bits
    static float F32(Bytes bytes, int index)
    {
        int bits = bytes.At(index) | bytes.At(index + 1) << 8 | bytes.At(index + 2) << 16 | bytes.At(index + 3) << 24;
        int exponent = (bits >> 23) & 255;
        int mantissa = bits & 0x7fffff;
        if (exponent == 0 && mantissa == 0)
            return 0;
        float value = (1 + mantissa / 8388608f) * Math.Pow(2, exponent - 127);
        return bits < 0 ? -value : value;
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var oggOrNull = Io.LoadBytes(OggPath).Data;
        var notOggOrNull = Io.LoadBytes(NotOggPath).Data;
        var lengthOrNull = Io.LoadBytes(LengthPath).Data;
        if (oggOrNull is not { } ogg || notOggOrNull is not { } notOgg || lengthOrNull is not { } length)
            return;

        if (Vorbis.Decode(ogg) is not { } d)
        {
            Check.Fail("the ogg did not decode");
            return;
        }
        Check.That(d.Channels == 2 && d.Rate == 22050, $"decode meta mismatch: ch={d.Channels} rate={d.Rate}");
        int frames = d.Samples.Count / 4 / d.Channels;
        Check.That(frames == 4410, $"expected 4410 frames, got {frames}");
        float left = 0;
        float right = 0;
        for (int i = 0; i < frames; i++)
        {
            float l = F32(d.Samples, (i * 2) * 4);
            float r = F32(d.Samples, (i * 2 + 1) * 4);
            left += l * l;
            right += r * r;
        }
        float leftRms = Math.Sqrt(left / frames);
        float rightRms = Math.Sqrt(right / frames);
        Check.That(Math.Abs(leftRms - 0.3536f) < 0.02f, $"left RMS must be about 0.354, got {leftRms}");
        Check.That(rightRms < 0.01f, $"right must be silent, got RMS {rightRms}");

        Check.That(Vorbis.Decode(notOgg) == null, "a wav must not decode as ogg");
        Check.That(Vorbis.Decode(length) == null, "an ogg with an impossible length must not decode");

        Check.That(Assets.Ogg("vorbis-test", OggPath) != null, "Assets.Ogg did not declare a snd");
        Check.Pass();
    }
}
