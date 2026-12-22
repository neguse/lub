using Common;

namespace Bind;

// Small pieces of the English in the errors.
static class Words
{
    // What stands in an error until it is whole: the number of a type between two of the first, and the second in front of what gets an article.
    const string Mark = "\u0001";
    const string Article = "\u0002";
    static readonly List<string> vowels = ["a", "e", "i", "o", "u", "A", "E", "I", "O"];

    // A declared type. How it is written depends on the others in the same error.
    public static string Name(TypeNumber type) => $"{Mark}{type.Number}{Mark}";

    // With a or an in front.
    public static string A(string name) => $"{Article}{name}";

    // Two types with one short name are written with their namespaces.
    public static Error Finished(Error error, TypeTable table)
    {
        var parts = error.Text.SplitBy(Mark);
        List<TypeNumber> types = [];
        for (var i = 1; i < parts.Count; i += 2) types.Add(new TypeNumber(parts[i].ToIntOrNull() ?? 0));
        for (var i = 0; i < types.Count; i++) parts[i * 2 + 1] = NameAmong(types, types[i], table);
        var named = parts.Join("").SplitBy(Article);
        for (var i = 1; i < named.Count; i++) named[i] = WithArticle(named[i]);
        return new Error(error.At, named.Join(""));
    }

    static string NameAmong(List<TypeNumber> types, TypeNumber type, TypeTable table)
    {
        var name = table.NameOf(type);
        return types.Any(other => other != type && table.NameOf(other) == name) ? table.WholeNameOf(type) : name;
    }

    static string WithArticle(string rest) => vowels.Any(vowel => rest.StartsWith(vowel)) ? $"an {rest}" : $"a {rest}";

    public static string Counted(int count, string what) => count == 0 ? $"no {what}" : count == 1 ? $"1 {what}" : $"{count} {what}s";
}
