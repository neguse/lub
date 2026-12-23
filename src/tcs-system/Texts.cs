namespace TinySystem;

static partial class Texts
{
    /// `part` を前から順に全部 `other` に置き換える。
    /// 空の `part` は bug である。
    public static string Replace(this string text, string part, string other) =>
        part == "" ? throw new Exception("an empty text cannot be replaced") : Replaced(text, part, other);

    /// 位置 `at` のバイト。
    /// ここだけは、文字の途中を指してもよい。
    /// 範囲の外は bug である。
    public static byte ByteAt(this string text, int at) =>
        at >= 0 && at < text.ByteCount() ? Byte(text, at) : throw new Exception($"{at} is outside a text of {text.ByteCount()} bytes");

    /// 位置 `at` から始まる文字の番号 (Unicode のコードポイント)。
    /// 終わりの位置は bug である。
    public static int CodeAt(this string text, int at) => Code(text, First(text, at));

    /// 位置 `at` から始まる文字の、次の文字の位置。
    /// 最後の文字なら `ByteCount()`。
    /// 終わりの位置は bug である。
    public static int NextAt(this string text, int at)
    {
        var code = Code(text, First(text, at));
        return at + (code < 0x80 ? 1 : code < 0x800 ? 2 : code < 0x10000 ? 3 : 4);
    }

    /// 位置 `at` の前にある文字の位置。
    /// 0 は bug である。
    public static int PreviousAt(this string text, int at)
    {
        var place = Edge(text, at) - 1;
        if (place < 0) throw new Exception("there is no character before the first one");
        while (!IsEdge(text, place)) place--;
        return place;
    }

    /// 位置 `from` から `count` バイトの文字列。
    /// `count` を書かなければ、終わりまで。
    /// 負の `count` と、終わりより後ろか文字の途中に届く `count` は bug である。
    public static string Slice(this string text, int from, int? count = null)
    {
        var start = Edge(text, from);
        var size = count ?? text.ByteCount() - start;
        return size >= 0 ? Part(text, start, Edge(text, start + size) - start) : throw new Exception($"a text of {size} bytes");
    }

    /// 位置 `from` から後ろで、最初の `part` の位置。
    /// なければ `null`。
    /// 空の `part` は `from` にある。
    public static int? IndexOrNull(this string text, string part, int from = 0)
    {
        var at = Find(text, part, Edge(text, from));
        return at < 0 ? null : at;
    }

    /// 最後の `part` の位置。
    /// なければ `null`。
    /// 空の `part` は終わりにある。
    public static int? LastIndexOrNull(this string text, string part)
    {
        var at = FindLast(text, part);
        return at < 0 ? null : at;
    }

    /// 番号 (Unicode のコードポイント) の文字。
    /// 文字のない番号 (`0xD800` から `0xDFFF` まで、負の数、`0x10FFFF` より大きい数) は bug である。
    public static string CharOf(int code) =>
        code >= 0 && code < 0xD800 || code >= 0xE000 && code < 0x110000 ? OfCode(code) : throw new Exception($"no character has the number {code}");

    // The bytes behind the first one of a character are 10xxxxxx.
    static bool IsEdge(string text, int at) => at == text.ByteCount() || (Byte(text, at) & 0xC0) != 0x80;

    static int Edge(string text, int at)
    {
        if (at < 0 || at > text.ByteCount()) throw new Exception($"{at} is outside a text of {text.ByteCount()} bytes");
        return IsEdge(text, at) ? at : throw new Exception($"{at} is in the middle of a character");
    }

    static int First(string text, int at) => at < text.ByteCount() ? Edge(text, at) : throw new Exception($"{at} is outside a text of {text.ByteCount()} bytes");
}
