//---- 14.2, 14.3, 14.6.3: a file of a library uses what it needs behind its namespace
namespace Sound;
using TinySystem;

static class Voices { public static List<int> Of() => []; }
//---- 14.2: a using in front of the namespace of a library
using TinySystem;
namespace Sound; //! in front of the usings

static class Voices { public static List<int> Of() => []; }
//---- 14.6.3: a library names what it uses, TinySystem too
namespace Sound;

static class Voices { public static List<int> Of() => []; } //! there is no type List
