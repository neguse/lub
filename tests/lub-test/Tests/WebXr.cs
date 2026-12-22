#if WEB
using Microsoft.Playwright;

namespace LubTest.Tests;

/// <summary>lider in XR, in the entry page of the site (WebSite.cs) with a headset that the page only pretends to have (Web/mock-headset.js): two eyes, and two controllers that the test moves.
/// The session begins and ends while lider runs, as with the button of a page that uses web/xr.mjs.
/// Where something is in the space comes from what lider prints with --caret-log: the file that has the focus, and where its cursor is seen by each eye, from which the headset computes the point.
///   X1. Without a session the page draws flat, before and after.
///   X2. Both eyes show the game and the windows, in the colors that they have without XR, each from its own place: the windows are 1.6 m away, by the numbers of lider and by the pixels.
///   X3. The focus goes to the window at which the head looks.
///   X4. The trigger gives the focus to the window at which its hand points, for each hand, and a dot shows the place. A hand without a pose does neither.
///   X5. The right grip moves the window it holds with the hand, and both grips spread it.
///   X6. The right stick scrolls.
///   X7. Y shows the keyboard, on which each hand types, also while the game has the focus. Then the trigger does nothing else.
///   X8. X closes the inspector, and the left stick steps the paused game.</summary>
public static class WebXr
{
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromMinutes(3);
    // From an input until its effect is seen, with all animations
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    // Distance from the viewer of the windows around him (Space.R)
    private const double Around = 1.6;
    // Where the headset starts
    private const double HeadHeight = 1.6;
    // The page is 1280 x 720, and each eye half of it
    private const int EyeW = 640, EyeH = 720;

    public static IEnumerable<Test> All(Site site)
    {
        yield return new Test("web-site.xr", ["web-site"], Xr) { Timeout = TimeSpan.FromMinutes(6) };
    }

    /// <summary>A point of the session, in meters: +X right, +Y up, -Z forward.</summary>
    private readonly record struct Point(double X, double Y, double Z)
    {
        public double Angle => Math.Atan2(X, -Z);
        public double Far => Math.Sqrt(X * X + Z * Z);

        public static Point On(double angle, double y, double far = Around) => new(far * Math.Sin(angle), y, -far * Math.Cos(angle));

        public override string ToString() => $"{Angle * 180 / Math.PI:0.0} degrees, {Y:0.00} m high, {Far:0.00} m away";
    }

    /// <summary>The top of the cursor in the picture of an eye (px), and its height.</summary>
    private readonly record struct Caret(int X, int Y, int H);

    // The background of the game (lider/samples/flappy/Render.cs), and the dot of a hand (Hands.Draw)
    private static bool Sky(int r, int g, int b) => Math.Abs(r - 13) <= 3 && Math.Abs(g - 13) <= 3 && Math.Abs(b - 38) <= 3;
    private static bool Black(int r, int g, int b) => r + g + b == 0;
    private static bool Dot(int r, int g, int b) => Math.Abs(r - 100) <= 14 && Math.Abs(g - 226) <= 14 && Math.Abs(b - 247) <= 14;

