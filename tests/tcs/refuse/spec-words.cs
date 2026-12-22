//---- #if and its family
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
//---- a name for #if
#define DEBUG //! #
#undef DEBUG //! #
//---- #region
#region Player //! #
class Player { }
#endregion //! #
//---- #pragma and #nullable
#pragma warning disable CS0649 //! #
#pragma warning restore //! #
#pragma checksum "a.cs" "{406EA660-64CF-4C82-B6F0-42D48172A799}" "ab" //! #
#nullable enable warnings //! #
#nullable disable annotations //! #
#nullable restore //! #
class Player { }
//---- #line
#line 200 "Level.lvl" //! #
#line hidden //! #
#line (1, 1) - (5, 60) 10 "Level.lvl" //! #
#line default //! #
class Level { }
//---- #error and #warning
#error The level is not ready //! #
#warning Draw a better bat //! #
class Level { }
//---- a line that begins with # and is nothing in C#
#include "level.cs" //! #
class Level { }
//---- one half of a character
static class Text { const string Smile = "\uD83D"; } //! \U0001F44D
//---- a character that takes two units of UTF-16
static class Text { const int Smile = '😀'; } //! '
//---- \x and \e
static class Text
{
    const string Bell = "\x7"; //! behind \
    const string Red = "\e[31m"; //! behind \
}
//---- a string with @
static class Paths { const string Save = @"C:\save"; } //! @
//---- a string with @ and $
static class Paths { static string Save(string name) => @$"C:\{name}"; } //! @
//---- a raw string with $
static class Shader { static string Source(string name) => $"""void {name}()"""; } //! $
//---- a raw string with $ over some lines
static class Shader
{
    static string Source(string name) =>
        //! $
        $"""
        void {name}()
        """;
}
//---- a raw string that begins with more than three "
static class Shader { const string Source = """"say """ to it""""; } //! "
//---- a string that is bytes
static class File { static void Save() => Write("hp"u8); static void Write(string text) { } } //! u8
//---- raw strings that are bytes
static class File
{
    static List<byte> Head() => """hp"""u8; //! u8
    static List<byte> Tail() =>
        //! u8
        """
        hp
        """u8;
}
//---- binary numbers
static class Flags { const int Both = 0b11; } //! number
//---- a digit separator behind 0x
static class Flags { const int All = 0x_FF; } //! _
//---- numbers of kinds that are not there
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
//---- numbers that do not fit
static class Numbers
{
    const long Big = 3000000000; //! int
    const long Bigger = 0xFFFFFFFF; //! int
    const long Biggest = 9223372036854775808L; //! long
    const double Far = 1e400; //! double
    const float Near = 1e39f; //! float
}
//---- a name with @
class Player { int @class = 1; } //! @
//---- a name with letters of other scripts
class Player { int 体力 = 3; } //! letters
//---- a name with an escape
class Player { int h\u0070 = 3; } //! sign
//---- a name with two _ in a row
class Player { int __hp = 3; } //! __hp
//---- a word of C# as a name
class Player { int params = 3; } //! params
//---- a word of C# that is one only in some places
class Player
{
    int when = 3; //! when
    int record = 3; //! record
    int nameof = 3; //! nameof
}
//---- a type whose name has only small letters
class player { } //! player
//---- a type parameter whose name has only small letters
class Box<t> { } //! t
//---- from right in front of with
record struct Range(int Low, int High);
static class Ranges { static Range Up(Range from) => from with { High = 9 }; } //! from
//---- a sign that C# has only with pointers
static class Memory { static int Read(Player player) => player->Hp; } //! ->
class Player { public int Hp = 3; }
//---- a character that is no part of C#
class Player { int hp = 3 ¤ 2; } //! signs
//---- a quote that nothing closes
static class Text
{
    const string Name = "bat; } //! ends with
//---- a line that parts two versions of a file
class Player { int hp = 3; }
======== //! types
class Enemy { int hp = 3; }
