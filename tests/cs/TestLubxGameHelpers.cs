// Checks the behavior of the game-oriented helpers of Lubx (Assets.Wav / Assets.RenderTarget / Camera3d.Project / Camera3d.ViewportRay / Ray / Sfx.Synth).
// Pure computations are checked in Init, and helpers that declare resources are checked by running frames.
using Lub;
using Lubx;

// Waveform passed to Sfx.Synth.
// Remembers the call count, the first t, and the last u
class TestLubxGameHelpersVoice
{
    public static int Calls = 0;
    public static float FirstT = -1;
    public static float LastU = 0;
    int phase = 0;

    public float Sample(float t, float u)
    {
        Calls++;
        if (FirstT < 0)
            FirstT = t;
        LastU = u;
        phase++;
        return phase * 10;
    }
}

class TestLubxGameHelpers : IGame
{
    const int sweepFrames = 2;
    // The wav read by Assets.Wav
    const string wavPath = "data/test_audio_decode.wav";

    int frame = 0;
    bool sizeRead = false;
    SoundRef? wavHandle = null;
    SoundRef firstSynth = new SoundRef(0);

    static void Near(float a, float b, float eps, string message)
    {
        Check.That(Math.Abs(a - b) <= eps, $"{message}: {a} vs {b}");
    }

    // The expected waveform of Sfx.Synth(constant 0.5, fade). Audio.Snd dedupes the same contents into the same snd
    static List<float> ExpectedFade(int n, int fade)
    {
        List<float> expected = [];
        for (int i = 0; i < n; i++)
            expected.Add(0.5f * (fade <= 0 || i < n - fade ? 1.0f : (float)(n - 1 - i) / fade));
        return expected;
    }

    static void CheckFade()
    {
        var plain = Sfx.Synth("fade_plain", 0.01f, 1, (t, u) => 0.5f);
        var faded = Sfx.Synth("fade_faded", 0.01f, 1, (t, u) => 0.5f, 10);
        var over = Sfx.Synth("fade_over", 0.01f, 1, (t, u) => 0.5f, 1000);
        Check.That(plain != faded, "a fade must change the waveform");
        Check.That(plain == Audio.UseSound("fade_expected_plain", ExpectedFade(441, 0), 1, Sfx.Rate, 1), "no fade must keep every sample");
        Check.That(faded == Audio.UseSound("fade_expected_faded", ExpectedFade(441, 10), 1, Sfx.Rate, 1), "the last 10 samples must fade linearly to 0");
        Check.That(over == Audio.UseSound("fade_expected_over", ExpectedFade(441, 441), 1, Sfx.Rate, 1), "a fade longer than the sound must be capped at its length");
    }

    // Picking a floor cell in a game: screen point -> ray -> intersection with the floor (y = 0)
    static Vec3? PickFloor(Mat4 cam, float sx, float sy, float w, float h)
    {
        var ray = Camera3d.ViewportRay(cam, sx, sy, w, h);
        if (ray.IntersectPlane(new Vec3(0, 0, 0), new Vec3(0, 1, 0)) is not { } t)
            return null;
        return ray.At(t);
    }