    private static async Task Xr(Run run)
    {
        await using var entry = await EntryPage.Make(run, "mock-headset.js");
        var page = entry.Page;
        Task<int> Frames() => page.EvaluateAsync<int>("() => window.headset.frames()");
        // Waits until lider drew that many frames for the eyes
        async Task Draw(int frames)
        {
            int until = await Frames() + frames;
            for (var end = DateTime.Now + Limit; DateTime.Now < end && await Frames() < until;) await Task.Delay(10);
        }
        // What is done to the headset is seen by lider in its next frame, and its effect is in the one after
        async Task Headset(string call, object? arg = null)
        {
            await page.EvaluateAsync($"(a) => window.headset.{call}", arg);
            await Draw(2);
        }
        Task Look(double yaw, double pitch = 0) => Headset("look(...a)", new[] { yaw, pitch });
        Task Aim(int hand, Point at) => Headset("aim(a.hand, a.at)", new { hand, at = new { x = at.X, y = at.Y, z = at.Z } });
        Task Set(int hand, object values) => Headset("set(a.hand, a.values)", new { hand, values });
        async Task Keys(params string[] keys)
        {
            foreach (var key in keys) await page.Keyboard.PressAsync(key);
        }
        // Waits until test is true. false if it never was
        async Task<bool> Until(Func<Task<bool>> test)
        {
            for (var end = DateTime.Now + Limit; DateTime.Now < end; await Task.Delay(50))
                if (await test()) return true;
            return false;
        }

        // The file that takes the keys ("" while the game does)
        string Focus() => entry.Lines().LastOrDefault(l => l.StartsWith("lider_focus", StringComparison.Ordinal))?["lider_focus ".Length..].Split('/')[^1] ?? "";
        Task<bool> Focused(string file) => Until(() => Task.FromResult(Focus() == file));
        // The cursor as each eye sees it. The two are printed in turn, and what is near is farther to the right for the left eye
        (Caret Left, Caret Right) Carets()
        {
            var last = entry.Lines().Where(l => l.StartsWith("lider_caret", StringComparison.Ordinal)).TakeLast(2)
                .Select(l => l.Split(' ')[1..].Select(int.Parse).ToArray()).Select(v => new Caret(v[0], v[1], v[2])).OrderByDescending(c => c.X).ToArray();
            return last.Length == 2 ? (last[0], last[1]) : default;
        }
        // The same once it stands still. A window that is on its way moves in every frame
        async Task<(Caret Left, Caret Right)> Still()
        {
            var before = Carets();
            for (var end = DateTime.Now + Limit; DateTime.Now < end;)
            {
                await Draw(3);
                var now = Carets();
                if (now == before) break;
                before = now;
            }
            return before;
        }
        // The middle of the cursor in the space. lider prints it for a display that is as wide as both eyes together
        async Task<Point> Cursor()
        {
            var (left, right) = await Still();
            object Place(Caret c) => new { x = c.X / (2.0 * EyeW), y = (c.Y + c.H / 2.0) / EyeH };
            var at = await page.EvaluateAsync<double[]>("(a) => { const at = window.headset.pointOf(...a); return [at.x, at.y, at.z]; }", new[] { Place(left), Place(right) });
            return new Point(at[0], at[1], at[2]);
        }
        async Task Pull(int hand, Point at)
        {
            await Aim(hand, at);
            await Set(hand, new { trigger = 1 });
        }
        async Task Tap(int hand, string button)
        {
            await Set(hand, new Dictionary<string, bool> { [button] = true });
            await Set(hand, new Dictionary<string, bool> { [button] = false });
        }

        await page.GotoAsync(entry.Url, new() { WaitUntil = WaitUntilState.Load });
        var ready = await entry.WaitSettled(ReadyLimit);
        run.Check(ready == "ready", "the page did not start: " + ready);
        await page.Locator("#canvas").FocusAsync();

        // X1
        double flat = 0;
        await Until(async () => (flat = EntryPage.Fraction(await entry.Shot("flat"), Sky)) > 0.2);
        entry.Check("X1 without a session the page draws flat", flat > 0.2, "sky " + EntryPage.Pct(flat));

        // X2
        await Headset("start()");
        entry.Check("X2 lider draws both eyes", await Until(async () => await Frames() > 0));
        (double Left, double Right) sky = (0, 0);
        await Until(async () =>
        {
            var eyes = await entry.Shot("eyes");
            sky = (EntryPage.Fraction(eyes, Sky, 0, EyeW), EntryPage.Fraction(eyes, Sky, EyeW));
            return sky.Left > 0.05 && sky.Right > 0.05;
        });
        entry.Check("X2 both eyes show the game in its colors", sky.Left > 0.05 && sky.Right > 0.05, $"sky left {EntryPage.Pct(sky.Left)}, right {EntryPage.Pct(sky.Right)}");
        // Two windows of code around the viewer
        await Keys("Alt+l", "Control+p");
        await page.Keyboard.TypeAsync("Bird.cs");
        await Keys("Enter");
        entry.Check("X2 the second file opens", await Focused("Bird.cs"), Focus());
        await Keys("Control+Alt+ArrowRight");

        // X3
        entry.Check("X3 looking ahead gives the focus to the window there", await Focused("Flappy.cs"), Focus());
        var flappy = await Cursor();
        entry.Check("X2 the windows are around the viewer", Math.Abs(flappy.Far - Around) < 0.1, flappy.ToString());
        var seen = await Still();
        var stereo = await entry.Shot("stereo");
        var (shift, expected) = (Shift(stereo, seen.Left), (seen.Left.X - seen.Right.X) / 2);
        entry.Check("X2 the pictures of the eyes are apart by as much", Math.Abs(shift - expected) <= 1, $"{shift} px, expected {expected}");
        await Look(1);
        entry.Check("X3 turning the head gives the focus to the other window", await Focused("Bird.cs"), Focus());
        var bird = await Cursor();

        // X4. Up there is no window, so the head does not take the focus
        await Look(0, 1.2);
        await Pull(1, flappy);
        entry.Check("X4 the trigger of the right hand gives the focus", await Focused("Flappy.cs"), Focus());
        await Set(1, new { trigger = 0 });
        await Pull(0, bird);
        entry.Check("X4 the trigger of the left hand gives the focus", await Focused("Bird.cs"), Focus());
        await Set(0, new { trigger = 0 });
        await Aim(1, flappy);
        await Headset("lose(1)");
        await Set(1, new { trigger = 1 });
        entry.Check("X4 the trigger of a hand without a pose does nothing", Focus() == "Bird.cs", Focus());
        await Set(1, new { trigger = 0 });
        await Look(0);
        await Focused("Flappy.cs");
        await Aim(0, Point.On(-0.1, HeadHeight));
        await Aim(1, Point.On(0.1, HeadHeight));
        async Task<(double Left, double Right)> Dots()
        {
            var png = await entry.Shot("dots");
            return (EntryPage.Fraction(png, Dot, 0, EyeW) * EyeW * EyeH, EntryPage.Fraction(png, Dot, EyeW) * EyeW * EyeH);
        }
        (double Left, double Right) dots = (0, 0);
        entry.Check("X4 dots show where the hands point", await Until(async () => (dots = await Dots()) is { Left: >= 8, Right: >= 8 }), $"{dots.Left:0} and {dots.Right:0} px");
        await Headset("lose(0)");
        await Headset("lose(1)");
        entry.Check("X4 a hand without a pose shows no dot", await Until(async () => (dots = await Dots()) is { Left: < 4, Right: < 4 }), $"{dots.Left:0} and {dots.Right:0} px");

        // X5
        await Aim(1, flappy);
        await Set(1, new { grip = 1 });
        var to = Point.On(flappy.Angle + 0.2, flappy.Y - 0.15);
        await Aim(1, to);
        var held = await Cursor();
        entry.Check("X5 the grip moves the window with the hand", Math.Abs(held.Angle - to.Angle) < 0.04 && Math.Abs(held.Y - to.Y) < 0.05, $"the cursor is at {held}, the hand points at {to}");
        var small = (await Still()).Left.H;
        await Aim(0, flappy);
        await Set(0, new { grip = 1 });
        await Headset("spread(a)", 0.12);
        var large = (await Still()).Left.H;
        entry.Check("X5 both grips spread it", large > small * 1.2, $"the cursor was {small} px high and is {large}");
        await Headset("spread(a)", 0);
        await Still();
        await Set(0, new { grip = 0 });
        await Set(1, new { grip = 0 });

        // X6
        await Keys("Control+Home");
        for (int i = 0; i < 16; i++) await Keys("ArrowDown");
        var line = (await Still()).Left;
        await Set(1, new { stickY = -1 });
        var scrolled = line;
        await Until(() => Task.FromResult((scrolled = Carets().Left).Y < line.Y - line.H));
        await Set(1, new { stickY = 0 });
        entry.Check("X6 the right stick scrolls down", scrolled.Y < line.Y - line.H, $"the cursor was at {line.Y} px and is at {scrolled.Y}");

        // X7. The keyboard is flat, 1.1 m ahead, with its middle 0.3 m below the eyes: 15 keys wide and 6 rows high, a key 0.06 x 0.054 m
        static Point OnKeyboard(double column, double row) => new((column - 7.5) * 0.06, HeadHeight - 0.3 - (row - 3) * 0.054, -1.1);
        await Tap(0, "secondary");
        var typed = (await Still()).Left;
        for (int hand = 1; hand >= 0; hand--)
        {
            var before = typed;
            await Pull(hand, OnKeyboard(7.5, 5.5));
            await Until(() => Task.FromResult(Carets().Left.X > before.X));
            await Set(hand, new { trigger = 0 });
            typed = (await Still()).Left;
            entry.Check($"X7 the {(hand == 1 ? "right" : "left")} hand types a space on the keyboard", typed.X > before.X && typed.X < before.X + 2 * before.H, $"the cursor was at {before.X} px and is at {typed.X}");
        }
        await Keys("F1");
        entry.Check("X7 F1 gives the focus to the game", await Focused(""), Focus());
        await Look(0, 1.2);
        await Pull(1, bird);
        await Draw(4);
        entry.Check("X7 the trigger then does nothing on a window", Focus() == "", Focus());
        await Set(1, new { trigger = 0 });
        await Pull(1, OnKeyboard(2, 0.5));
        entry.Check("X7 but it presses F1 on the keyboard", await Until(() => Task.FromResult(Focus() != "")), Focus());
        await Set(1, new { trigger = 0 });
        await Tap(0, "secondary");
        await Look(0);
        await Focused("Flappy.cs");

        // X8. The game stands still, so that only what the hands do changes the picture. The cursor blinks, which is a few pixels
        await Keys("F5");
        var paused = await entry.Shot("paused");
        int changed = 0;
        entry.Check("X8 the paused game stands still", await Until(async () =>
        {
            await Draw(2);
            var before = paused;
            paused = await entry.Shot("paused");
            return (changed = Changed(before, paused)) < 500;
        }), $"{changed} px changed");
        await Set(0, new { stickX = -1 });
        entry.Check("X8 the left stick steps it back", await Until(async () => (changed = Changed(paused, await entry.Shot("stepped"))) > 2000), $"{changed} px changed");
        await Set(0, new { stickX = 0 });
        paused = await entry.Shot("paused");
        await Tap(0, "primary");
        entry.Check("X8 X closes the inspector", await Until(async () => (changed = Changed(paused, await entry.Shot("no-inspector"), 0, EyeW / 5)) > 2000), $"{changed} px changed at the left edge");

        // X1
        await page.EvaluateAsync("() => window.headset.end()");
        // Around the windows an eye sees nothing, but the flat picture fills the display
        double empty = 1;
        await Until(async () => (empty = EntryPage.Fraction(await entry.Shot("flat-again"), Black)) < 0.01);
        entry.Check("X1 when the session ends the page draws flat again", empty < 0.01, "black " + EntryPage.Pct(empty));

        run.Log($"{await Frames()} frames");
        run.Log(string.Join("\n", entry.Lines().Where(l => !l.StartsWith("lider_caret", StringComparison.Ordinal))));
        entry.Finish();
    }

    /// <summary>By how many pixels what is around the cursor of the left eye is farther to the left in the picture of the right eye: the shift at which the two are most alike.</summary>
    private static int Shift(PngDiff.Image eyes, Caret at)
    {
        int x0 = at.X / 2, y0 = at.Y;
        long best = long.MaxValue;
        int found = 0;
        for (int shift = 0; shift < 200; shift++)
        {
            long apart = 0;
            for (int y = y0; y < y0 + 120; y++)
            {
                for (int x = x0; x < x0 + 160; x++)
                {
                    if (x - shift < 0) continue;
                    var (a, b) = (eyes.Rgb(x, y), eyes.Rgb(EyeW + x - shift, y));
                    apart += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                }
            }
            if (apart >= best) continue;
            best = apart;
            found = shift;
        }
        return found;
    }

    /// <summary>The number of pixels between the columns x0 and x1 that are clearly not the same. What only fades a little from one picture to the next does not count.</summary>
    private static int Changed(PngDiff.Image a, PngDiff.Image b, int x0 = 0, int x1 = EyeW)
    {
        int n = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = x0; x < x1; x++)
                if (EntryPage.Differ(a.Rgb(x, y), b.Rgb(x, y))) n++;
        return n;
    }
}
#endif
