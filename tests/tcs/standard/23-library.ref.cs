//---- 23.1, 23.3: methods and types that initial values can use
namespace Sound;

[Initial] record struct Pitch(float Hertz) { public Pitch Up() => new Pitch(Hertz * 2); }
[Initial] static class Pitches { public static Pitch Low() => new Pitch(110); }
class Voice { [Initial] public static int Most() => 32; }
record struct Volume(float Part) { [Initial] public static Volume operator *(Volume a, float b) => new Volume(a.Part * b); }
//---- 23.3: an attribute that tcs does not know
namespace Sound;

partial class Voice { [Native("voice_play")] public partial void Play(); } //! Native
//---- 23.3: [Initial] in front of a field and of an enum
namespace Sound;

class Voice { [Initial] int number = 1; } //! the only attribute is [Initial]
[Initial] enum Channel { Left, Right } //! the only attribute is [Initial]
//---- 23.3: [Initial] in front of a static class
namespace Sound;

[Initial] static class Mixer { public static int Mix(int one) => one; }
static class Voices { static int loud = Mixer.Mix(3); }
