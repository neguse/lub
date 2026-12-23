//---- 8.2.8, 8.9.3: a function that a method of a library may get
namespace Sound;

static class Voices
{
    static int Run(Func<int> step) => step();
    static int Of(Func<int>? step = null) => step is { } it ? it() + Run(it) : 1;
    static bool IsThere(Func<int>? step) => step != null;
    static int OfThat(Func<int>? step) => Of(step) + Of(() => 3) + Of();
}
//---- 8.4.5: the two constraints of a library
namespace Sound;

static class Voices
{
    public static T? Value<T>(T voice) where T : struct => voice;
    public static T? Thing<T>(T voice) where T : class => voice;
}
//---- 8.4.5, 15.2.5: a constraint that is not one of the two
namespace Sound;

interface IVoice { void Play(); }
static class Voices { public static T Same<T>(T voice) where T : IVoice => voice; } //! where
//---- 8.4.5, 15.2.5: what fits the two constraints
namespace Sound;

using TinySystem;

record struct Pitch(int Key);
enum Side { Left, Right }
union Tone(int, string);
interface IPlayed { void Play(); }
class Voice : IPlayed { public void Play() { } }
static class FirstValue { public static T? First<T>(this List<T> all) where T : struct => all.Count > 0 ? all[0] : null; }
static class FirstThing { public static T? First<T>(this List<T> all) where T : class => all.Count > 0 ? all[0] : null; }
static class Uses
{
    static T Value<T>(T one) where T : struct => one;
    static T Thing<T>(T one) where T : class => one;
    static T SameValue<T>(T one) where T : struct => Value(one);
    static T SameThing<T>(T one) where T : class => Thing(one);
    static (int Low, int High) Pair() => Value<(int Low, int High)>((1, 6));
    static bool Values(List<int> a, List<bool> b, List<Side> c, List<Pitch> d, List<Tone> e) =>
        a.First() == null || b.First() == null || c.First() == null || d.First() == null || e.First() == null;
    static bool Things(List<string> a, List<Voice> b, List<IPlayed> c, List<List<int>> d) =>
        a.First() == null || b.First() == null || c.First() == null || d.First() == null;
}
//---- 8.4.5, 15.2.5: what does not fit the two constraints
namespace Sound;

static class Uses
{
    static T Value<T>(T one) where T : struct => one;
    static T Thing<T>(T one) where T : class => one;
    static string Text(string text) => Value(text); //! Value is not for string
    static int Number(int number) => Thing(number); //! Thing is not for int
    static int? Missing(int? number) => Value<int?>(number); //! Value is not for int?
    static T Free<T>(T one) => Value(one); //! Value is not for T
    static T Loose<T>(T one) => Thing(one); //! Thing is not for T
}
