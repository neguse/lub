// App.Inputs: collects the compile inputs from the game's .csproj (the same rules as when lub opens a .csproj), named as the game names files.
// null on web, because it cannot read .csproj.
using System;
using Lub;

public static class TestAppInputs
{
    public static void OnFrame(float dt)
    {
        var inputs = App.Inputs("TestAppInputs.csproj");
        if (Sys.IsWeb())
        {
            Check.That(inputs == null, "test_app_inputs: the web player cannot read a .csproj");
            Check.Pass();
            return;
        }
        Check.That(inputs != null, "test_app_inputs: no inputs for tests/cs/TestAppInputs.csproj");
        Check.That(inputs!.Entry == "TestAppInputs", "test_app_inputs: entry " + inputs.Entry);
        // The paths are the game's: the project's files from where the game named the .csproj (its directory), and cs-lib, the one embedded in lub, by its path in the game
        Check.That(("\n" + inputs.Sources).Contains("\nTestAppInputs.cs\n"), "test_app_inputs: the test file is not a source");
        Check.That(!("\n" + inputs.Sources).Contains("\n/") && !inputs.Sources.Contains(":"), "test_app_inputs: a source is named by its path on the machine");
        Io.LoadText("TestAppInputs.cs", out var source, out _, out _, out _);
        Check.That(source != null && source.Contains("public static class TestAppInputs"), "test_app_inputs: the source cannot be read by its name");
        Check.That(inputs.Sources.Contains("\ncs-lib/lubx/") && !inputs.Sources.Contains("lub_stub.cs"),
            "test_app_inputs: the sources should have cs-lib without the stub");
        Check.That(inputs.Refs.Contains("cs-lib/lub_stub.cs\n"), "test_app_inputs: the stub is not a ref");
        Check.That(inputs.Dirs == ".\n", "test_app_inputs: dirs " + inputs.Dirs);
        Check.That(App.Inputs("Missing.csproj") == null, "test_app_inputs: a missing .csproj has inputs");
        Check.Pass();
    }

    public static ErrorAction OnError(string message) { return Check.OnError(message); }
}
