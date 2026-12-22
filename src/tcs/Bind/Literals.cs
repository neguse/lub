namespace Bind;

// Numbers as they are written.
static class Literals
{
    // null when the number does not fit into its kind. IsNegative: a minus stands directly in front, so that the smallest number has a literal.
    public static Constant? Read(string text, bool isNegative)
    {
        var digits = text.Replace("_", "");
        if (digits.StartsWith("0x") || digits.StartsWith("0X")) return ReadHex(digits.Chars().Skip(2), isNegative);
        var sign = isNegative ? "-" : "";
        if (digits.EndsWith("L")) return $"{sign}{digits.Replace("L", "")}".ToLongOrNull() is { } number ? number : null;
        if (digits.EndsWith("f") || digits.EndsWith("F"))
            return $"{sign}{digits.Replace("f", "").Replace("F", "")}".ToFloatOrNull() is { } single && float.IsFinite(single) ? single : null;
        if (digits.Contains(".") || digits.Contains("e") || digits.Contains("E"))
            return $"{sign}{digits}".ToDoubleOrNull() is { } real && double.IsFinite(real) ? real : null;
        return $"{sign}{digits}".ToIntOrNull() is { } small ? small : null;
    }

    // Behind the 0x. A minus in front is only taken over: -0x10 is -(0x10).
    static Constant? ReadHex(List<string> digits, bool isNegative)
    {
        var isLong = digits.Count > 0 && digits[digits.Count - 1] == "L";
        var value = 0L;
        foreach (var digit in isLong ? digits.Take(digits.Count - 1) : digits)
        {
            if (value >>> 59 != 0L) return null;
            value = value * 16L + DigitOf(digit);
        }
        if (isLong) return isNegative ? -value : value;
        if (value > int.MaxValue) return null;
        return isNegative ? -(int)value : (int)value;
    }

    static int DigitOf(string digit) => digit switch
    {
        "0" => 0,
        "1" => 1,
        "2" => 2,
        "3" => 3,
        "4" => 4,
        "5" => 5,
        "6" => 6,
        "7" => 7,
        "8" => 8,
        "9" => 9,
        "a" or "A" => 10,
        "b" or "B" => 11,
        "c" or "C" => 12,
        "d" or "D" => 13,
        "e" or "E" => 14,
        _ => 15,
    };
}
