// The words that the runner gives a test behind `--`: a switch (`no-load`) or a name with a value (`out=capture.png`).
using Lub;

static class Words
{
    // The value of the word name=value. null when it was not given.
    public static string? Value(string name)
    {
        foreach (var word in App.Args())
            if (word.Cut("=") is { } option && option.Before == name) return option.After;
        return null;
    }

    public static bool Has(string word) => App.Args().Contains(word);
}