    static void CheckCamera()
    {
        float w = 1280;
        float h = 720;
        var vp = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 10, -10), Target = new Vec3(0, 0, 0), Aspect = w / h });
        var center = Camera3d.Project(vp, Vec3.Zero, w, h);
        Check.That(center != null, "target must project");
        if (center is not { } c)
            return;
        Near(c.X, w / 2, 1e-3f, "target x is the viewport center");
        Near(c.Y, h / 2, 1e-3f, "target y is the viewport center");
        Check.That(c.Z > 0 && c.Z < 1, "depth must be in (0, 1)");

        var rightOrNull = Camera3d.Project(vp, new Vec3(3, 0, 0), w, h);
        var upOrNull = Camera3d.Project(vp, new Vec3(0, 0, 3), w, h);
        Check.That(rightOrNull != null && upOrNull != null, "points in front must project");
        if (rightOrNull is not { } right || upOrNull is not { } up)
            return;
        Check.That(right.X > w / 2, "+x is right of center");
        Check.That(up.Y < h / 2, "+z (away from the eye) is above center");

        var behind = Camera3d.Project(vp, new Vec3(0, 15, -15), w, h);
        Check.That(behind == null, "a point behind the camera must not project");

        var midOrNull = PickFloor(vp, w / 2, h / 2, w, h);
        Check.That(midOrNull != null, "center must hit the ground");
        if (midOrNull is not { } mid)
            return;
        Near(mid.X, 0, 1e-4f, "center hit x");
        Near(mid.Y, 0, 1e-4f, "hit is on the ground");
        Near(mid.Z, 0, 1e-4f, "center hit z");

        List<float> picks = [3, 2, -5, 7, 1.5f, -4];
        for (int i = 0; i < picks.Count; i += 2)
        {
            var sOrNull = Camera3d.Project(vp, new Vec3(picks[i], 0, picks[i + 1]), w, h);
            Check.That(sOrNull != null, "round trip must project");
            if (sOrNull is not { } s)
                return;
            var hitOrNull = PickFloor(vp, s.X, s.Y, w, h);
            Check.That(hitOrNull != null, "round trip must hit");
            if (hitOrNull is not { } hit)
                return;
            Near(hit.X, picks[i], 1e-3f, "round trip x");
            Near(hit.Z, picks[i + 1], 1e-3f, "round trip z");
        }

        var ray = Camera3d.ViewportRay(vp, w / 2, h / 2, w, h);
        Near(ray.Dir.Length(), 1, 1e-6f, "ray dir is normalized");
        Near(ray.Dir.X, 0, 1e-6f, "center ray dir x");
        Near(ray.Dir.Y, -Math.Sqrt(0.5f), 1e-4f, "center ray dir y");
        Near(ray.Dir.Z, Math.Sqrt(0.5f), 1e-4f, "center ray dir z");

        var level = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 1, 0), Target = new Vec3(0, 1, 10), Aspect = w / h });
        Check.That(PickFloor(level, w / 2, h / 2, w, h) == null, "a ray parallel to the ground has no hit");
        Check.That(PickFloor(level, w / 2, 0, w, h) == null, "a ray above the horizon has no hit");
        var lowOrNull = PickFloor(level, w / 2, h - 1, w, h);
        Check.That(lowOrNull is { } low && low.Z > 0, "a ray below the horizon hits ahead of the eye");
    }

    static void CheckRay()
    {
        var ray = Ray.Toward(new Vec3(1, 5, 2), new Vec3(0, -3, 0));
        Near(ray.Dir.Y, -1, 1e-9f, "Ray.Toward normalizes dir");
        var up = new Vec3(0, 1, 0);
        var tOrNull = ray.IntersectPlane(new Vec3(0, 2, 0), up);
        Check.That(tOrNull != null, "distance to the plane y = 2");
        if (tOrNull is not { } t)
            return;
        Near(t, 3, 1e-6f, "distance to the plane y = 2");
        var p = ray.At(3);
        Near(p.X, 1, 1e-6f, "at x");
        Near(p.Y, 2, 1e-6f, "at y");
        Check.That(ray.IntersectPlane(new Vec3(0, 9, 0), up) == null, "a plane behind the origin has no hit");
        Check.That(ray.IntersectPlane(new Vec3(0, 0, 0), new Vec3(1, 0, 0)) == null, "a parallel plane has no hit");
        var slanted = Ray.Toward(new Vec3(0, 1, 0), new Vec3(1, -1, 0));
        var stOrNull = slanted.IntersectPlane(new Vec3(0, 0, 0), up);
        Check.That(stOrNull != null, "slanted ray distance");
        if (stOrNull is { } st)
            Near(st, Math.Sqrt(2), 1e-6f, "slanted ray distance");
    }

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
            ResourceSweepAfterFrames = sweepFrames,
        });
        CheckCamera();
        CheckRay();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;

        var rt = Assets.RenderTarget("game_helpers_rt", 64, 32, GfxPixelFormat.Rgba8);
        if (frame == 1) Gfx.RequestRead("game_helpers_rb", rt, 1);
        if (Gfx.TakeRead("game_helpers_rb") is { } read)
        {
            sizeRead = true;
            Check.That(read.Width == 64 && read.Height == 32, $"the render target is {read.Width}x{read.Height}, want 64x32");
        }
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        _ = Assets.RenderTarget("game_helpers_rt2", 8, 8, GfxPixelFormat.Rgba8, GfxFilter.Nearest, GfxWrap.Repeat);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        // Stop declaring so that the wav and synth snds are swept
        if (frame > 11 && frame < 11 + sweepFrames + 3)
            return;

        var handle = Assets.Wav("game_helpers_wav", wavPath);
        if (wavHandle == null)
        {
            wavHandle = handle;
            if (frame > 10)
                Check.Fail("wav must become ready within 10 frames");
            return;
        }
        if (frame <= 11)
            Check.That(handle == wavHandle, "a ready wav must keep returning the same handle");

        if (frame == 11)
        {
            CheckFade();
            var voice = new TestLubxGameHelpersVoice { };
            firstSynth = Sfx.Synth("game_helpers_synth", 0.01f, 1, (t, u) => voice.Sample(t, u));
            Check.That(firstSynth.Id != 0, "synth must return a snd handle");
            Check.That(TestLubxGameHelpersVoice.Calls == 441, $"synth must call sample once per sample ({TestLubxGameHelpersVoice.Calls})");
            Check.That(TestLubxGameHelpersVoice.FirstT == 0, "first sample is at t = 0");
            Check.That(TestLubxGameHelpersVoice.LastU < 1 && TestLubxGameHelpersVoice.LastU > 0.99f, "u must approach 1 at the end");
            var againVoice = new TestLubxGameHelpersVoice { };
            var againSynth = Sfx.Synth("game_helpers_synth", 0.01f, 1, (t, u) => againVoice.Sample(t, u));
            Check.That(againSynth == firstSynth, "the same key / version must return the same handle");
            Check.That(TestLubxGameHelpersVoice.Calls == 441, "the same version must not call sample again");
            var newVoice = new TestLubxGameHelpersVoice { };
            _ = Sfx.Synth("game_helpers_synth", 0.01f, 2, (t, u) => newVoice.Sample(t, u));
            Check.That(TestLubxGameHelpersVoice.Calls == 882, "a new version must rebuild the waveform");
        }
        else if (frame == 11 + sweepFrames + 3)
        {
            Check.That(sizeRead, "the readback did not arrive");
            Check.That(handle != null, "a swept wav must be declared again from the file");
            var rebuiltVoice = new TestLubxGameHelpersVoice { };
            var rebuilt = Sfx.Synth("game_helpers_synth", 0.01f, 2, (t, u) => rebuiltVoice.Sample(t, u));
            Check.That(rebuilt.Id != 0, "a swept synth must be recreated from the cache");
            Check.That(TestLubxGameHelpersVoice.Calls == 882, "recreating a swept synth must not call sample");
            Check.Pass();
        }
    }
}
