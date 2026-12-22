// Sys.InspectSet: the opener rewrites values of an app opened with App.Use.
// It can write statics and fields: int, float, bool, string, null for references, struct fields, List elements, and fields of class instances, and the next frame runs from those values.
// Things that cannot be written (an object itself, a struct itself, a path that cannot be followed, text that cannot be read as a value) give a reason, and the value does not change.
using Lub;

record struct TestInspectSetPoint(int X, float Y);

class TestInspectSetThing
{
    public int Hp = 3;
    public string Name = "a";
    public TestInspectSetThing? Next = null;
}

class TestInspectSetChild : IGame
{
    int counter = 100;
    static float speed = 1.5f;
    bool on = false;
    string label = "start";
    TestInspectSetPoint at = new TestInspectSetPoint(0, 0);
    List<int> items = [1, 2, 3];
    TestInspectSetThing thing = new TestInspectSetThing { Next = new TestInspectSetThing { } };

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        counter++;
        speed *= 2;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
    }
}

class TestInspectSet : IGame
{
    int frame = 0;
    const string Class = "TestInspectSetChild";
    // The object of the game
    const string Child = "game(TestInspectSetChild)";

    static string Read(AppRef child, string parent, string name)
    {
        foreach (var n in Sys.Inspect(child, parent, 0, 100))
        {
            if (n.Name == name) return n.Text;
        }
        return "(none)";
    }

    static void Set(AppRef child, string path, string text)
    {
        var error = Sys.InspectSet(child, path, text);
        var ok = error == null;
        Check.That(ok, $"InspectSet {path} = {text} failed: {error ?? ""}");
    }

    static void Refused(AppRef child, string path, string text, string why)
    {
        var errorOrNull = Sys.InspectSet(child, path, text);
        var ok = errorOrNull == null;
        Check.That(!ok && errorOrNull is { } error && error.Contains(why), $"InspectSet {path} = {text} should be refused with '{why}': {ok} {errorOrNull ?? ""}");
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", ".lub/all.tcsb", Class);
        if (frame == 0)
        {
            // Cannot write to an app that has not loaded a module yet
            Check.That(Sys.InspectSet(child, $"{Child}.counter", "1") != null, "InspectSet before the first Step must fail");
        }
        Check.That(App.Step(child, rt, dt, new StepInput { }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        frame++;
        if (frame == 1)
        {
            Set(child, $"{Child}.counter", "50");
            Set(child, $"{Class}.speed", "-2.25");
            Set(child, $"{Child}.on", "true");
            Set(child, $"{Child}.label", "\"he said \\\"hi\\\"\"");
            Set(child, $"{Child}.at.X", "7");
            Set(child, $"{Child}.at.Y", "0.5");
            Set(child, $"{Child}.items[1]", "20");
            Set(child, $"{Child}.thing.Hp", "9");
            Set(child, $"{Child}.thing.Next.Name", "\"b\"");
            Check.That(Read(child, Child, "counter") == "50", $"counter is {Read(child, Child, "counter")}");
            Check.That(Read(child, Class, "speed") == "-2.25", $"speed is {Read(child, Class, "speed")}");
            Check.That(Read(child, Child, "on") == "true", $"on is {Read(child, Child, "on")}");
            Check.That(Read(child, Child, "label") == "\"he said \\\"hi\\\"\"", $"label is {Read(child, Child, "label")}");
            Check.That(Read(child, $"{Child}.at", "X") == "7" && Read(child, $"{Child}.at", "Y") == "0.5", $"at is {Read(child, Child, "at")}");
            Check.That(Read(child, $"{Child}.items", "[1]") == "20", $"items[1] is {Read(child, $"{Child}.items", "[1]")}");
            Check.That(Read(child, $"{Child}.thing", "Hp") == "9", $"thing.Hp is {Read(child, $"{Child}.thing", "Hp")}");
            Check.That(Read(child, $"{Child}.thing.Next", "Name") == "\"b\"", $"thing.Next.Name is {Read(child, $"{Child}.thing.Next", "Name")}");
            // Refuses things that cannot be written, and the value does not change
            Refused(child, $"{Child}.counter", "many", "is no value of the type");
            Refused(child, $"{Child}.counter", "1.5", "is no value of the type");
            Refused(child, $"{Child}.on", "1", "is no value of the type");
            Refused(child, $"{Child}.label", "bare", "is no value of the type");
            Refused(child, $"{Child}.thing", "5", "can not be set");
            Refused(child, $"{Child}.at", "5", "can not be set");
            Refused(child, $"{Child}.missing", "5", "nothing is at");
            Refused(child, Child, "5", "can not be set");
            Check.That(Read(child, Child, "counter") == "50", $"a refused write changed counter: {Read(child, Child, "counter")}");
            // References can be set to null
            Set(child, $"{Child}.thing.Next", "null");
            Check.That(Read(child, $"{Child}.thing", "Next") == "null", "thing.Next is still there");
        }
        if (frame == 2)
        {
            // The next frame runs from the written values
            Check.That(Read(child, Child, "counter") == "51", $"the next frame did not start from the written value: {Read(child, Child, "counter")}");
            Check.That(Read(child, Class, "speed") == "-4.5", $"the next frame did not start from the written static: {Read(child, Class, "speed")}");
            // The caller has statics of its own, and can write itself
            Check.That(Read(App.Self, Class, "speed") == "1.5", $"the speed of the caller is {Read(App.Self, Class, "speed")}");
            var own = Sys.InspectSet(App.Self, "game(TestInspectSet).frame", "9");
            Check.That(own == null && frame == 9, $"InspectSet on the own app failed: {own ?? ""}");
            Check.Pass();
        }
    }
}
