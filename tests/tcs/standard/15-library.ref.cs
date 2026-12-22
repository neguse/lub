//---- 15.2.2.1, 15.3.6, 16.2.2, 19.2.2, 20.3: what only the library sees
namespace Sound;

internal static class Mixer { internal static int count = 0; }
internal class Voice { internal int Number = 0; }
internal record struct Pitch(float Hertz);
internal interface IPlayed { void Play(); }
internal enum Channel { Left, Right }
//---- 15.2.5: a T that is a value, and one that is an object
namespace Sound;

class Values<T> where T : struct { public T? First = null; }
class Things<T> where T : class { public T? First = null; }
//---- 15.2.5: constraints that a library does not have either
namespace Sound;

class Pool<T> where T : new() { public required T First; } //! struct or class
class Keys<T> where T : notnull { public required T First; } //! struct or class
//---- 15.2.7, 15.6.8, 15.6.9.1, 15.6.9.3, 16.2.4: what is written in C
namespace Sound;

partial class Voice { public partial void Play(float volume = 1); }
partial record struct Pitch(float Hertz) { public partial int Key(); }
static partial class Mixer { internal static partial int Count(); }
//---- 15.2.7: a type of a library in two parts
namespace Sound;

partial class Voice { public int Number = 0; }
partial class Voice { public int Volume = 1; } //! there is already a type Voice
//---- 15.3.7: a type that only the library sees in a public member
namespace Sound;

internal class Handle { }
class Voice { public Handle? At = null; }
//---- 15.6.9.2: a partial method that C# leaves out when nobody writes it
namespace Sound;

partial class Voice { partial void Changed(); } //! public or internal
//---- 15.6.9.3: a partial method and its body
namespace Sound;

partial class Voice
{
    public partial int Volume();
    public partial int Volume() => 3; //! has its body in C
}
