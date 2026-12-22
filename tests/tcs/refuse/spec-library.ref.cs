//---- an attribute that tcs does not know
namespace Sound;

partial class Voice { [Native("voice_play")] public partial void Play(); } //! Native
//---- two methods that differ in more than the kind of a number
namespace Sound;

static partial class Mixer
{
    public static partial void Play(string name);
    public static partial void Play(int number); //! Play
}
//---- an internal type in a public method
namespace Sound;

internal partial class Voice { }
static partial class Mixer { public static partial Voice Load(string path); } //! Voice
//---- a constraint that is not one of the two
namespace Sound;

interface IVoice { void Play(); }
static class Voices { public static T Same<T>(T voice) where T : IVoice => voice; } //! where
