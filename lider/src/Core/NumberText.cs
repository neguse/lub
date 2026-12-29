// How a new value is written into the source in the place of a number: the way that the number is written.
using Lub;

namespace LiderCore;

static class NumberText
{
    // What 1 is worth in the last of so many digits behind the point. Below 0 it is a digit before it
    public static double Unit(int digits)
    {
        var unit = 1.0;
        for (var i = 0; i < Math.Abs(digits); i++)
            unit *= 10;
        return digits > 0 ? 1 / unit : unit;
    }

    public static double? ValueOf(string number) => (number.EndsWith("f") ? number.Slice(0, number.ByteCount() - 1) : number).ToDoubleOrNull();

    // Digits behind the point
    public static int DigitsOf(string number)
    {
        if (number.IndexOrNull(".") is not { } point)
            return 0;
        return number.ByteCount() - point - 1 - (number.EndsWith("f") ? 1 : 0);
    }

    // The value to so many digits behind the point
    public static string Fixed(double value, int digits)
    {
        if (digits <= 0)
        {
            var whole = Math.Round(value / Unit(digits)) * Unit(digits);
            return whole == 0 ? "0" : $"{whole:F0}";
        }
        // The digits without the point, with zeros in front as far as they are needed
        var all = $"{Math.Round(Math.Abs(value) * Unit(-digits)):F0}";
        var text = $"{Lists.Repeat("0", Math.Max(0, digits + 1 - all.ByteCount())).Join("")}{all}";
        var point = text.ByteCount() - digits;
        return $"{(value < 0 && all != "0" ? "-" : "")}{text.Slice(0, point)}.{text.Slice(point)}";
    }

    // The value to so many digits, written as was is: with an f if it has one, and without a point while it has none and needs none
    public static string Like(string was, double value, int digits)
    {
        if (was.EndsWith("f"))
            return $"{Fixed(value, digits)}f";
        // Without its point it would be an int
        if (was.Contains("."))
            return Fixed(Math.Round(value / Unit(digits)) * Unit(digits), Math.Max(1, digits));
        var text = Fixed(value, digits);
        return ValueOf(text) is { } worth && worth == Math.Round(worth) ? Fixed(value, Math.Min(0, digits)) : $"{text}f";
    }

    // The number without the zeros at its end that are not needed, but with at least so many digits behind the point
    public static string Short(string number, int digits)
    {
        var has = DigitsOf(number);
        var suffix = number.EndsWith("f") ? "f" : "";
        var end = number.ByteCount() - suffix.ByteCount();
        while (has > Math.Max(1, digits) && number.ByteAt(end - 1) == '0')
        {
            has--;
            end--;
        }
        return $"{number.Slice(0, end)}{suffix}";
    }

    // The number as it can stand from byte start of the line on: a -- would be an operator
    public static string InPlace(string line, int start, string number) => number.StartsWith("-") && start > 0 && line.ByteAt(start - 1) == '-' ? $" {number}" : number;

    // The numbers in was with these values, to so many digits. What is between them stays, and so does a number that is not changed
    public static string Filled(string was, List<double> values, int digits)
    {
        var numbers = LineValues.Of(was, LineState.Code).Numbers;
        var text = "";
        var at = 0;
        for (var i = 0; i < numbers.Count; i++)
        {
            var fixedText = Fixed(values[i], digits);
            var isSame = ValueOf(fixedText) == ValueOf(Fixed(numbers[i].Value, digits));
            text = $"{text}{was.Slice(at, numbers[i].Start - at)}{(isSame ? numbers[i].Text : Part(fixedText))}";
            at = numbers[i].End;
        }
        return $"{text}{was.Slice(at)}";
    }

    // As people write a part of a vector: 1, 0.8f
    static string Part(string text) => ValueOf(text) is { } worth && worth == Math.Round(worth) ? Fixed(worth, 0) : $"{Short(text, 1)}f";

    // Whether it is a 0xRRGGBB
    public static bool IsHexColor(string text)
    {
        if (!text.StartsWith("0x") || text.ByteCount() != 8)
            return false;
        for (var i = 2; i < 8; i++)
            if (DigitAt(text, i) == null)
                return false;
        return true;
    }

    static int? DigitAt(string hex, int at)
    {
        var b = hex.ByteAt(at);
        if (Lexer.IsDigit(b))
            return b - '0';
        return b >= 'a' && b <= 'f' ? b - 'a' + 10 : b >= 'A' && b <= 'F' ? b - 'A' + 10 : null;
    }

    public static Color ColorOf(string hex)
    {
        var rgb = 0;
        for (var i = 2; i < hex.ByteCount(); i++)
            rgb = rgb * 16 + (DigitAt(hex, i) ?? 0);
        return Color.Hex(rgb);
    }

    // The color as a 0xRRGGBB with the case of the letters in was
    public static string Hex(string was, Color color)
    {
        var text = $"{Byte(color.R):X2}{Byte(color.G):X2}{Byte(color.B):X2}";
        var digits = was.Slice(2);
        var isLower = digits == digits.ToLowerAscii() && digits.ToIntOrNull() == null;
        return $"0x{(isLower ? text.ToLowerAscii() : text)}";
    }

    static int Byte(float part) => (int)Math.Round(Math.Clamp(part, 0.0f, 1.0f) * 255);
}
