using Shapes;

namespace WriteC;

// Constants and operators as C writes them.
static class CText
{
    const string AsTheyAre = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 !#$%&'()*+,-./:;<=>@[]^_`{|}~";

    public static string Quoted(string text) => $"\"{text.Chars().Select(one => AsTheyAre.Contains(one) ? one : Octal(one)).Join("")}\"";

    // Three digits always, so that a digit behind them is not taken for one of them.
    static string Octal(string text) => text.Utf8().Select(one => OctalByte(one)).Join("");
    static string OctalByte(byte one) => $"\\{one / 64}{one / 8 % 8}{one % 8}";

    // C promises no more bytes in one string, and MSVC has a limit of 16380. A longer one is written byte by byte.
    public const int MostInQuotes = 4095;
    const int InLine = 32;

    // The lines of an array with these bytes.
    public static List<string> EachByte(List<byte> bytes)
    {
        List<string> lines = [];
        for (var start = 0; start < bytes.Count; start += InLine)
        {
            var line = "";
            for (var i = start; i < bytes.Count && i < start + InLine; i++) line = $"{line}'{OctalByte(bytes[i])}',";
            lines.Add($"  {line}");
        }
        return lines;
    }

    public static string OfInt(int value) => value == int.MinValue ? "INT32_MIN" : $"{value}";
    public static string OfLong(long value) => value == long.MinValue ? "INT64_MIN" : $"INT64_C({value})";
    public static string OfFloat(float value) => !float.IsFinite(value) ? NotFinite(value) : $"{WithPoint($"{value}")}f";
    public static string OfDouble(double value) => !double.IsFinite(value) ? NotFinite(value) : WithPoint($"{value}");

    static string NotFinite(double value) => double.IsNaN(value) ? "NAN" : value > 0 ? "INFINITY" : "-INFINITY";

    // C takes 5 for a whole number.
    static string WithPoint(string text) => text.Contains(".") || text.Contains("E") ? text : $"{text}.0";

    public static string KindName(NumberKind number) => number switch
    {
        NumberKind.Byte => "byte",
        NumberKind.Int => "int",
        NumberKind.Long => "long",
        NumberKind.Float => "float",
        NumberKind.Double => "double",
    };

    static string CName(NumberKind number) => number switch
    {
        NumberKind.Byte => "uint8_t",
        NumberKind.Int => "int32_t",
        NumberKind.Long => "int64_t",
        NumberKind.Float => "float",
        NumberKind.Double => "double",
    };

    public static bool IsReal(NumberKind number) => number == NumberKind.Float || number == NumberKind.Double;

    public static string Converted(NumberKind from, NumberKind to, string value) =>
        IsReal(from) && !IsReal(to) ? $"tcs_{KindName(from)}_to_{KindName(to)}({value})" : $"({CName(to)}){value}";

    public static string Compared(Relation relation, NumberKind number, string left, string right)
    {
        // C compilers warn about this one, and about a variable that nothing reads.
        if (!IsReal(number) && left == right) return $"((void){left}, {(relation == Relation.Equal || relation == Relation.LessOrEqual || relation == Relation.GreaterOrEqual ? "true" : "false")})";
        if (IsReal(number) && relation == Relation.LessOrEqual) return $"TCS_AT_MOST({left}, {right})";
        if (IsReal(number) && relation == Relation.GreaterOrEqual) return $"TCS_AT_LEAST({left}, {right})";
        return $"{left} {Sign(relation)} {right}";
    }

    static string Sign(Relation relation) => relation switch
    {
        Relation.Equal => "==",
        Relation.Unequal => "!=",
        Relation.Less => "<",
        Relation.LessOrEqual => "<=",
        Relation.Greater => ">",
        Relation.GreaterOrEqual => ">=",
    };
}
