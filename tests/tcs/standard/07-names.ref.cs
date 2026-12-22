//---- 7.5.2, 7.5.5: internal in a library
namespace Sound;

internal class Voice { public int Pitch = 3; }
class Mixer { public Voice Take() => new Voice { }; internal static int Count() => 3; }
//---- 7.6: methods that differ in the kind of a number
namespace Sound;

static class Pitches { public static int Up(int pitch) => pitch + 1; public static float Up(float pitch) => pitch + 1; }
