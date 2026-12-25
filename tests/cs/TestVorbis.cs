// Lubx.Vorbis.Decode, Lubx.Vorbis.UseSound and Lubx.Assets.Ogg.
// test_vorbis_decode.ogg is 22050Hz stereo, 0.2 seconds (4410 frames); the left is a 440Hz sine wave with amplitude 0.5 and the right is silent.
// Checks the channel count, rate, and frame count of the returned PCM, and the RMS of left and right (the RMS of the sine wave is 0.5 / sqrt(2)).
// For bytes that are not ogg, Decode is null.
// test_vorbis_length.ogg is the same file, but its last page tells a length of 0x20000001 frames, which needs 4 GiB and 8 bytes: Decode is null.
// test_vorbis_parts.ogg is 22050Hz stereo, 2.2 seconds: more than UseSound decodes in one frame. What is heard of it is compared by tests/c/audio_smoke.c.
using Lub;
using Lubx;

class TestVorbis : IGame
{
    const string oggPath = "data/test_vorbis_decode.ogg";
    const string notOggPath = "data/test_audio_decode.wav";
    const string lengthPath = "data/test_vorbis_length.ogg";
    const string partsPath = "data/test_vorbis_parts.ogg";
    const int sweepFrames = 2;
    const float timeoutSeconds = 20;

    string phase = "decode";
    int phaseFrame = 0;
    float phaseSeconds = 0;
    SoundRef song = new SoundRef(0);
    bool isForwardOver = false;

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
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = sweepFrames });
    }

    void SetPhase(string next)
    {
        phase = next;
        phaseFrame = 0;
        phaseSeconds = 0;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        phaseFrame++;
        phaseSeconds += dt;
        Check.That(phaseSeconds < timeoutSeconds, $"{phase}: it takes too long. voices={Audio.Info().Voices} sounds={Audio.Info().Sounds}");
        if (phase == "decode") Decode();
        else if (phase == "once") Once();
        else Plays();
    }

    void Decode()
    {
        var oggOrNull = Io.LoadBytes(oggPath).Data;
        var notOggOrNull = Io.LoadBytes(notOggPath).Data;
        var lengthOrNull = Io.LoadBytes(lengthPath).Data;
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

        Check.That(Vorbis.UseSound("not-ogg", notOgg, 1) == null, "a wav must not be declared as ogg");
        Check.That(Vorbis.UseSound("length", length, 1) == null, "an ogg with an impossible length must not be declared");
        Check.That(Audio.Info().Sounds == 0, $"what can not be read left {Audio.Info().Sounds} sounds");
        SetPhase("once");
    }

    // A song that is declared in one frame only goes away, whether or not all of it is decoded.
    void Once()
    {
        if (song.Id == 0)
        {
            if (Io.LoadBytes(partsPath).Data is not { } bytes) return;
            if (Vorbis.UseSound("once", bytes, 1) is not { } declared)
            {
                Check.Fail("Vorbis.UseSound did not declare a sound");
                return;
            }
            song = declared;
            Check.That(Audio.Info().Sounds == 1, $"expected 1 sound, got {Audio.Info().Sounds}");
        }
        else if (Audio.Info().Sounds == 0)
        {
            SetPhase("plays");
        }
    }

    // The song can be played from the frame that declares it on, and stays the same sound.
    void Plays()
    {
        if (Assets.Ogg("song", partsPath) is not { } declared)
        {
            Check.Fail($"frame {phaseFrame}: Assets.Ogg did not declare a sound");
            return;
        }
        if (phaseFrame == 1) song = declared;
        Check.That(declared == song, $"frame {phaseFrame}: the sound was {song.Id}, and is {declared.Id}");
        Audio.Voice("forward", declared, volume: 0, pitch: 4);
        // Starts at the end, which is decoded last
        Audio.Voice("backward", declared, volume: 0, pitch: -4);
        Audio.Voice("loop", declared, volume: 0, pitch: 4, loop: true);
        if (phaseFrame == 1)
            Check.That(Audio.VoicePlaying("forward") && Audio.VoicePlaying("backward"), "a voice does not play in the frame that declares the sound");
        Check.That(Audio.VoicePlaying("loop"), $"frame {phaseFrame}: the loop has ended");
        isForwardOver = isForwardOver || !Audio.VoicePlaying("forward");
        if (!Audio.VoicePlaying("backward"))
        {
            Check.That(isForwardOver, "the voice that has to wait for the end of the song ended first");
            Check.Pass();
        }
    }
}
