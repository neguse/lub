//---- 12.6.4.1, 12.6.4.7: a library has one method for each kind of number
namespace Sound;

static class Volumes
{
    public static int Half(int volume) => volume / 2;
    public static float Half(float volume) => volume / 2;
}
//---- 12.6.4.1, 12.6.4.5, 15.3.1: two methods that differ in more than the kind of a number
namespace Sound;

static partial class Mixer
{
    public static partial void Play(string name);
    public static partial void Play(int number); //! Play
}
