//---- 6.1: the order of the types is free
static class Cave { static int Bats() => Rules.Most; }
static class Rules { public const int Most = 3; }
//---- 6.2.5: < in front of a type argument, and < between two values
static class Cave
{
    static int Count<T>(List<T> all) => all.Count;
    static int Read(int depth) => Count<List<int>>([[1], [2]]) + depth;
    static bool Both(bool isLeft, bool isRight) => isLeft && isRight;
    static bool IsInside(int x, int y, int low, int high) => Both(low < x, y > high);
}
//---- 6.3.1: every sign is the longest that can be read
static class Rules { static int Read(int a, int b) => a - -b + - -a; }
//---- 6.3.1, 6.3.2: spaces, ends of lines and comments between any two words
static /* no objects */ class
    Rules // of the game
{
    static int Read /* one number */ (
        int a) =>

        a // as it is
        ;
}
//---- 6.3.2: LF and CR LF
class Player
{
    int hp = 3; // behind this stands a CR
}
//---- 6.3.2: other ends of a line
class Player
{
    int hp = 3;  //! C# ends a line at this character
    int mana = 3; //! C# ends a line at this character
}
//---- 6.3.3: comments
/* a player */ class Player // starts here
{
    /// <summary>What is left</summary>
    int hp = /* of 9 */ 3;
}
//---- 6.3.3: a comment with a form feed
// Playerof the first cave //! control character
class Player { }
//---- 6.3.3: a comment that has no end
class Cave { } /* and here it stops //! no end
//---- 6.3.4: spaces and tabs
class	Player   {	int hp = 3; }
//---- 6.3.4: other spaces
class　Player { } //! sign
class Bat { } //! sign
classSlime { } //! control character
//---- 6.4.2: the number of a character in a string
static class Text { const string Name = "B\u0061t \U0001F987"; const int First = '\u0042'; }
//---- 6.4.2: one half of a character
static class Text { const string Smile = "\uD83D"; } //! \U0001F44D
//---- 6.4.2, 6.4.3: a name with an escape
class Player { int h\u0070 = 3; } //! sign
//---- 6.4.3: names
class Player { int hp2 = 3; int max_hp = 9; int _left = 3; int maxHp = 9; }
//---- 6.4.3: a name with @
class Player { int @class = 1; } //! @
//---- 6.4.3: a name with letters of other scripts
class Player { int 体力 = 3; } //! letters
//---- 6.4.3: a name with two _ in a row
class Player { int __hp = 3; } //! __hp
//---- 6.4.3: _ as a name
class Player { int _ = 3; } //! _
//---- 6.4.4: words of C# that are free as names
class Player { int value = 3; int from = 1; int get = 2; int file = 4; int field = 5; }
//---- 6.4.4: a word of C# as a name
class Player { int params = 3; } //! params
//---- 6.4.4: a word of C# that is one only in some places
class Player
{
    int when = 3; //! when
    int record = 3; //! record
    int nameof = 3; //! nameof
}
//---- 6.4.4, 6.4.5.6: words that C# has in other places, as names
static class Words
{
    static int value = 1;
    static int Sum(int file, int field, int get, int set, int init, int from, int by, int args, int managed) =>
        file + field + get + set + init + from + by + args + managed + value;
}
//---- 6.4.5.2: true and false
static class Rules { const bool IsHard = true; const bool IsDemo = false; }
//---- 6.4.5.3: whole numbers
static class Rules { const int Most = 1_000; const int Mask = 0xFF_ff; const long Far = 5_000_000_000L; }
//---- 6.4.5.3: binary numbers
static class Flags { const int Both = 0b11; } //! number
//---- 6.4.5.3: a digit separator behind 0x
static class Flags { const int All = 0x_FF; } //! _
//---- 6.4.5.4: numbers with a part behind the point
static class Rules { const double Rate = 1.5; const double Tiny = 1.5e-3; const float Speed = 2f; const float Wide = 1e3f; }
//---- 6.4.5.4: other ways to write a number
static class Rules
{
    const float Speed = 2F; //! float is f
    const double Half = .5; //! value
    const double Rate = 2d; //! suffix
    const double Far = 1E5; //! e9
    const double Farther = 1e+5; //! e9
}
//---- 6.4.5.3, 6.4.5.4: numbers of kinds that are not there
static class Numbers
{
    const double Cost = 1.5m; //! decimal
    const long Count = 3U; //! sign
    const double Half = .5; //! value
    const float Wide = 2F; //! float is f
    const double Tall = 2d; //! suffix
    const double Far = 1E5; //! e9
    const double Farther = 1e+5; //! e9
    const int Shift = 0XFF; //! 0x
    const long Big = 3l; //! long is L
}
//---- 6.4.5.3, 6.4.5.4: numbers that do not fit
static class Numbers
{
    const long Big = 3000000000; //! int
    const long Bigger = 0xFFFFFFFF; //! int
    const long Biggest = 9223372036854775808L; //! long
    const double Far = 1e400; //! double
    const float Near = 1e39f; //! float
}
//---- 6.4.5.3: the lowest numbers
static class Rules { const int Low = -2147483648; const long Lower = -9223372036854775808L; }
//---- 6.4.5.3: the lowest number with something behind -
static class Rules
{
    const int Low = - 2147483648; //! int
    const long Lower = - /* far */ 9223372036854775808L; //! large
}
//---- 6.4.5.3: the lowest number with 0x
static class Rules { const int Low = -0x80000000; } //! int
//---- 6.4.5.5: the number of a character
static class Text { const int First = 'a'; const int Quote = '\''; const int Line = '\n'; const int Last = '\u007A'; }
//---- 6.4.5.5, 6.4.5.6: a word right behind a character or a string
static class Texts
{
    static int Kind(int one) => one switch { 'a'or 2 => 1, _ => 2 };
    static int Size(this string text) => text switch { "a"or"b" => 1, _ => 2 };
}
//---- 6.4.5.5: escapes that are not there
static class Text
{
    const int Bell = '\a'; //! behind \
    const int First = '\x41'; //! behind \
}
//---- 6.4.5.5: a character where C# has a char
static class Words
{
    static string Line() => $"{'a'}"; //! character
    static void Show() { var first = 'a'; } //! character
    static int Either(bool isFirst) => isFirst ? 'a' : 'b'; //! character
}
//---- 6.4.5.5: a character that takes two units of UTF-16
static class Text { const int Smile = '😀'; } //! '
//---- 6.4.5.6: strings
static class Text
{
    const string Name = "the \"bat\"\n";
    const string Help = """
        press "A"
          to jump
        """;
}
//---- 6.4.5.6: \x and \e
static class Text
{
    const string Bell = "\x7"; //! behind \
    const string Red = "\e[31m"; //! behind \
}
//---- 6.4.5.6: a string with @
static class Paths { const string Save = @"C:\save"; } //! @
//---- 6.4.5.6: a raw string that begins with more than three "
static class Shader { const string Source = """"say """ to it""""; } //! "
//---- 6.4.5.6: a string that is bytes
static class File { static void Save() => Write("hp"u8); static void Write(string text) { } } //! u8
//---- 6.4.5.6: raw strings that are bytes
static class File
{
    static List<byte> Head() => """hp"""u8; //! u8
    static List<byte> Tail() =>
        //! u8
        """
        hp
        """u8;
}
//---- 6.4.5.6: a quote that nothing closes
static class Text
{
    const string Name = "bat; } //! ends with
//---- 6.4.5.7: null
class Player { string? name = null; int? best = null; }
//---- 6.4.6: signs
static class Rules
{
    static int Read(List<int> hits, int x, bool isOn)
    {
        x += 1; x >>= 2; x++;
        return isOn && hits.Count >= 3 ? hits[0] % 4 : x << 1 | ~x;
    }
}
//---- 6.4.6: a sign that C# has only with pointers
static class Memory { static int Read(Player player) => player->Hp; } //! ->
class Player { public int Hp = 3; }
//---- 6.4.6: signs that are not there
static class Scores
{
    static void Fill(int? best) { best ??= 3; } //! ??=
    static global::Bat? Boss() => null; //! global
}
class Bat { }
//---- 6.4.6: signs that are read as one, and signs that a space cuts in two
static class Rules
{
    static int Less(int a, int b) => a--b; //! x++ and x-- are statements
    static bool IsLess(int a, int b) => a < = b; //! an assignment is a statement
}
//---- 6.5.1: a line that begins with # and is nothing in C#
#include "level.cs" //! #
class Level { }
//---- 6.5.1, 6.5.3, 6.5.5: #if and its family
class Game
{
#if DEBUG //! #
    int lives = 99;
#elif RELEASE && !DEMO //! #
    int lives = 3;
#else //! #
    int lives = 1;
#endif //! #
}
//---- 6.5.1: what stands between #if and #endif is read like the rest
class Cave { }
#if DEEP //! no lines with #
class Hole { int 3 = 4; } //! expected a name
#endif //! no lines with #
//---- 6.5.2, 6.5.4: a name for #if
#define DEBUG //! #
#undef DEBUG //! #
//---- 6.5.6: #error and #warning
#error The level is not ready //! #
#warning Draw a better bat //! #
class Level { }
//---- 6.5.7: #region
#region Player //! #
class Player { }
#endregion //! #
//---- 6.5.8: #line
#line 200 "Level.lvl" //! #
#line hidden //! #
#line (1, 1) - (5, 60) 10 "Level.lvl" //! #
#line default //! #
class Level { }
//---- 6.5.9, 6.5.10: #pragma and #nullable
#pragma warning disable CS0649 //! #
#pragma warning restore //! #
#pragma checksum "a.cs" "{406EA660-64CF-4C82-B6F0-42D48172A799}" "ab" //! #
#nullable enable warnings //! #
#nullable disable annotations //! #
#nullable restore //! #
class Player { }
