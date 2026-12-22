// Not TinyC#: on .NET this file stands for the strings that the tcs runtime has in C.

namespace TinySystem;

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

static partial class Texts
{
    public static partial List<string> Chars(this string text)
    {
        List<string> chars = [];
        foreach (var rune in text.EnumerateRunes()) chars.Add(rune.ToString());
        return chars;
    }

    public static partial List<byte> Utf8(this string text) => List<byte>.Of(Encoding.UTF8.GetBytes(text));

    public static partial string? ToTextOrNull(this List<byte> utf8) =>
        System.Text.Unicode.Utf8.IsValid(List<byte>.Storage(utf8)) ? Encoding.UTF8.GetString(List<byte>.Storage(utf8)) : null;

    // These four are never called, because `string` has them itself.
    public static partial bool Contains(this string text, string part) => text.Contains(part);
    public static partial bool StartsWith(this string text, string part) => text.StartsWith(part, System.StringComparison.Ordinal);
    public static partial bool EndsWith(this string text, string part) => text.EndsWith(part, System.StringComparison.Ordinal);
    public static partial string Trim(this string text) => text.Trim();
    internal static partial string Replaced(string text, string part, string other) => text.Replace(part, other);

    public static partial string ToLowerAscii(this string text) => string.Create(text.Length, text, (into, from) =>
    {
        for (var i = 0; i < into.Length; i++) into[i] = char.IsAsciiLetterUpper(from[i]) ? (char)(from[i] + 32) : from[i];
    });

    public static partial string ToUpperAscii(this string text) => string.Create(text.Length, text, (into, from) =>
    {
        for (var i = 0; i < into.Length; i++) into[i] = char.IsAsciiLetterLower(from[i]) ? (char)(from[i] - 32) : from[i];
    });

    public static partial List<string> SplitBy(this string text, string mark) => List<string>.Of(text.Split(mark));

    public static partial (string Before, string After)? Cut(this string text, string mark)
    {
        var at = text.IndexOf(mark, System.StringComparison.Ordinal);
        return at < 0 ? null : (text[..at], text[(at + mark.Length)..]);
    }

    public static partial string Join(this List<string> parts, string between) => string.Join(between, (System.ReadOnlySpan<string>)List<string>.Storage(parts));

    // .NET lets a number end in characters of the number 0, and reads NaN and Infinity in any case and between spaces. TinyC# does not.
    public static partial int? ToIntOrNull(this string text) =>
        EndsInDigit(text) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
    public static partial long? ToLongOrNull(this string text) =>
        EndsInDigit(text) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
    public static partial float? ToFloatOrNull(this string text) =>
        EndsInDigit(text) || text.EndsWith('.')
            ? float.TryParse(text, Real, CultureInfo.InvariantCulture, out var n) ? n : null
            : text switch { "NaN" => float.NaN, "Infinity" => float.PositiveInfinity, "-Infinity" => float.NegativeInfinity, _ => null };
    public static partial double? ToDoubleOrNull(this string text) =>
        EndsInDigit(text) || text.EndsWith('.')
            ? double.TryParse(text, Real, CultureInfo.InvariantCulture, out var n) ? n : null
            : text switch { "NaN" => double.NaN, "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity, _ => null };

    const NumberStyles Real = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
    static bool EndsInDigit(string text) => text.Length > 0 && char.IsAsciiDigit(text[^1]);

    // Places are bytes in UTF-8, and a string of .NET is UTF-16. A program asks about one text many times in a row, or about two in turn, so the
    // bytes of the last two are kept. Of these the older one stays when it was asked about again: a line does not go because of the parts cut out of
    // it. Threads can share this, as text and bytes never change; the flag may be wrong, and then the bytes are only made once more.
    sealed record Recent(string? Text, byte[] Bytes, string? Older, byte[] OlderBytes)
    {
        public bool OlderIsInUse;
    }
    static Recent recent = new(null, [], null, []);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static byte[] Bytes(string text)
    {
        var last = recent;
        return ReferenceEquals(text, last.Text) ? last.Bytes : BytesOf(text, last);
    }

    static byte[] BytesOf(string text, Recent last)
    {
        if (ReferenceEquals(text, last.Older))
        {
            last.OlderIsInUse = true;
            return last.OlderBytes;
        }
        var bytes = Encoding.UTF8.GetBytes(text);
        recent = last.OlderIsInUse ? new(text, bytes, last.Older, last.OlderBytes) : new(text, bytes, last.Text, last.Bytes);
        return bytes;
    }

    public static partial int ByteCount(this string text) => Bytes(text).Length;
    internal static partial byte Byte(string text, int at) => Bytes(text)[at];
    internal static partial string Part(string text, int from, int count) => Encoding.UTF8.GetString(Bytes(text), from, count);

    internal static partial int Code(string text, int at)
    {
        _ = Rune.DecodeFromUtf8(System.MemoryExtensions.AsSpan(Bytes(text), at), out var rune, out _);
        return rune.Value;
    }

    internal static partial int Find(string text, string part, int from)
    {
        var at = System.MemoryExtensions.IndexOf(System.MemoryExtensions.AsSpan(Bytes(text), from), Encoding.UTF8.GetBytes(part));
        return at < 0 ? -1 : from + at;
    }

    internal static partial int FindLast(string text, string part) =>
        part == "" ? text.ByteCount() : System.MemoryExtensions.LastIndexOf(System.MemoryExtensions.AsSpan(Bytes(text)), Encoding.UTF8.GetBytes(part));

    internal static partial string OfCode(int code) => new Rune(code).ToString();
}
