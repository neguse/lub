//---- 12.6.4.1, 12.6.4.7: a library has one method for each kind of number
namespace Sound;

static class Volumes
{
    public static int Half(int volume) => volume / 2;
    public static float Half(float volume) => volume / 2;
}
//---- 12.6.4.3, 12.6.4.5, 12.6.4.7: the narrowest kind of number that takes the arguments
namespace Sound;

using TinySystem;

static class Volumes
{
    static int Most(int a, int b) => a;
    static int Most(long a, int b) => b;
    static int Most(long a, long b) => 3;
    static int Least(int a, int b) => 1;
    static int Least(long a, long b) => 2;
    static int Least(float a, float b) => 3;
    static int Least(double a, double b) => 4;
    static int Total<T>(List<T> all, Func<T, int> of, int start = 0) => 1;
    static int Total<T>(List<T> all, Func<T, double> of, double start = 0) => 2;
    static int Show(byte a, int b, long c, float d) =>
        Most(1, 1) + Most('a', a) + Most(a, b) + Most(c, b) + Most(b, c) + Most(1L, 'a') + Most(b: 1L, a: 2)
        + Least(1, a) + Least(b, c) + Least(d, a) + Least(c, d) + Least(1.0, b) + Least(b: 1L, a: 'a');
    static int Sum(List<byte> all) =>
        Total(all, x => x) + Total(all, x => 'a') + Total(all, x => 1.5f) + Total(all, x => x > 3 ? 1 : 2L) + Total(all, x => 1, 1.5f) + Total(all, x => 1, 'a');
}
//---- 12.6.4.5: neither of two methods is better for every argument
namespace Sound;

static class Volumes
{
    static int Most(int a, long b) => 1;
    static int Most(long a, int b) => 2; //! Most
}
//---- 12.6.4.5: an int that fits into a byte is an int all the same
namespace Sound;

static class Volumes
{
    static int Half(byte volume) => 1;
    static int Half(int volume) => 2; //! Half
}
//---- 12.6.4.1: no kind of number changes in front of the point of an extension
namespace Sound;

static class Volumes
{
    static int Half(this int volume, int by) => 1;
    static int Half(this float volume, float by) => 2; //! Half
}
//---- 12.6.4.1, 12.6.4.5, 15.3.1: two methods that differ in more than the kind of a number
namespace Sound;

static partial class Mixer
{
    public static partial void Play(string name);
    public static partial void Play(int number); //! Play
}
