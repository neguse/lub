// Texts: strings, the places in them, and what an editor does with a line.
using TinySystem;

namespace LibTexts;

static class Program
{
    static void Main()
    {
        Look();
        Cut();
        Change();
        Places();
        Walk();
        Words();
        Codes();
        Long();
    }

    static string Row(List<string> parts) => parts.Select(part => $"<{part}>").Join("");
    static string Shown(int? number) => number is { } n ? $"{n}" : "none";

    static void Look()
    {
        var text = "a\u00E9\u3042\U0001F600";
        Console.WriteLine($"{Row(text.Chars())} {text.ByteCount()}: {text.Utf8().Select(b => $"{b:X2}").Join(" ")}");
        Console.WriteLine($"{Row("".Chars())} {"".ByteCount()} {"".Utf8().Count}");
        Console.WriteLine($"{text.Contains("\u3042")} {text.Contains("b")} {text.Contains("")} {"".Contains("")} {"".Contains("a")}");
        Console.WriteLine($"{text.StartsWith("a\u00E9")} {text.StartsWith("\u00E9")} {text.StartsWith("")} {text.EndsWith("\U0001F600")} {text.EndsWith("a")} {text.EndsWith("")}");
        Console.WriteLine($"{Row(["\u3000 a b\t\n".Trim(), "\u200Ba".Trim().ToUpperAscii(), " \t ".Trim()])}");
        List<byte> good = [0xE3, 0x81, 0x82];
        List<byte> cut = [0xE3, 0x81];
        List<byte> none = [];
        Console.WriteLine($"{good.ToTextOrNull() ?? "not UTF-8"} {cut.ToTextOrNull() ?? "not UTF-8"} {none.ToTextOrNull() == ""}");
    }

    static void Cut()
    {
        Console.WriteLine($"{Row("a,b,,c,".SplitBy(","))} {Row("".SplitBy(","))} {Row("abc".SplitBy(""))} {Row("a--b---c".SplitBy("--"))}");
        Console.WriteLine($"{Halves("name = value = 3", " = ")} {Halves("name", "=")} {Halves("=", "=")} {Halves("ab", "")}");
        Console.WriteLine($"{"a,b,,c".SplitBy(",").Join(";")} {"abc".Chars().Join("-")} <{"".Chars().Join("-")}>");
    }

    static string Halves(string text, string mark) => text.Cut(mark) is { } cut ? $"<{cut.Before}|{cut.After}>" : "no mark";

    static void Change()
    {
        Console.WriteLine($"{"aaaaa".Replace("aa", "b")} {"a.b.c".Replace(".", "")} {"abc".Replace("x", "y")} {"\u3042\u3044\u3042".Replace("\u3042", "\u3046\u3048")}");
        Console.WriteLine($"{"Az\u00C9\u0130 k".ToLowerAscii()} {"aZ\u00E9\u0131 K".ToUpperAscii()}");
    }

    static void Places()
    {
        var text = "a\u00E9\u3042\U0001F600a";
        Console.WriteLine($"{Shown(text.IndexOrNull("a"))} {Shown(text.IndexOrNull("a", 1))} {Shown(text.IndexOrNull("a", 11))} {Shown(text.IndexOrNull("\u3042"))} {Shown(text.IndexOrNull("b"))}");
        Console.WriteLine($"{Shown(text.LastIndexOrNull("a"))} {Shown(text.LastIndexOrNull("\u00E9\u3042"))} {Shown(text.LastIndexOrNull("b"))}");
        Console.WriteLine($"{Shown(text.IndexOrNull(""))} {Shown(text.IndexOrNull("", 11))} {Shown(text.LastIndexOrNull(""))}");
        Console.WriteLine($"{Row([text.Slice(0, 3), text.Slice(3, 7), text.Slice(11, 0), text.Slice(0, 11)])}");
        Console.WriteLine($"{text.ByteAt(0)} {text.ByteAt(2):X} {text.CodeAt(1):X} {text.CodeAt(3):X} {text.CodeAt(6):X}");
    }

    // The same characters from the front, from the back and as a list.
    static void Walk()
    {
        var text = "x\u0000\u007F\u0080\u07FF\u0800\uFFFF\U00010000\U0010FFFF";
        List<string> there = [];
        for (var at = 0; at < text.ByteCount(); at = text.NextAt(at)) there.Add(text.Slice(at, text.NextAt(at) - at));
        List<string> back = [];
        for (var at = text.ByteCount(); at > 0; at = text.PreviousAt(at)) back.Insert(0, text.Slice(text.PreviousAt(at), at - text.PreviousAt(at)));
        Console.WriteLine($"{there.Count} {there.Join("") == text} {there.Join("|") == back.Join("|")} {there.Join("|") == text.Chars().Join("|")}");
    }

    // A key press in the middle of a line, and the word under the cursor.
    static void Words()
    {
        var line = "var \u540D\u524D = count_2 + 1;";
        var at = line.IndexOrNull("nt_") ?? 0;
        var typed = $"{line.Slice(0, at)}X{line.Slice(at, line.ByteCount() - at)}";
        Console.WriteLine(typed);
        var from = at;
        while (from > 0 && IsWord(typed.ByteAt(from - 1))) from--;
        var end = at;
        while (end < typed.ByteCount() && IsWord(typed.ByteAt(end))) end++;
        Console.WriteLine($"{from} {end} {typed.Slice(from, end - from)}");
        var previous = typed.PreviousAt(at + 1);
        Console.WriteLine($"{typed.Slice(0, previous)}{typed.Slice(at + 1, typed.ByteCount() - at - 1)}" == line ? "deleted" : "wrong");
    }

    static bool IsWord(byte b) => b >= 0x80 || b == '_' || b >= '0' && b <= '9' || b >= 'a' && b <= 'z' || b >= 'A' && b <= 'Z';

    static void Codes()
    {
        List<int> codes = [0x41, 0xE9, 0x3042, 0x1F600];
        Console.WriteLine($"{codes.Select(code => Texts.CharOf(code)).Join("")} {codes.All(code => Texts.CharOf(code).CodeAt(0) == code)}");
    }

    static void Long()
    {
        var line = Lists.Repeat("0123456789\u3042", 10000).Join("");
        var marks = 0;
        for (var at = line.IndexOrNull("9\u3042"); at is { } found; at = line.IndexOrNull("9\u3042", found + 1)) marks++;
        Console.WriteLine($"{line.ByteCount()} {marks} {line.SplitBy("\u3042").Count} {line.Replace("\u3042", "").ByteCount()} {Shown(line.LastIndexOrNull("0"))}");
    }
}
