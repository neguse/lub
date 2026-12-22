// Chapter 18: the forms that only the file of a library may use.
namespace Sound;

using TinySystem;

enum Wave { Sine = 1, Square = 4, Noise = -1 }

partial class Voice
{
    internal int Id = 0;

    public partial void Play(float volume = 1);

    public partial bool IsPlaying();
}

static partial class Mixer
{
    public static partial Voice Load(string path, Func<string, bool>? isWanted = null);

    public static partial float Volume(float volume);
    public static partial double Volume(double volume);

    [Initial]
    public static int Channels(int pairs) => pairs * 2;
}

[Initial]
internal static class Voices
{
    public static T? FirstOrNone<T>(this List<T> list) where T : struct => list.Count == 0 ? null : list[0];
}

[Initial]
record struct Pitch(float Hertz)
{
    public static readonly Pitch A = new Pitch(440);
    public static readonly Pitch High = A.Raised(1) * 1.5f;

    public static Pitch operator *(Pitch pitch, float by) => new Pitch(pitch.Hertz * by);

    public Pitch Raised(int octaves) => this * Math.Pow(2, octaves);
}

internal static class VoiceThings
{
    public static T? FirstOrNone<T>(this List<T> list) where T : class => list.Count == 0 ? null : list[0];
}
