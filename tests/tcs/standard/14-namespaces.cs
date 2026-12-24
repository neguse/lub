//---- 14.1, 14.2, 14.3, 14.6.1, 14.6.3, 14.7: a file with what it uses, its namespace and its types
using TinySystem;
namespace Cave;

class Bat { public List<int> Bites = []; }
enum Kind { Bat, Slime }
//---- 14.2, 14.7, 14.8: a file without a namespace
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Bats { public const int Hp = 3; }
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
enum Kind { Bat, Slime }
//---- 14.2: what the file uses, behind the namespace
namespace Cave;
using TinySystem; //! head of the file

class Bat { }
//---- 14.2: a type in front of the namespace
class Bat { }
namespace Cave; //! in front of
//---- 14.3: a namespace with { }
namespace Cave //! namespace A;
{
    class Player { }
}
//---- 14.1, 14.3: a namespace of two words
namespace Cave.Actors; //! one word

class Player { }
//---- 14.3: a namespace of .NET
namespace System; //! System

class Player { }
//---- 14.3: a type in the namespace of the library
namespace TinySystem; //! TinySystem

class Player { }
//---- 14.7: a namespace in a namespace
namespace Cave;
namespace Deep; //! one namespace
class Bat { }
//---- 14.4: a library under another name
extern alias Physics; //! extern //! types
class Player { }
//---- 14.1, 14.5.1, 14.5.3: using for every file
global using TinySystem; //! global
class Player { }
//---- 14.2, 14.6.3: what nobody uses
using TinyInside;

class Bag<T> { int hp = 3; int Count<U>(int n) => 1; }
enum Kind { A }
//---- 14.3: a namespace with the name of a type of the library
namespace Queue; //! Queue

class Bat { public int Hp = 3; }
//---- 14.3: a namespace with a name that the language knows
namespace Exception; //! Exception means a type everywhere

class Cave { }
//---- 14.3: another one
namespace Func; //! Func means a type everywhere

class Cave { }
//---- 14.5.2: another name for a type, in every file
global using Score = System.Int32; //! global
class Bat { }
//---- 14.5.4: the members of a type without its name, in every file
global using static TinySystem.Math; //! global
class Bat { }
//---- 14.6.1, 14.6.2: another name for a type
using Point = Cell; //! one name
record struct Cell(int X, int Y);
//---- 14.6.2: another name for a tuple
using Point = (int X, int Y); //! one name
class Player { }
//---- 14.6.1, 14.6.4: the static members of a type without its name
using static Cave; //! using
static class Cave { public const int Width = 3; }
//---- 14.6.3: a namespace that is not there
using Phisics; //! Phisics
class Player { }
//---- 14.6.3: the usings that every C# file begins with
using System; //! leave this line out
using System.Collections.Generic; //! leave this line out
using System.Linq; //! leave this line out
class Player { }
//---- 14.6.3: a using of the own namespace
using Cave;

namespace Cave;

class Bat { }
//---- 14.6.3: one using twice
using Cave;
using Cave; //! there is already a using Cave

namespace Cave;

class Bat { }
//---- 14.8: a struct, a record that is an object and a delegate
struct Cell { public int X; } //! record struct
record Hit(int Power); //! record struct
delegate void Step(int hp); //! delegate
//---- 14.9.1, 14.9.2: a name behind the other name of a namespace
using Lib = TinySystem; //! one name
class Bat { Lib::Random luck = new Lib::Random { Seed = 1 }; } //! in front of it //! in front of it
