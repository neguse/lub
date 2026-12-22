// --capture during XR takes a single PNG with the left and right eyes side by side.
// Also checks that capture waits for a frame in which both eyes were drawn: past the scheduled capture frame, it places a frame that draws nothing and a frame with only one eye.
// Run inside an XR session.
// Run with --capture <path>, the word out=<the path of the same file in the game>, and a --capture-frame smaller than FirstEye.
// The app exits after the capture, so the PNG is checked in the last frame.
using Lub;

class TestXrCapture : IGame
{
    const int FirstEye = 8;
    // The eye targets are sRGB, so 0.2 goes into the PNG as 124
    static readonly List<Color> clear = [
        new Color(1.0f, 0.0f, 0.2f),
        new Color(0.2f, 0.0f, 1.0f),
    ];
    static readonly List<List<int>> want = [
        [255, 0, 124, 255],
        [124, 0, 255, 255],
    ];
    int frame = 0;
    int eyeWidth = 0;
    int eyeHeight = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (App.Quitting())
        {
            Captured();
            return;
        }
        frame++;
        if (frame >= 1000)
        {
            Check.Fail("capture never happened");
            return;
        }
        if (!Xr.Active())
        {
            Check.Fail("XR is not active");
            return;
        }
        if (frame < FirstEye)
            return;
        for (var eye = 0; eye < (frame == FirstEye ? 1 : 2); eye++)
        {
            if (Xr.View(eye == 0 ? XrEye.Left : XrEye.Right, 0.05f, 500) is not { } view)
                return;
            eyeWidth = view.Width;
            eyeHeight = view.Height;
            Gfx.BeginPass(new PassOptions { Target = view.Target, ClearColor = clear[eye] });
            Gfx.EndPass();
        }
    }

    void Captured()
    {
        var path = Words.Value("out") ?? "";
        var image = Png.Load(path);
        if (image.Status != IoStatus.Ready || image.Pixels is not { } bytes)
        {
            Check.Fail($"capture {path} not loaded: {image.Status} {image.Error ?? "no error"}");
            return;
        }
        if (image.Width != eyeWidth * 2 || image.Height != eyeHeight)
        {
            Check.Fail($"capture is {image.Width}x{image.Height}, eye is {eyeWidth}x{eyeHeight}");
            return;
        }
        for (var eye = 0; eye < 2; eye++)
        {
            var left = eye * eyeWidth;
            var right = left + eyeWidth - 1;
            List<int> px = [left, right, left + eyeWidth / 2, left, right];
            List<int> py = [0, 0, image.Height / 2, image.Height - 1, image.Height - 1];
            for (var k = 0; k < 5; k++)
            {
                var off = py[k] * image.Stride + px[k] * 4;
                for (var i = 0; i < 4; i++)
                {
                    var got = bytes.At(off + i);
                    if (Math.Abs(got - want[eye][i]) > 2)
                    {
                        Check.Fail($"eye {eye} ({px[k]}, {py[k]}) channel {i + 1}: got {got}, want {want[eye][i]}");
                        return;
                    }
                }
            }
        }
        Check.Pass();
    }
}
