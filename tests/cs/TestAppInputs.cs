// App.Inputs: collects the compile inputs from the game's .csproj (the same rules as when lub opens a .csproj).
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
        Check.That(inputs.Sources.Contains("/tests/cs/TestAppInputs.cs\n"), "test_app_inputs: the test file is not a source");
        // cs-lib is the one embedded in lub, named by its path in the game (cs-lib/...)
        Check.That(inputs.Sources.Contains("\ncs-lib/lubx/") && !inputs.Sources.Contains("lub_stub.cs"),
            "test_app_inputs: the sources should have cs-lib without the stub");
        Check.That(inputs.Refs.Contains("cs-lib/lub_stub.cs\n"), "test_app_inputs: the stub is not a ref");
        Check.That(inputs.Dirs.Contains("/tests/cs\n") && !inputs.Dirs.Contains("cs-lib"),
            "test_app_inputs: dirs " + inputs.Dirs);
        Check.That(App.Inputs("Missing.csproj") == null, "test_app_inputs: a missing .csproj has inputs");
        Check.Pass();
    }

    public static ErrorAction OnError(string message) { return Check.OnError(message); }
}
