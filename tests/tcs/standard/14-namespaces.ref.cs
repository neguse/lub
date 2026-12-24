//---- 14.2, 14.3, 14.6.3: a file of a library uses what it needs behind its namespace
namespace Sound;
using TinySystem;

static class Voices { public static List<int> Of() => []; }
//---- 14.2: a using in front of the namespace of a library
using TinySystem;
namespace Sound; //! in front of the usings

static class Voices { public static List<int> Of() => []; }
//---- 14.3: a library in a namespace of .NET
namespace System; //! System belongs to .NET

class Cave { }
//---- 14.3: a library in a namespace with a name that the language knows
namespace Enum; //! Enum means a type everywhere

class Cave { }
//---- 14.3: a library in a namespace with the name of a type of another library
namespace Queue; //! there is a type Queue too

class Cave { }
//---- 14.6.3: a library names what it uses, TinySystem too
namespace Sound;

static class Voices { public static List<int> Of() => []; } //! there is no type List
//---- 14.6.3: what a library writes without a using
namespace Sound;

enum Way { Left, Right }
static class Mixer
{
    static int Count(Func<int> number)
    {
        foreach (var way in Enum.GetValues<Way>()) { }
        if (number() > 3) throw new Exception("loud");
        return 3;
    }
}
//---- 14.6.3: a List without the using that it needs
namespace Sound;

static class Mixer { static int Count(List<int> all) => 3; } //! List
//---- 14.6.3: one using twice in a library
namespace Sound;

using TinySystem;
using TinySystem; //! there is already a using TinySystem
