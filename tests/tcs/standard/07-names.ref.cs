//---- 7.5.2, 7.5.5: internal in a library
namespace Sound;

internal class Voice { public int Pitch = 3; }
class Mixer { public Voice Take() => new Voice { }; internal static int Count() => 3; }
//---- 7.5.2: an internal method of an object, which a game would see on .NET
namespace Sound;

class Voice { internal int Pitch() => 3; } //! an internal method is static
//---- 7.5.3: what only the own type sees, in another type of the library
namespace Sound;

class Voice { int pitch = 3; }
static class Mixer { public static int Pitch(Voice voice) => voice.pitch; } //! only Voice itself sees pitch
//---- 7.1.2: a start in a library
namespace Sound;

static class Mixer { static void Main() { } } //! Main
//---- 7.6: methods that differ in the kind of a number
namespace Sound;

static class Pitches { public static int Up(int pitch) => pitch + 1; public static float Up(float pitch) => pitch + 1; }
