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
