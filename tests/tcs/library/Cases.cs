using System.Linq;
using System.Text;

namespace LibraryTest;

// Every function of the library, called the way a program on .NET calls it.
static class Cases
{
    // An object has no number on .NET, and what is written goes to the screen. tests/tcs/run covers both.
    public static readonly string[] WithoutCounterpart = ["TinyInside_Primitives_HashObject", "TinySystem_Console_WriteLine"];

    // How a string comes in from outside. It is no method, but the pieces that become U+FFFD have to be those of .NET.
    public static readonly Declared Scrub = new("TinySystem", "Outside", "Scrub", ["List<byte>"], "string", false);

    public static void OfOneFloat(CaseWriter to, System.Func<System.Collections.Generic.IEnumerable<float>> floats)
    {
        to.Each("TinySystem_Math_Abs_float", floats(), x => Math.Abs(x));
        to.Each("TinySystem_Math_Sqrt_float", floats(), x => Math.Sqrt(x));
        to.Each("TinySystem_Math_Floor_float", floats(), x => Math.Floor(x));
        to.Each("TinySystem_Math_Ceiling_float", floats(), x => Math.Ceiling(x));
        to.Each("TinySystem_Math_Round_float", floats(), x => Math.Round(x));
        to.Each("TinySystem_Math_Sin", floats(), Math.Sin);
        to.Each("TinySystem_Math_Cos", floats(), Math.Cos);
        to.Each("TinySystem_Math_Tan", floats(), Math.Tan);
        to.Each("TinySystem_Math_Exp", floats(), Math.Exp);
        to.Each("TinySystem_Math_Log", floats(), Math.Log);
        to.Each("TinySystem_Bits_OfFloat", floats(), Bits.OfFloat);
        to.Each("TinyInside_Show_Float", floats(), x => $"{x}");
    }

    public static void Write(CaseWriter to, Inputs inputs)
    {
        const int many = 300000;
        OfOneFloat(to, inputs.Floats);

        // ---- Two numbers
        System.Collections.Generic.IEnumerable<(float, float)> Floats() => inputs.Pairs(inputs.FewFloats(), inputs.Floats().Where((_, i) => i % 4 == 0));
        to.Each("TinySystem_Math_Min_float", Floats(), (a, b) => Math.Min(a, b));
        to.Each("TinySystem_Math_Max_float", Floats(), (a, b) => Math.Max(a, b));
        to.Each("TinySystem_Math_Atan2", Floats(), Math.Atan2);
        to.Each("TinySystem_Math_Pow", Floats(), Math.Pow);
        // Where a power is neither 0 nor Infinity.
        var chance = new System.Random(1);
        to.Each("TinySystem_Math_Pow", Enumerable.Range(0, many * 4).Select(_ => (chance.NextSingle() * 20, (chance.NextSingle() - 0.5f) * 40)), Math.Pow);
        to.Each("TinySystem_Math_Pow", Enumerable.Range(0, many).Select(_ => (1 + (chance.NextSingle() - 0.5f) / 100, (chance.NextSingle() - 0.5f) * 10000)), Math.Pow);
        to.Each("TinySystem_Math_Pow", Enumerable.Range(0, many).Select(_ => ((float)chance.Next(-300, 300), (float)chance.Next(-12, 12))), Math.Pow);
        to.Each("TinySystem_Math_Atan2", Enumerable.Range(0, many * 4).Select(_ => ((chance.NextSingle() - 0.5f) * 20, (chance.NextSingle() - 0.5f) * 20)), Math.Atan2);
        System.Collections.Generic.IEnumerable<(double, double)> Doubles() => inputs.Pairs(inputs.FewDoubles(), inputs.Doubles(many));
        to.Each("TinySystem_Math_Min_double", Doubles(), (a, b) => Math.Min(a, b));
        to.Each("TinySystem_Math_Max_double", Doubles(), (a, b) => Math.Max(a, b));
        to.Each("TinySystem_Math_Min_int", inputs.Pairs(inputs.OddInts(), inputs.Ints(many)), (a, b) => Math.Min(a, b));
        to.Each("TinySystem_Math_Max_int", inputs.Pairs(inputs.OddInts(), inputs.Ints(many)), (a, b) => Math.Max(a, b));
        to.Each("TinySystem_Math_Min_long", inputs.Pairs(inputs.OddLongs(), inputs.Longs(many)), (a, b) => Math.Min(a, b));
        to.Each("TinySystem_Math_Max_long", inputs.Pairs(inputs.OddLongs(), inputs.Longs(many)), (a, b) => Math.Max(a, b));

        // ---- One number
        to.Each("TinySystem_Math_Abs_double", inputs.Doubles(many), x => Math.Abs(x));
        to.Each("TinySystem_Math_Sqrt_double", inputs.Doubles(many), x => Math.Sqrt(x));
        to.Each("TinySystem_Math_Floor_double", inputs.Doubles(many), x => Math.Floor(x));
        to.Each("TinySystem_Math_Ceiling_double", inputs.Doubles(many), x => Math.Ceiling(x));
        to.Each("TinySystem_Math_Round_double", inputs.Doubles(many), x => Math.Round(x));
        to.Each("TinySystem_Bits_OfDouble", inputs.Doubles(many), Bits.OfDouble);
        to.Each("TinySystem_Bits_ToFloat", inputs.Ints(many), Bits.ToFloat);
        to.Each("TinySystem_Bits_ToDouble", inputs.Longs(many), Bits.ToDouble);

        // ---- Numbers to text
        to.Each("TinyInside_Show_Double", inputs.Doubles(many * 5), x => $"{x}");
        to.Each("TinyInside_Show_Int", inputs.Ints(many), x => $"{x}");
        to.Each("TinyInside_Show_Long", inputs.Longs(many), x => $"{x}");
        int[] digits = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 15, 17, 20, 60, 400, 1100];
        foreach (var n in digits)
        {
            var share = n < 10 ? many / 2 : many / 50;
            to.Each("TinyInside_Show_DoubleFixed", inputs.Doubles(share).Select(x => (x, n)), (x, n) => x.ToString($"F{n}"));
            to.Each("TinyInside_Show_FloatFixed", new Inputs(share).Floats().Select(x => (x, n)), (x, n) => x.ToString($"F{n}"));
            to.Each("TinyInside_Show_LongDecimal", inputs.Longs(share / 10).Select(x => (x, n)), (x, n) => x.ToString($"D{n}"));
            to.Each("TinyInside_Show_IntHex", inputs.Ints(share / 10).Select(x => (x, n)), (x, n) => x.ToString($"X{n}"));
            to.Each("TinyInside_Show_LongHex", inputs.Longs(share / 10).Select(x => (x, n)), (x, n) => x.ToString($"X{n}"));
        }

