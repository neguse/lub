// What the tests of tests/cs check with.
// A failed check prints FAIL with the reason and ends the test with exit code 1. Check.Pass() prints PASS and ends it with exit code 0.
//
// Every test begins its Frame with
//     if (Check.Over()) return;
// which looks at how the last frame ended.
//
// A call that has to be an error stands behind the words that say so, as the last thing of its frame:
//     Check.Error("draw without a shader", "shader");
//     Gfx.Draw(...);
// It stops the frame. The next Check.Over() fails when there was no error, or one without the second text in it. An error that nothing announced fails, too.
using Lub;

record struct ExpectedError(string What, string Text);

static class Check
{
    static bool over = false;
    static ExpectedError? expected = null;

    // True when the test has passed or failed: the engine runs one more frame then, in which nothing is left to do.
    public static bool Over()
    {
        if (over) return true;
        var error = App.TakeError();
        if (expected is { } want)
        {
            expected = null;
            if (error is not { } got) Fail($"{want.What}: expected an error with '{want.Text}'");
            else That(got.Contains(want.Text), $"{want.What}: want an error with '{want.Text}', got '{got}'");
        }
        else if (error is { } unexpected)
        {
            Fail($"unexpected error: {unexpected}");
        }
        return over;
    }

    public static void Error(string what, string text)
    {
        NothingExpected();
        expected = new ExpectedError(what, text);
    }

    public static void That(bool condition, string message)
    {
        if (!condition) Fail(message);
    }

    // Only the first failure is said.
    public static void Fail(string message)
    {
        if (over) return;
        over = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }

    public static void Pass()
    {
        NothingExpected();
        if (over) return;
        over = true;
        // The tests of the exported web page (web-export.page of tests/lub-test), which get no exit code, look for this line
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    static void NothingExpected()
    {
        if (expected is { } want) Fail($"{want.What}: expected an error with '{want.Text}'");
    }
}
