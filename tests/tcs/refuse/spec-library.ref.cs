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
//---- a constraint that is not one of the two
namespace Sound;

interface IVoice { void Play(); }
static class Voices { public static T Same<T>(T voice) where T : IVoice => voice; } //! where
//---- a using in front of the namespace of a library
using TinySystem;
namespace Sound; //! in front of the usings

static class Voices { public static List<int> Of() => []; }
//---- a library names what it uses, TinySystem too
namespace Sound;

static class Voices { public static List<int> Of() => []; } //! there is no type List
