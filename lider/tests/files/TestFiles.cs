// Checks the list of files lider searches.
//   - An added .cs appears in the list searched again while lider is shown
using Lub;
using LiderCore;

class TestFiles : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    float waited = 0;
    string added = "";

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (Test.Failed)
            return;
        frames++;
        var root = Options.Root;
        var w = lider.Work();
        if (frames == 1)
        {
            added = $"{root}/added/Added.cs";
            Test.Check(!w.Files.Contains(added), $"the workspace lists {added} before it is saved");
            _ = Io.SaveText(added, "public static class Added\n{\n}\n");
            return;
        }
        waited += dt;
        if (!w.Files.Contains(added))
        {
            Test.Check(waited < 10, $"the workspace did not list {added} in 10 seconds");
            return;
        }
        Test.Pass();
    }
}
