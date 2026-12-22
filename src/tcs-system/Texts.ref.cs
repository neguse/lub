namespace TinySystem;

// A string is whole characters (Chars) or UTF-8 (Utf8). Nothing here counts in UTF-16.
static partial class Texts
{
    /// The characters, each as a string of its own.
    public static partial List<string> Chars(this string text);
    public static partial List<byte> Utf8(this string text);
    /// null when the bytes are not UTF-8.
    public static partial string? ToTextOrNull(this List<byte> utf8);

    public static partial bool Contains(this string text, string part);
    public static partial bool StartsWith(this string text, string part);
    public static partial bool EndsWith(this string text, string part);
    /// Every `part` becomes `other`.
    public static partial string Replace(this string text, string part, string other);
    /// Without the spaces, tabs and line ends at both ends.
    public static partial string Trim(this string text);
    /// What stands between the marks: one more than there are marks.
    public static partial List<string> SplitBy(this string text, string mark);
    /// What stands before and after the first `mark`.
    public static partial (string Before, string After)? Cut(this string text, string mark);
    public static partial string Join(this List<string> parts, string between);

    /// A whole number in decimal, with a `-` or without; null when it is anything else or does not fit.
    public static partial int? ToIntOrNull(this string text);
    public static partial long? ToLongOrNull(this string text);
    public static partial float? ToFloatOrNull(this string text);
    public static partial double? ToDoubleOrNull(this string text);
}

static partial class Console
{
    public static partial void WriteLine(string text);
}
