using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LubTest.Tests;

/// <summary>Games in a window with the mouse of an X server (PrivateDisplay, Pointer): what --headless and --virtual, which have no window, cannot show.</summary>
public static class Window
{
    private static readonly string[] Labels = ["tools", "window"];

    public static IEnumerable<Test> All(Site site)
    {
        if (!site.Linux) yield break;
        yield return new Test("window.capture-mouse", Labels, run => Play(run, [], Captured));
        yield return new Test("window.capture-mouse-lider", [.. Labels, "lider"], run => Play(run, ["--", "--active", "--open", "work/Hide.cs", "--no-hints"], CapturedInLider));
    }

    /// <summary>The game of these tests: the left button hides the cursor and shows it again, the right one only shows it. It says where the mouse is and how far it moved in all.</summary>
    private const string Hide = """
        using Lub;

        class Hide : IGame
        {
            Vec2 at = new Vec2(-1, -1);
            float moved = 0;
            bool focused = true;

            public void Init() => App.Config(new ConfigOptions { Width = 900, Height = 600 });

            public void Frame(float dt)
            {
                foreach (var e in Input.Events())
                {
                    if (e is MouseMoveEvent move) Console.WriteLine($"move at {move.Position.X},{move.Position.Y}");
                    if (e is MouseDownEvent down) Console.WriteLine($"down at {down.Position.X},{down.Position.Y}");
                }
                moved += Input.MouseDelta().X;
                if (Input.MousePos() != at || Input.MouseDelta().X != 0) Console.WriteLine($"at {Input.MousePos().X},{Input.MousePos().Y} moved {moved}");
                at = Input.MousePos();
                if (Input.Focused() != focused) Console.WriteLine($"focused {Input.Focused()}");
                focused = Input.Focused();
                if (Input.MousePressed()) Input.CaptureMouse(!Input.MouseCaptured());
                if (Input.MousePressed(MouseButton.Right)) Input.CaptureMouse(false);
                if (Input.MousePressed() || Input.MousePressed(MouseButton.Right))
                {
                    Console.WriteLine($"hidden {Input.MouseCaptured()} at {at.X},{at.Y}");
                    moved = 0;
                }
                Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
                Gfx.EndPass();
            }
        }

        """;

    /// <summary>What a game writes, waited for part by part.</summary>
    private sealed class Reader(Run run, Started lub)
    {
        private int _read;

        /// <summary>Waits for the next line that matches, and gives the lines from the last one waited for up to it.</summary>
        public async Task<string> Until(string line)
        {
            var took = Stopwatch.StartNew();
            while (true)
            {
                var text = lub.Stdout[_read..];
                var found = Regex.Match(text, "^" + line + "$", RegexOptions.Multiline);
                if (found.Success)
                {
                    _read += found.Index + found.Length;
                    return text[..(found.Index + found.Length)];
                }
                run.Check(lub.Running && took.Elapsed < TimeSpan.FromSeconds(60), $"the game did not write [{line}], but:\n{text}");
                await Task.Delay(20);
            }
        }
    }

    private static async Task Play(Run run, string[] lider, Func<Run, Pointer, Reader, Task> test)
    {
        if (Site.Which("Xvfb") == null || !Pointer.Works)
        {
            run.Log("no Xvfb with libXtst and libXi here: not run");
            return;
        }
        await Prepare.Lub(run);
        var dir = Path.Combine(run.Temp, "hide");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Hide.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        File.WriteAllText(Path.Combine(dir, "Hide.cs"), Hide);
        using var display = PrivateDisplay.Start(run);
        using var pointer = new Pointer(display);
        string[] args = [.. lider.Length > 0 ? ["edit"] : Array.Empty<string>(), "Hide.csproj", "--state-dir", Path.Combine(run.Temp, "state"), .. lider];
        var lub = run.Start(run.Site.Lub, run.GameArgs(args, null), new Dictionary<string, string?>(display.Env) { ["XDG_DATA_HOME"] = Path.Combine(run.Temp, "data") }, dir);
        try
        {
            await test(run, pointer, new Reader(run, lub));
        }
        finally
        {
            lub.Kill();
        }
    }

    /// <summary>A hidden cursor stays where it was hidden, for Input.MousePos and the events of the mouse too, however far the mouse moves, and it is shown there.</summary>
    private static async Task Captured(Run run, Pointer pointer, Reader game)
    {
        await game.Until("at .*");
        // The cursor starts in the middle of the display, where the window is
        var window = pointer.Window;
        var (left, top) = (pointer.At.X - pointer.In(window).X, pointer.At.Y - pointer.In(window).Y);

        async Task HideAt(int x, int y)
        {
            pointer.MoveTo(left + x, top + y);
            await game.Until($"at {x},{y} moved .*");
            pointer.Click();
            await game.Until($"hidden True at {x},{y}");
        }
        void Shown(int x, int y, string when) => run.Check(pointer.In(window) == (x, y), $"the cursor is at {pointer.In(window)} of the window and not at {(x, y)} {when}");

        await HideAt(300, 200);
        for (var i = 1; i <= 3; i++)
        {
            pointer.MoveBy(1000, 10);
            await game.Until($"at 300,200 moved {i * 1000}");
        }
        pointer.Click();
        var lines = await game.Until("hidden False at 300,200");
        run.Check(lines.Contains("down at 300,200\n"), "the button went down at another place:\n" + lines);
        Shown(300, 200, "after it was shown");
        pointer.MoveBy(5, 0);
        lines = await game.Until("at 305,200 moved 5");
        run.Check(!Regex.IsMatch(lines, @"at (?!30[05],200)"), "the mouse was at another place on the way:\n" + lines);

        // The cursor is seen while the window has no keyboard, and hides again where it went meanwhile, even with the mouse already on its way
        await HideAt(300, 200);
        pointer.Focus(1);
        await game.Until("focused False");
        pointer.MoveTo(left + 500, top + 400);
        pointer.Focus(window);
        pointer.MoveBy(1000, 0);
        await game.Until("at 500,400 moved 1000");

        // A window without the keyboard leaves the cursor alone
        pointer.Focus(1);
        await game.Until("focused False");
        Shown(500, 400, "after the window lost the keyboard");
        pointer.MoveTo(left + 600, top + 300);
        pointer.Click(3);
        await game.Until("hidden False at .*");
        Shown(600, 300, "after a window without the keyboard showed it");

        // The place is gone with a part of the window: the cursor is shown inside
        pointer.Focus(window);
        await game.Until("focused True");
        await HideAt(800, 500);
        pointer.Resize(window, 400, 300);
        await game.Until("at 399,299 moved .*");
        pointer.Click();
        await game.Until("hidden False at 399,299");
        Shown(399, 299, "after the window got smaller");
    }

    /// <summary>A game in lider gets the motion of the mouse whose cursor it hid, also where the hand would have left the picture of the game for the code beside it.</summary>
    private static async Task CapturedInLider(Run run, Pointer pointer, Reader game)
    {
        await game.Until("at .*");
        // The picture of the game is on the left, and the code on the right
        pointer.MoveTo(200, 300);
        await game.Until("at 200,.*");
        pointer.Click();
        await game.Until("hidden True at 200,.*");
        for (var i = 1; i <= 3; i++)
        {
            pointer.MoveBy(1000, 0);
            await game.Until($"at 200,.* moved {i * 1000}");
        }
    }
}
