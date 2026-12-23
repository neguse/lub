//---- 15.2.2.1, 15.3.6, 16.2.2, 19.2.2, 20.3: what only the library sees
namespace Sound;

internal static class Mixer { internal static int count = 0; }
internal class Voice { internal int Number = 0; }
internal record struct Pitch(float Hertz);
internal interface IPlayed { void Play(); }
internal enum Channel { Left, Right }
//---- 15.2.5: constraints that a library does not have either
namespace Sound;

static class Voices
{
    static T Fresh<T>(T voice) where T : new() => voice; //! struct or class
    static T Known<T>(T voice) where T : notnull => voice; //! struct or class
}
//---- 15.2.5: a constraint of a type
namespace Sound;

class Values<T> where T : struct { public required T First; } //! behind a method
record struct Pair<T>(T One) where T : class; //! behind a method
interface ISource<T> where T : class { T Next(); } //! behind a method
//---- 15.2.7, 15.6.8, 15.6.9.1, 15.6.9.3, 16.2.4: what is written in C
namespace Sound;

partial class Voice { public partial void Play(float volume = 1); }
partial record struct Pitch(float Hertz) { public partial int Key(); }
static partial class Mixer { internal static partial int Count(); }
//---- 15.2.7: a type of a library in two parts
namespace Sound;

partial class Voice { public int Number = 0; }
partial class Voice { public int Volume = 1; } //! there is already a type Voice
//---- 15.2.7: a static class of a library in parts
namespace Sound;

static partial class Mixer { static int Volume() => 3; }
static partial class Mixer { public static int Twice() => Volume() * 2; }
//---- 15.2.7: a static class of a library in parts, of which one does not say so
namespace Sound;

static partial class Mixer { static int Volume() => 3; }
static class Mixer { public static int Twice() => 2; } //! there is already a type Mixer
//---- 15.2.7, 7.5.2: a static class of a library in parts, of which one is internal
namespace Sound;

static partial class Mixer { static int Volume() => 3; }
internal static partial class Mixer { public static int Twice() => 2; } //! one part of Mixer is internal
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
//---- 15.6.10, 12.6.4.1: methods for two kinds of numbers that belong to no object
namespace Sound;

using TinySystem;

static class Mixer
{
    public static int Mix(int one, int other = 1) => one + other;
    public static float Mix(float one, float other = 1) => one + other;
    public static int Count(this List<float> all, Func<float, int> number) => 1;
    public static int Count(this List<float> all, Func<float, long> number) => 2;
    static float Use(List<float> all) => Mix(1) + Mix(1.5f) + Mix(1, 2f) + all.Count(one => 1) + all.Count(one => 1L);
}
//---- 15.6.10, 12.6.4.1: methods that differ in more than one kind of number
namespace Sound;

using TinySystem;

static class Mixer
{
    public static int Two(int one, long other) => 1;
    public static int Two(long one, int other) => 2; //! there is already a Two in Mixer
    public static int Name(int one) => 1;
    public static int Name(long other) => 2; //! there is already a Name in Mixer
    public static int Default(int one, int other = 1) => 1;
    public static int Default(long one, long other) => 2; //! there is already a Default in Mixer
    public static int Missing(int? one) => 1;
    public static int Missing(long? one) => 2; //! there is already a Missing in Mixer
    public static int Items(List<int> all) => 1;
    public static int Items(List<float> all) => 2; //! there is already an Items in Mixer
}
