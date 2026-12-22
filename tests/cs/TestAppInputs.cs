// App.Inputs: collects the compile inputs from the game's .csproj (the same rules as when lub opens a .csproj), named as the game names files.
// null on web, because it cannot read .csproj.
using Lub;

class TestAppInputs : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var inputs = App.Inputs("TestAppInputs.csproj");
        if (Sys.IsWeb())
        {
            Check.That(inputs == null, "test_app_inputs: the web player cannot read a .csproj");
            Check.Pass();
            return;
        }
        if (inputs is not { } project)
        {
            Check.Fail("test_app_inputs: no inputs for tests/cs/TestAppInputs.csproj");
            return;
        }
        Check.That(project.Entry == "TestAppInputs", $"test_app_inputs: entry {project.Entry}");
        // The paths are the game's: the project's files from where the game named the .csproj (its directory), and cs-lib, the one embedded in lub, by its path in the game
        Check.That(project.Sources.Contains("TestAppInputs.cs"), "test_app_inputs: the test file is not a source");
        Check.That(!project.Sources.Any(path => path.StartsWith("/") || path.Contains(":")), "test_app_inputs: a source is named by its path on the machine");
        var sourceOrNull = Io.LoadText("TestAppInputs.cs").Text;
        Check.That(sourceOrNull is { } source && source.Contains("class TestAppInputs"), "test_app_inputs: the source cannot be read by its name");
        Check.That(project.Sources.Any(path => path.StartsWith("cs-lib/lubx/")) && !project.Sources.Any(path => path.EndsWith(".ref.cs")),
            "test_app_inputs: the sources should have cs-lib without its declarations");
        Check.That(project.Refs.Contains("cs-lib/Lub.ref.cs"), "test_app_inputs: the declarations of the engine are not a ref");
        Check.That(project.Dirs.Count == 1 && project.Dirs[0] == ".", $"test_app_inputs: dirs {project.Dirs.Join(" ")}");
        Check.That(App.Inputs("Missing.csproj") == null, "test_app_inputs: a missing .csproj has inputs");
        Check.Pass();
    }
}