        // ---- Text to numbers
        to.Each("TinySystem_Texts_ToIntOrNull", inputs.Wholes(many), text => text.ToIntOrNull());
        to.Each("TinySystem_Texts_ToLongOrNull", inputs.Wholes(many), text => text.ToLongOrNull());
        to.Each("TinySystem_Texts_ToFloatOrNull", inputs.Reals(many), text => text.ToFloatOrNull());
        to.Each("TinySystem_Texts_ToDoubleOrNull", inputs.Reals(many), text => text.ToDoubleOrNull());

        // ---- Texts
        var texts = inputs.Texts(20000);
        System.Collections.Generic.IEnumerable<string> AllTexts() => texts.Concat(Inputs.AllChars());
        to.Each("TinySystem_Texts_Chars", AllTexts(), text => text.Chars());
        to.Each("TinySystem_Texts_Utf8", AllTexts(), text => text.Utf8());
        to.Each("TinySystem_Texts_ByteCount", AllTexts(), text => text.ByteCount());
        to.Each("TinySystem_Texts_Trim", AllTexts().Concat(Inputs.AllChars().Select(c => c + "x" + c)), text => text.Trim());
        to.Each("TinySystem_Texts_ToLowerAscii", AllTexts(), text => text.ToLowerAscii());
        to.Each("TinySystem_Texts_ToUpperAscii", AllTexts(), text => text.ToUpperAscii());
        to.Each("TinySystem_Texts_OfCode", Enumerable.Range(0, 0x110000).Where(Rune.IsValid), Texts.OfCode);
        to.Each("TinySystem_Texts_ToTextOrNull", inputs.Bytes(many).Select(List<byte>.Of), bytes => new MaybeText(bytes.ToTextOrNull()));
        to.Each("TinySystem_Outside_Scrub", inputs.Bytes(many).Select(List<byte>.Of), bytes => Encoding.UTF8.GetString(List<byte>.Storage(bytes)));
        to.Each("TinyInside_Primitives_HashString", texts, Hash);

