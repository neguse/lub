namespace TinySystem;

// A string is whole characters (Chars) or UTF-8 (Utf8). Nothing here counts in UTF-16.
static partial class Texts
{
    /// 文字の並び。
    /// 1 文字が 1 つの文字列になる。
    public static partial List<string> Chars(this string text);
    public static partial List<byte> Utf8(this string text);
    /// UTF-8 として読んだ文字列。
    /// UTF-8 でなければ `null`。
    public static partial string? ToTextOrNull(this List<byte> utf8);

    public static partial bool Contains(this string text, string part);
    public static partial bool StartsWith(this string text, string part);
    public static partial bool EndsWith(this string text, string part);
    /// `part` を全部 `other` に置き換える。
    public static partial string Replace(this string text, string part, string other);
    /// 両端の空白を取り除く。
    /// 空白は Unicode で空白とされる文字で、タブと改行も含む。
    public static partial string Trim(this string text);
    /// `mark` で区切った並び。
    /// 個数は `mark` の数より 1 つ多い。
    public static partial List<string> SplitBy(this string text, string mark);
    /// 最初の `mark` の前と後ろ。
    /// `mark` がなければ `null`。
    public static partial (string Before, string After)? Cut(this string text, string mark);
    public static partial string Join(this List<string> parts, string between);

    /// 10 進の整数として読む。
    /// 整数でないか、型に入らなければ `null`。
    public static partial int? ToIntOrNull(this string text);
    public static partial long? ToLongOrNull(this string text);
    public static partial float? ToFloatOrNull(this string text);
    public static partial double? ToDoubleOrNull(this string text);
}

static partial class Console
{
    public static partial void WriteLine(string text);
}
