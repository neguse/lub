// Comments and literals. 注釈には何の文字でも書ける。👍
namespace Literals; // behind a statement

/* one /* that holds no other */
/*
 * over several lines
 */

/// A comment in front of a type.
/// Its second line, and あ.
static class Every
{
    /// In front of a field.
    const int A = 1;
    //// Four of them are no such comment.
    const int B = /* inside */ 2;

    /** Nor is this. */
    static void Numbers()
    {
        var a = 0;
        var b = 12 + 1_000 + 1__0 + 007;
        var c = 0xFF + 0xff_00;
        c = 0x7FFFFFFF;
        var d = 12L + 0xFFL;
        d = 0x7FFFFFFFFFFFFFFFL;
        d = 9223372036854775807L;
        var e = 2147483647;
        var f = -2147483648;
        var g = -9223372036854775808L;
        var h = 1.5 + 0.1 + 1e9 + 1e-3 + 1.5e-3 + 1_0.0_1 + 2e0;
        var i = 1.5f + 2f + 1e3f + 1.5e-3f + 0.1f + 3.4028235e38f + 1.17549435e-38f;
        var j = 1.7976931348623157e308 + 5e-324 + 0.1234567890123456789;
        var k = 16777217f + 0.30000001f;
        float l = 3;
        byte m = 255;
        var n = 1 .Self() + 1.Self() + 0xF.Self();
    }

    static int Self(this int x) => x;

    static int Characters(int c)
    {
        int a = 'a';
        int b = '\'' + '"' + '\\' + '\0' + '\n' + '\r' + '\t' + '\u0041' + 'あ' + ' ' + '\u3042';
        return c switch
        {
            'a' => a,
            '\n' or '/' => b,
            _ => (byte)'z',
        };
    }

    static List<string> Texts() => [
        "",
        "a b",
        "it's // no comment /* here */",
        "\\ \" \' \0 \n \r \t",
        "\u0041\u3042\uFFFD \U0001F44D\U00000041",
        "日本語 👍 {0} {{ }}",
        """a "b" \n {c}""",
    ];

    static List<string> Raw() => [
        """
        one line
        """,
        """
        two "lines" of \n text
          with more space in front

            and an empty one, and a tab	here
        """,
        """

        """,
      """
         less in front
        of 日本語 👍
      """,
    ];

    static List<string> Pieces(int x, float y, string z, bool b) => [
        $"",
        $"plain",
        $"{x}",
        $"{x}{y}",
        $"a {x} b {y} c",
        $"{{ {x} }} {{}} {{{x}}}",
        $"\\ \" \n \u3042 {z} \U0001F44D 日本語",
        $"{y:F2} {y:F0} {x:D3} {x:X2} {x:X8} {y:F12}",
        $"{(b ? 1 : 2)} {(b ? 1 : 2):D2}",
        $"{x + 1} {z.Chars().Count} { x } {-x}",
        $"{$"{x}"} {$"a {$"b {x}"} c"} {"in \"it\""}",
        $"{(x switch { 1 => "}", _ => "{" })} {new Cell(1, 2) with { X = 3 }}",
        $"{z}: {x}, {y}",
    ];
}

record struct Cell(int X, int Y);
