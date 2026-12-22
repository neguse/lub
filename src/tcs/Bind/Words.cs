namespace Bind;

// Small pieces of the English in the errors.
static class Words
{
    static readonly List<string> vowels = ["a", "e", "i", "o", "u", "A", "E", "I", "O"];

    // The name with a or an in front.
    public static string A(string name) => vowels.Any(vowel => name.StartsWith(vowel)) ? $"an {name}" : $"a {name}";

    public static string Counted(int count, string what) => count == 0 ? $"no {what}" : count == 1 ? $"1 {what}" : $"{count} {what}s";
}
