namespace TinySystem;

// A place in a text is a number of bytes in UTF-8: 0 in front of the first character, ByteCount() behind the last one.
// Nothing here counts in UTF-16.
//
// On .NET `string` has Contains, StartsWith, EndsWith, Replace and Trim itself, and those win over the ones here.
// So the ones here do what those do.
static partial class Texts
{
    /// 文字の並び。
    /// 1 文字が 1 つの文字列になる。
    public static partial List<string> Chars(this string text);
    /// UTF-8 のバイトの並び。
    public static partial List<byte> Utf8(this string text);
    /// UTF-8 として読んだ文字列。
    /// UTF-8 でなければ `null`。
    public static partial string? ToTextOrNull(this List<byte> utf8);

    /// `part` を含むか。
    /// 空の `part` は、どの文字列にも含まれる。
    public static partial bool Contains(this string text, string part);
    /// `part` で始まるか。
    /// どの文字列も、空の `part` で始まる。
    public static partial bool StartsWith(this string text, string part);
    /// `part` で終わるか。
    /// どの文字列も、空の `part` で終わる。
    public static partial bool EndsWith(this string text, string part);
    /// 両端の空白を取り除く。
    /// 空白は Unicode で空白とされる文字で、タブと改行も含む。
    public static partial string Trim(this string text);
    /// `A` から `Z` を小文字にする。
    /// ほかの文字は変えない。
    public static partial string ToLowerAscii(this string text);
    /// `a` から `z` を大文字にする。
    /// ほかの文字は変えない。
    public static partial string ToUpperAscii(this string text);

    /// `mark` で区切った並び。
    /// 個数は `mark` の数より 1 つ多い。
    /// `mark` が空なら、全体が 1 つになる。
    public static partial List<string> SplitBy(this string text, string mark);
    /// 最初の `mark` の前と後ろ。
    /// `mark` がなければ `null`。
    /// `mark` が空なら、前は空になる。
    public static partial (string Before, string After)? Cut(this string text, string mark);
    /// 間に `between` をはさんでつなぐ。
    public static partial string Join(this List<string> parts, string between);

    /// 10 進の整数として読む。
    /// 書けるのは、先頭の `+` か `-` と、`0` から `9` の数字だけである。
    /// 数字が 1 つもないとき、空白が付いているとき、型に入らないときは `null`。
    public static partial int? ToIntOrNull(this string text);
    /// 10 進の整数として読む。
    /// 決まりは `ToIntOrNull` と同じ。
    public static partial long? ToLongOrNull(this string text);
    /// 小数として読む。
    /// 書けるのは、`+` か `-`、数字、小数点、指数 (`e10` `E-3` `e+3`) をこの順に並べたものと、`$"{x}"` が書く `NaN` `Infinity` `-Infinity` である。
    /// 小数点の前か後ろの数字は、片方だけなら省ける (`.5` `5.`)。
    /// ほかの書き方 (`+Infinity` `nan` `1e` `1_000`、前後の空白) は `null`。
    /// 書いた数に最も近い数になる。
    /// 大きすぎる数は `Infinity` に、0 に近すぎる数は 0 になり、`-` は残る。
    public static partial float? ToFloatOrNull(this string text);
    /// 小数として読む。
    /// 決まりは `ToFloatOrNull` と同じ。
    public static partial double? ToDoubleOrNull(this string text);

    /// UTF-8 のバイト数。
    public static partial int ByteCount(this string text);

    // What stands behind the checks of Texts.cs. The places are good ones.
    internal static partial string Replaced(string text, string part, string other);
    internal static partial byte Byte(string text, int at);
    internal static partial int Code(string text, int at);
    internal static partial string Part(string text, int from, int count);
    // -1 when there is none.
    internal static partial int Find(string text, string part, int from);
    internal static partial int FindLast(string text, string part);
    internal static partial string OfCode(int code);
}
