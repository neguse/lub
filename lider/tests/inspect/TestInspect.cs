// Checks the inspector rows (InspectTree). The rows are made from the classes and values of the game (game/Game.cs).
//   - The roots are the game's classes, with the entry (Game) first. Child rows follow only for open nodes
//   - A list whose elements are all instances of the same class becomes a table with a header row (the columns are the fields of the first element) and one row per element. A missing field is ""
//   - A list with more than ChunkSize elements is split into nodes of ChunkSize each, and elements follow only for open chunks
//   - When a value that has not changed for a while changes, Glow is set, and a value that changes every frame does not set it
//   - The jump target of a row is the class for roots and instances, class.field for fields, and none for element values
// The game builds the list on the first frame and changes Shelf.Calm at a fixed frame. Glow is checked on the frame where the Calm change is seen.
using Lub;
using LiderCore;

class TestInspect : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    InspectTree tree = new InspectTree { };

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
        // Wait for the game build
        if (Test.Failed || lider.GameFrames() == 0)
            return;
        frames++;
        if (frames == 1)
        {
            tree.Refresh(lider.OpenedGame().Watched());
            Test.Check(Names(0) == "Game", $"the first roots are {Names(0)}");
            Test.Check(Find("Shelf") >= 0 && !tree.Rows[Find("Shelf")].Open, "Shelf is not a closed root");
            tree.Toggle("Shelf");
            tree.Toggle("Shelf.Crates");
            tree.Toggle("Shelf.Many");
            tree.Toggle("Shelf.Many#2");
            tree.Refresh(lider.OpenedGame().Watched());
            var at = Find("Shelf.Crates#columns");
            Test.Check(at >= 0, "the crates are not a table");
            if (at < 0)
                return;
            var header = tree.Rows[at];
            Test.Check(header.Name == "Crate" && (header.Cells ?? throw new Exception("no cells")).Join(" ") == "Hp Name Next", $"the columns are {(header.Cells ?? throw new Exception("no cells")).Join(" ")}");
            var first = tree.Rows[at + 1];
            Test.Check(first.Key == "Shelf.Crates[0]" && (first.Cells ?? throw new Exception("no cells")).Join("|") == "3|\"a\"|Crate { Hp = 5, Name = \"b\", … }", $"the first crate is {(first.Cells ?? throw new Exception("no cells")).Join("|")}");
            Test.Check(first.Target == "Crate", $"the crate row goes to {first.Target}");
            Test.Check(tree.Rows[Find("Shelf")].Target == "Shelf", $"the root goes to {tree.Rows[Find("Shelf")].Target}");
            Test.Check(tree.Rows[Find("Shelf.Ticks")].Target == "Shelf.Ticks", $"the static field goes to {tree.Rows[Find("Shelf.Ticks")].Target}");
            var last = tree.Rows[at + 3];
            Test.Check(last.Key == "Shelf.Crates[2]" && (last.Cells ?? throw new Exception("no cells")).Join("|") == "9|\"\"|null", $"the last crate is {(last.Cells ?? throw new Exception("no cells")).Join("|")}");
            var chunks = Find("Shelf.Many#0");
            Test.Check(chunks >= 0 && tree.Rows[chunks].Name == "[0…99]" && tree.Rows[chunks + 2].Name == "[200…249]", "Many is not split by 100");
            Test.Check(tree.Rows[chunks + 3].Name == "[200]" && tree.Rows[chunks + 3].Text == "400" && tree.Rows[chunks + 3].Depth == tree.Rows[chunks].Depth + 1, "the opened chunk does not start with Many[200]");
            Test.Check(Find("Shelf.Many[249]") == chunks + 52, "the opened chunk does not hold 50 items");
            Test.Check(tree.Rows[Find("Shelf.Many[249]")].Target == "", $"an item of ints has a target: {tree.Rows[Find("Shelf.Many[249]")].Target}");
        }
        if (frames >= 2)
            tree.Refresh(lider.OpenedGame().Watched());
        if (Test.Failed || Find("Shelf.Calm") < 0)
            return;
        // Wait until the game changes Calm
        if (tree.Rows[Find("Shelf.Calm")].Text != "1")
        {
            Test.Check(frames < 600, "Shelf.Calm did not change");
            return;
        }
        Test.Check(frames > ValueFlash.SteadyFrames, "Shelf.Calm changed before it stayed long enough");
        Test.Check(tree.Rows[Find("Shelf.Calm")].Glow > 0.9f, "a value that changed after a while does not glow");
        Test.Check(tree.Rows[Find("Shelf.Ticks")].Glow == 0, "a value that changes every frame glows");
        Test.Pass();
    }

    int Find(string key)
    {
        for (var i = 0; i < tree.Rows.Count; i++)
            if (tree.Rows[i].Key == key)
                return i;
        return -1;
    }

    string Names(int at)
    {
        return at < tree.Rows.Count ? tree.Rows[at].Name : "";
    }
}
