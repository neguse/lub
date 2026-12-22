/* Chapter 3: how names, numbers, characters and strings are written. */
using TinySystem;

namespace Reader;

/// Colors of the text on the screen.
static class Palette
{
    public const int White = 0xFF_FFFF; // red, green, blue
    public const long Everything = 0x7FFF_FFFF_FFFF_FFFFL;
    public const int Lowest = -2147483648;
    public const long LowestLong = -9223372036854775808L;
    public const int Million = 1_000_000;

    public const double Tiny = 1.5e-3;
    public const double Huge = 2e9;
    public const float Half = 0.5f;
    public const float Two = 2f;
    public const double People = 8_100_000_000.5;
    public const float Light = 2.99e8f;
}

static class Escapes
{
    public const string Quote = "say \"hi\"\tor \'bye\'\r\n\0\\";
    public const string Smile = "\U0001F600 and \u3042 and あ";
    public const string OneLine = """a "raw" line with \ in it""";
    public const string Shader = """
        void main() {
            color = "red";
        }

        """;

    static bool IsDigit(int code) => code >= '0' && code <= '9';

    static int ValueOf(int code) => code switch
    {
        'a' or 'A' => 10,
        '\n' or '\\' or '\'' or '\u3042' => 0,
        _ => IsDigit(code) ? code - '0' : -1,
    };

    static List<int> Digits() => ['0', '1', 'a' + 1, -'a'];

    static byte Newline() => (byte)'\n';

    static float Wide() => 'W';
}

// Words that mean something to C# only in some places are names here
class Names
{
    int value = 1;
    int get = 2;
    int set = 3;
    int from = 4;
    int select = 5;
    int file = 6;
    int field = 7;
    int _hidden = 8;
    int x_1 = 9;

    public int Sum() => value + get + set + from + select + file + field + _hidden + x_1;
}
