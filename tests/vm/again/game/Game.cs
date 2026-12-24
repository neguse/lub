// A change that needs C which was not there makes lub compile the whole project again. What is wrong then is said, and mended it goes on:
//   - The library beside the .ref.cs is none that lub can load, until a right one has its place
//   - The .csproj gets a mistake in the middle of it, until it is without one again
//   - The library that has been loaded is built again, with one more function, and then with other arguments for one that it had: the new one is loaded, and all that is called is in it
using Lub;

class Game : IGame
{
    int stage = 0;
    float since = 0;
    string text = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        text = Io.LoadText("test/child/Child.cs").Text ?? "";
        since = Sys.Seconds();
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        var went = App.Step(child, target, dt, new StepInput { });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (App.TakeError() is { } error)
            End($"FAIL {error}");
        var status = App.Status(child);
        var bad = status.BuildErrors.Count > 0 ? $"{status.BuildErrors[0].Path}: {status.BuildErrors[0].Text}" : "";
        if (Sys.Seconds() - since > 20)
            End($"FAIL nothing came after stage {stage}: {status.Reloads} reloads, [{bad}]");
        if (stage == 0 && status.Running)
        {
            Files.Move("test/game/Wrong.so", "test/child/More.so");
            Save("More.ref.cs", "static partial class More { public static partial int Twice(int x); }\n");
            Save("Child.cs", text.Replace("=> x", "=> More.Twice(x) + 1"));
            Next();
        }
        else if (stage == 1 && bad != "")
        {
            Expect("a library without an extension", bad, ": there is no function More_Twice in C");
            Files.Move("test/game/More.so", "test/child/More.so");
            Save("Child.cs", text.Replace("=> x", "=> More.Twice(x) + 2"));
            Next();
        }
        else if (stage == 2 && bad == "" && status.Reloads == 1)
        {
            Files.Move("test/game/Less.so", "test/child/Less.so");
            Files.BreakMeanwhile("test/child/Child.csproj");
            Save("Less.ref.cs", "static partial class Less { public static partial int Half(int x); }\n");
            Save("Child.cs", text.Replace("=> x", "=> Less.Half(x) + 3"));
            Next();
        }
        else if (stage == 3 && bad != "")
        {
            Expect("a .csproj with a mistake", bad, "Child.csproj: Compile Remove=\"Child.cs\"");
            Expect("the app goes on", $"{status.Running} {status.Reloads}", "True 1");
            Save("Child.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            Next();
        }
        else if (stage == 4 && bad == "" && status.Reloads == 2)
        {
            Files.Move("test/game/Most.so", "test/child/More.so");
            Save("More.ref.cs", "static partial class More { public static partial int Twice(int x); public static partial int Thrice(int x); }\n");
            Save("Child.cs", text.Replace("=> x", "=> More.Thrice(x) + More.Twice(x) == x * 3 + 20 ? x + 4 : throw new Exception(\"a function of the library from before\")"));
            Next();
        }
        else if (stage == 5 && status.Reloads == 3 && went)
        {
            Files.Move("test/game/Last.so", "test/child/More.so");
            Save("More.ref.cs", "static partial class More { public static partial int Twice(string text); }\n");
            Save("Child.cs", text.Replace("=> x", "=> More.Twice(\"four\") == 8 ? x + 5 : throw new Exception(\"a function of the library from before\")"));
            Next();
        }
        else if (stage == 6 && status.Reloads == 4 && went)
        {
            End("PASS");
        }
        else if (stage >= 5 && (bad != "" || !went))
        {
            End($"FAIL a library that was built again, after stage {stage}: {bad}");
        }
    }

    void Next()
    {
        stage++;
        since = Sys.Seconds();
    }

    void Save(string name, string to)
    {
        if (Io.SaveText($"test/child/{name}", to) is { } error)
            End($"FAIL {error}");
    }

    void Expect(string what, string got, string want)
    {
        if (!got.StartsWith(want))
            End($"FAIL {what}: {got}, not {want}");
    }

    void End(string result)
    {
        Console.WriteLine(result);
        App.Quit(result == "PASS" ? 0 : 1);
    }
}
