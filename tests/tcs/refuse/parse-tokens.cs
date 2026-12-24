//---- numbers
class A
{
    const long B = 2147483648; //! does not fit into an int
    const long C = 9223372036854775808L; //! does not fit into a long
    const long D = 0xFFFFFFFF; //! does not fit into an int
    const long E = -0x80000000; //! does not fit into an int
    const long F = 0xFFFFFFFFFFFFFFFFL; //! does not fit into a long
    const long G = 1l; //! the suffix of a long is L
    const float H = 1F; //! the suffix of a float is f
    const double I = 1.5d; //! a double has no suffix
    const double J = 1.5m; //! there is no decimal
    const int K = 1u; //! no numbers without a sign
    const long L = 1UL; //! no numbers without a sign
    const int M = 0b101; //! this is no number
    const int N = 0Xff; //! begins with 0x
    const int O = 1_; //! between two digits
    const int P = 0x_ff; //! between two digits
    const int Q = 12ab; //! this is no number
    const double R = 1E9; //! e9 or e-9
    const double S = 1e+9; //! e9 or e-9
    const double T = 1e; //! this is no number
    const double U = .5; //! expected a value
    const double V = 1.; //! the name
    const double W = 1e999; //! does not fit into a double
    const float X = 1e39f; //! does not fit into a float
    const double Y = 1.5L; //! L stands only behind a whole number
    const int Z = -(2147483648); //! does not fit into an int
}
//---- characters
class A
{
    const int B = 'ab'; //! one character
    const int C = ''; //! one character
    const int D = 'a; //! one character
    const int E = '\q'; //! behind \ stands one of
    const int F = '👍'; //! character
    const int G = '\x41'; //! behind \ stands one of
}
//---- strings
class A
{
    const string B = "a; //! on the line where it begins
    const string C = "\q"; //! behind \ stands one of
    const string D = "\u12"; //! digits
    const string E = "\U00110000"; //! no character
    const string F = "\uD83D"; //! no character
    const string G = "\x41"; //! behind \ stands one of
    const string H = "\a"; //! behind \ stands one of
    const string I = @"c:\a"; //! @
    const string J = "a"u8; //! there is no u8
}
//---- raw strings
class A
{
    const string B = """
        a
      b //! begins with the same spaces
        """;
    const string C = """" //! between three " and three "
        a
        """";
    const string D = """a //! stands nothing
        b
        """;
    const string E = """ //! at least one line
        """;
    const string F = """
        a"""; //! on a line of its own
    const string G = """a""""; //! between three " and three "
}
//---- a raw string without an end
class A
{
    const string B = """ //! this string has no end
        a
}
//---- $"..."
class A
{
    static string B(int c, bool d) => $"{c,5}"; //! there is no width
    static string E(int c, bool d) => $"{d ? 1 : 2}"; //! stands in ( )
    static string F(int c, bool d) => $"{c:N0}"; //! a format is
    static string G(int c, bool d) => $"{c:F}"; //! a format is
    static string H(int c, bool d) => $"{c:F123}"; //! a format is
    static string I(int c, bool d) => $"{}"; //! expected a value
    static string J(int c, bool d) => $"a } b"; //! }}
    static string K(int c, bool d) => $"{c"; //! ends on the line where it begins
    static string L(int c, bool d) => $@"{c}"; //! @
    static string M(int c, bool d) => $"""{c}"""; //! $"
    static string N(int c, bool d) => $"{c}; //! ends on the line where it begins
    static string O(int c, bool d) => $"\u007B"; //! {{
    static string P(int c, bool d) => $"{c + }"; //! expected a value
    static string Q(int c, bool d) => $"{c c}"; //! expected }
}
//---- signs that only C# has
class A
{
    static int B(int c, List<int> d)
    {
        c ??= 1; //! ??=
        c = d?.Count; //! there is no ?.
        c = d!.Count; //! there is no ! behind a value
        c = c->d; //! ->
        c = A::B(c, d); //! ::
        c = d[^1]; //! counts from the end
        c = d[1..2]; //! there are no ranges
        c = d[..]; //! there are no ranges
        c = +c; //! there is no + in front
        c = &c; //! expected a value
        c = *c; //! expected a value
        c = c <> 1; //! expected a value
        c = c === 1; //! an assignment is a statement
        return c;
    }
}
//---- raw strings with more " around them, and with words in front and behind
class A
{
    const string B = """"a """ b""""; //! between three " and three "
    //! between three " and three "
    const string C = """"
        a """ b
        """";
    //! there is no $ in front of
    const string D = $"""
        a
        """;
    //! there is no u8
    const string E = """
        a
        """u8;
    static int F = 1 //! expected ;
}
//---- a hole that ends on another line
class A
{
    static string B(int c) => $"{c //! ends on the line where it begins
        }";
    static string D(int c) => $"a {Go(c, //! ends on the line where it begins
        1, 2)} b";
    static string E(int c) => $"{c; //! ends on the line where it begins
    static int F = 1 //! expected ;
}
//---- names of more than 255 letters
class Abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb { public int abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb = 3; } //! at most 255 letters //! at most 255 letters
record struct Pos(int Abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb, int Abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb); //! at most 255 letters
static class Tools
{
    static int F<Abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb>(int abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb) //! at most 255 letters //! at most 255 letters
    {
        var abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb = 3;
        var abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb = 3; //! at most 255 letters
        return abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb;
    }
}