        // The two long ones make a list of every answer, so they take their turn with few others.
        var parts = inputs.Parts(texts).Where(one => one.Text.Length < 1000 || one.Part.Length is 1 or 2 || one.Part == one.Text).ToArray();
        to.Each("TinySystem_Texts_Contains", parts, (text, part) => text.Contains(part));
        to.Each("TinySystem_Texts_StartsWith", parts, (text, part) => text.StartsWith(part));
        to.Each("TinySystem_Texts_EndsWith", parts, (text, part) => text.EndsWith(part));
        to.Each("TinySystem_Texts_SplitBy", parts, (text, mark) => text.SplitBy(mark));
        to.Each("TinySystem_Texts_Cut", parts, (text, mark) => text.Cut(mark));
        to.Each("TinySystem_Texts_FindLast", parts, Texts.FindLast);
        to.Each("TinySystem_Texts_Find", parts.SelectMany(one => Edges(one.Text).Select(at => (one.Text, one.Part, at))), Texts.Find);
        to.Each("TinySystem_Texts_Replaced", parts.Where(one => one.Part != "").Zip(texts.Where(text => text.Length < 1000).Concat(texts).Concat(texts).Concat(texts)
            .Concat(texts).Concat(texts).Concat(texts).Concat(texts).Concat(texts), (one, other) => (one.Text, one.Part, other.Length < 1000 ? other : "")),
            (text, part, other) => text.Replace(part, other));
        to.Each("TinyInside_Primitives_OrderString", parts.Concat(Inputs.AllChars().Zip(Inputs.AllChars().Skip(1))).Concat(Inputs.OddChars.SelectMany(a =>
            Inputs.OddChars.Select(b => ("x" + a, "x" + b)))), (a, b) => System.Math.Sign(Encoding.UTF8.GetBytes(a).AsSpanCompare(Encoding.UTF8.GetBytes(b))));

        var places = texts.SelectMany(text => Edges(text).Select(at => (text, at))).ToArray();
        to.Each("TinySystem_Texts_Byte", places.Where(one => one.at < one.text.ByteCount()), Texts.Byte);
        to.Each("TinySystem_Texts_Code", places.Where(one => one.at < one.text.ByteCount()), Texts.Code);
        to.Each("TinySystem_Texts_Code", Inputs.AllChars().Select(c => ("a" + c, 1)), Texts.Code);
        to.Each("TinySystem_Texts_Part", places.Select(one => (one.text, one.at, one.text.ByteCount() - one.at))
            .Concat(places.Select(one => (one.text, 0, one.at))), Texts.Part);

        List<string>[] lists = [[], [""], ["a"], ["", ""], .. Enumerable.Range(0, 20000).Select(i => texts[i].Chars()), .. Enumerable.Range(0, 5000).Select(i => texts[i].SplitBy("a"))];
        to.Each("TinySystem_Texts_Join", lists.SelectMany(list => new[] { "", ",", "あ😀" }.Select(between => (list, between))), (list, between) => list.Join(between));
    }

    static int AsSpanCompare(this byte[] a, byte[] b) => System.MemoryExtensions.SequenceCompareTo(System.MemoryExtensions.AsSpan(a), b);

    // Some of the places where a character begins, and the end.
    static System.Collections.Generic.IEnumerable<int> Edges(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        for (var at = 0; at < bytes.Length; at++)
            if ((bytes[at] & 0xC0) != 0x80 && (bytes.Length < 200 || at % 30011 < 4)) yield return at;
        yield return bytes.Length;
    }

    // The hash that tcs_library.c describes, so that it stays the same number on every machine.
    static int Hash(string text)
    {
        const ulong odd = 0x9E3779B97F4A7C15;
        var bytes = Encoding.UTF8.GetBytes(text);
        var hash = (ulong)bytes.Length * odd;
        for (var from = 0; from < bytes.Length; from += 8)
        {
            var part = 0ul;
            for (var i = 0; i < 8 && from + i < bytes.Length; i++) part |= (ulong)bytes[from + i] << i * 8;
            hash = (hash ^ part) * odd;
            hash ^= hash >> 32;
        }
        return (int)(hash * odd >> 32);
    }
}
