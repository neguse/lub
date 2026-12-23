// What the Status of an app tells of its last reload or start over, in place of what was there before.
// A reload tells the values that it could not take over, and a change that the state can not follow why the app starts over. When the app was
// asked to start over, from outside or by itself, there is nothing to tell.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;
    string text = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        text = Io.LoadText("test/child/Child.cs").Text ?? "";
    }

    public void Frame(float dt)
    {
        frame += 1;
        var child = App.Use("child", "test/child/Child.csproj", "");
        switch (frame)
        {
            case 1: Look(child, dt, 0, 0, ""); break;
            case 2:
                text = text.Replace("int size", "float size");
                App.Edit(child, "Child.cs", text);
                Look(child, dt, 1, 0, "Child.size");
                break;
            case 3:
                text = text.Replace("= 1;/* more */", "= 1; public required int Height;").Replace("{ /* more */ }", "{ Height = 2 }");
                App.Edit(child, "Child.cs", text);
                Look(child, dt, 1, 1, "Height");
                break;
            case 4: Look(child, dt, 1, 1, "Height"); break;
            case 5:
                App.Restart(child);
                Look(child, dt, 1, 2, "");
                break;
            case 6:
                text = text.Replace("int Height", "float Height");
                App.Edit(child, "Child.cs", text);
                Look(child, dt, 1, 3, "Height");
                break;
            case 7:
                text = text.Replace("isAsked = false", "isAsked = true");
                App.Edit(child, "Child.cs", text);
                Look(child, dt, 2, 3, "isAsked");
                break;
            // It has asked for it in the frame before, and this one was its last
            case 8: Look(child, dt, 2, 4, ""); break;
            default:
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    // word is in the only note. Without a word there is none
    void Look(AppRef child, float dt, int reloads, int restarts, string word)
    {
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var goes = App.Step(child, target, dt, new StepInput { });
        var status = App.Status(child);
        var notes = status.ReloadNotes.Select(note => note.Text).Join(" | ");
        Console.WriteLine($"{frame}: {status.Reloads} reloads, {status.Restarts} restarts: {notes}");
        if (goes && status.Reloads == reloads && status.Restarts == restarts && status.ReloadNotes.Count == (word == "" ? 0 : 1) && notes.Contains(word)) return;
        Console.WriteLine($"FAIL frame {frame}: want {reloads} reloads, {restarts} restarts and {(word == "" ? "no note" : $"a note of {word}")}");
        failed = true;
    }
}
