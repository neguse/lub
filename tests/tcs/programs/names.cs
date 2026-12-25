//---- the own namespace goes first, then no namespace, then those that are used
//-- cave.cs
namespace Cave;
class Bat { public int Hp = 1; }
class Slime { public int Hp = 1; }
class Wolf { public int Hp = 1; }
//-- plain.cs
class Bat { public bool IsBig = true; }
class Slime { public bool IsBig = true; }
static class Plain { static bool Of(Bat bat) => bat.IsBig; }
//-- hill.cs
using Cave;
namespace Hill;
class Bat { public string Name = "b"; }
static class Here
{
    static string Of(Bat bat) => bat.Name;
    static bool Of2(Slime slime) => slime.IsBig;
    static int Of3(Wolf wolf) => wolf.Hp;
}
//---- the files of a namespace know the types of each other
//-- one.cs
namespace Cave;
class Bat { public Slime? Prey = null; }
//-- two.cs
namespace Cave;
class Slime { public Bat? Hunter = null; }
//---- using is for its own file
//-- cave.cs
namespace Cave;
class Bat { }
//-- one.cs
using Cave;
class One { Bat? bat = null; }
//-- two.cs
class Two { Bat? bat = null; } //! there is no type Bat
//---- one name in two namespaces, which nobody writes
//-- cave.cs
namespace Cave;
class Bat { }
class Wolf { }
//-- hill.cs
namespace Hill;
class Bat { }
//-- game.cs
using Cave;
using Hill;
class Den { Wolf? wolf = null; }
//---- one name in two namespaces, which somebody writes
//-- cave.cs
namespace Cave;
class Bat { }
//-- hill.cs
namespace Hill;
class Bat { }
//-- game.cs
using Cave;
using Hill;
class Den { Bat? bat = null; } //! Bat is Cave.Bat or Hill.Bat
//---- a type that a game does not see counts too, because C# sees it
//-- sound.ref.cs
namespace Sound;
internal class Voice { }
static class Mixer { public static int Of() => 1; }
//-- cave.cs
namespace Cave;
class Voice { }
//-- game.cs
using Sound;
using Cave;
class Den { Voice? voice = null; } //! Voice is
//---- what the library keeps for itself, behind using
//-- cave.cs
namespace Cave;
class Bat { public int Hp = 1; }
//-- game.cs
using TinyInside;
using Cave;
class Den { Bat? bat = null; }
//---- the name that is found first counts, even with another number of type parameters
//-- cave.cs
namespace Cave;
class Bag { public int Size = 1; }
//-- hill.cs
using Cave;
namespace Hill;
class Bag<T> { public bool IsOpen = true; }
static class Here
{
    static bool Of(Bag<int> bag) => bag.IsOpen;
    static int Of2(Bag bag) => 3; //! Bag takes 1 type, not 0
}
//---- a static class, a case and an enum are found like other types
//-- cave.cs
namespace Cave;
static class Tools { public static int Of() => 1; }
enum Kind { Bat }
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
//-- hill.cs
using Cave;
namespace Hill;
static class Tools { public static string Of() => ""; }
enum Kind { Slime }
record struct Hit(string Name);
static class Here
{
    static string Of() => Tools.Of();
    static Kind Of2() => Kind.Slime;
    static int Of3(Swing swing) => swing switch { Hit hit => 1, _ => 2 }; //! Swing has no case Hit
}
//---- the case of a union by its name, where nothing hides it
//-- cave.cs
namespace Cave;
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
//-- hill.cs
using Cave;
namespace Hill;
static class Here { static int Of(Swing swing) => swing switch { Hit hit => hit.Power, Miss => 2 }; }
//---- a namespace with the name of a type of another file
//-- one.cs
namespace Cave; //! there is a type Cave too
class Bat { }
//-- two.cs
namespace Hill;
class Cave { }
//---- an extension method is looked for like a type
//-- cave.cs
namespace Cave;
static class Bats { public static int Twice(this int n) => n * 2; public static int Half(this int n) => n / 2; }
//-- plain.cs
static class Slimes { public static string Twice(this int n) => "a"; }
static class Plain { static string Of(int n) => n.Twice(); }
//-- hill.cs
using Cave;
namespace Hill;
static class Wolves { public static bool Twice(this int n) => n > 2; }
static class Here
{
    static bool Of(int n) => n.Twice();
    static int Of2(int n) => n.Half();
}
//-- vale.cs
using Cave;
namespace Vale;
static class Here { static string Of(int n) => n.Twice(); }
//---- an extension method that does not fit is no reason to stop
//-- cave.cs
namespace Cave;
static class Bats { public static int Twice(this int n) => n * 2; }
//-- hill.cs
using Cave;
namespace Hill;
static class Wolves { public static string Twice(this string text) => text; }
static class Here
{
    static int Of(int n) => n.Twice();
    static string Of2(string text) => text.Twice();
}
//---- the nearer extension method, also where only a ? or an interface makes it fit
//-- cave.cs
namespace Cave;
interface IActor { int Act(); }
interface IHolds<T> { T Get(); }
class Bat : IActor, IHolds<string?> { public int Act() => 3; public string? Get() => null; }
static class Bats
{
    public static int Near(this Bat bat) => 1;
    public static int Held(this Bat bat) => 1;
}
//-- hill.cs
using Cave;
namespace Hill;
static class Wolves
{
    public static string Near(this IActor? actor) => "a";
    public static string Held(this IHolds<string> holds) => "b";
}
static class Here
{
    static string Of(Bat bat) => bat.Near();
    static string Of2(Bat bat) => bat.Held(); //! Bat, not
}
//---- the nearer extension method, where the types of the call say for which interface of the class it is
//-- cave.cs
namespace Cave;
interface IMark<T> { int Mark(); }
class Bat : IMark<int>, IMark<string> { public int Mark() => 3; }
static class Bats { public static int Marked<T>(this Bat bat) => 1; }
//-- hill.cs
using Cave;
namespace Hill;
static class Wolves { public static string Marked<T>(this IMark<T> mark) => "a"; }
static class Here
{
    static string Of(Bat bat) => bat.Marked<int>();
    static string Of2(Bat bat) => bat.Marked<string>();
    static int Of3(Bat bat) => bat.Marked<bool>();
}
//---- two extension methods that are equally far away
//-- cave.cs
namespace Cave;
static class Bats { public static int Twice(this int n) => n * 2; }
//-- hill.cs
namespace Hill;
static class Wolves { public static int Twice(this int n) => n * 2; }
//-- game.cs
using Cave;
using Hill;
static class Here
{
    static int Of(int n) => Bats.Twice(n) + Wolves.Twice(n);
    static int Of2(int n) => n.Twice(); //! Twice
}
//---- two methods in C with one name there, in two namespaces
//-- cave.ref.cs
namespace Cave;
static partial class Bat_Wing { public static partial int Of(); }
static partial class Wolf { public static partial int Of(); }
//-- hill.ref.cs
namespace Cave_Bat;
static partial class Wing { public static partial int Of(); } //! Wing.Of() and Bat_Wing.Of() are both Cave_Bat_Wing_Of
static partial class Wolf { public static partial int Of(); }
//-- game.ref.cs
static partial class Cave_Wolf { public static partial int Of(); } //! Cave_Wolf.Of() and Wolf.Of() are both Cave_Wolf_Of
static partial class Cave_Hill { public static partial int Of(); }
//-- game.cs
static class Cave_Bat_Wolf { static int Of() => 3; }
//---- an extension method of a namespace without using
//-- cave.cs
namespace Cave;
static class Bats { public static int Twice(this int n) => n * 2; }
//-- game.cs
static class Here { static int Of(int n) => n.Twice(); } //! Twice
//---- a method that only the library sees beside an extension method of the game
//-- sound.ref.cs
namespace Sound;
static class Mixer { internal static int Loud(string text) => 1; public static int Quiet(string text) => Loud(text); }
//-- cave.cs
namespace Cave;
static class Bats { public static string Loud(this string text) => text; }
//-- game.cs
using Sound;
using Cave;
static class Here { static string Of(string text) => text.Loud(); static int Of2(string text) => Mixer.Quiet(text); }
//---- an IGame that the engine did not write is an interface like any other
//-- toys.ref.cs
namespace Toys;
interface IGame { void Init(); void Frame(float dt); }
//-- game.cs
using Toys;
class Game : IGame { public required int Hp; public void Init() { } public void Frame(float dt) { } }
class Other { static void Main() { } }
//---- the IGame of the engine
//-- lub.ref.cs
namespace Lub;
interface IGame { void Init(); void Frame(float dt); }
//-- game.cs
using Lub;
class Game : IGame { public required int Hp; public void Init() { } public void Frame(float dt) { } } //! no field is required
//---- the games of a library
//-- lub.ref.cs
namespace Lub;
interface IGame { void Init(); void Frame(float dt); }
class First : IGame { public required int Hp; public void Init() { } public void Frame(float dt) { } } //! no field is required
class Second<T> : IGame { public void Init() { } public void Frame(float dt) { } } //! the class of a game has no type parameters
//-- game.cs
using Lub;
class Third : IGame { public void Init() { } public void Frame(float dt) { } }
//---- an IGame of the game itself, beside that of the engine
//-- lub.ref.cs
namespace Lub;
interface IGame { void Init(); void Frame(float dt); }
//-- cave.cs
namespace Cave;
interface IGame { int Of(); }
class Bat : IGame { public required int Hp; public int Of() => Hp; }
//-- game.cs
using Lub;
namespace Hill;
class Game : IGame { public void Init() { } public void Frame(float dt) { } }
