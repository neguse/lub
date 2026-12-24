// Values made of bytes alone. They may stand at any address, so nothing that holds one may read or write it as a larger number.
namespace Bytes;

record struct Two(byte A, byte B);
record struct Three(byte A, byte B, byte C);
record struct Four(byte R, byte G, byte B, byte A) { public int Sum() => R + G + B + A; }
record struct Eight(Four Left, Four Right);
record struct Odd(byte Head, Four Color, Two Pair, bool IsOn, Eight Rest);
record struct Even(Odd First, Odd Second);
union Mark(byte, Four, Eight, Odd);
class Holder
{
    public byte Head = 1;
    public Four Color = new Four(1, 2, 3, 4);
    public byte Middle = 2;
    public Eight Rest = new Eight(new Four(5, 6, 7, 8), new Four(9, 10, 11, 12));
    public Odd Odd = new Odd(3, new Four(3, 4, 5, 6), new Two(3, 7), false, new Eight(new Four(7, 8, 9, 10), new Four(11, 12, 13, 14)));
    public Four? Maybe = null;
}

static class Program
{
    static byte aByte = 1;
    static Four color = new Four(1, 2, 3, 4);
    static bool isOn = true;
    static Eight eight = new Eight(new Four(5, 6, 7, 8), new Four(9, 10, 11, 12));
    static Odd odd = new Odd(1, new Four(1, 2, 3, 4), new Two(1, 7), false, new Eight(new Four(5, 6, 7, 8), new Four(9, 10, 11, 12)));
    static Even even = new Even(new Odd(2, new Four(2, 3, 4, 5), new Two(2, 7), true, new Eight(new Four(6, 7, 8, 9), new Four(10, 11, 12, 13))), new Odd(3, new Four(3, 4, 5, 6), new Two(3, 7), false, new Eight(new Four(7, 8, 9, 10), new Four(11, 12, 13, 14))));
    static int run = 0;

    static Four Color(int n) => new Four((byte)n, (byte)(n + 1), (byte)(n + 2), (byte)(n + 3));
    static Odd Make(int n) => new Odd((byte)n, Color(n), new Two((byte)n, 7), n % 2 == 0, new Eight(Color(n + 4), Color(n + 8)));
    static Four Second(byte a, Four b, byte c, Four d) => a > c ? b : d;
    static Eight Third(byte a, Eight b, bool c, Eight d) => c ? b : d with { Left = new Four(a, a, a, a) };
    static string Of(Mark mark) => mark switch { byte b => $"{b}", Four f => $"{f}", Eight e => $"{e.Right}", Odd o => $"{o.Rest.Left} {o.Color.G}" };

    static void Parts()
    {
        var one = Make(run);
        var two = new Even(one, one with { Color = Color(50), Rest = one.Rest with { Right = Color(60) } });
        byte a = 3;
        var b = two.Second.Color;
        var c = two.First.Rest;
        var d = two.Second.Rest.Right;
        Console.WriteLine($"{one} {b.Sum()} {c} {d} {a}");
        Console.WriteLine($"{Second(a, b, 2, d)} {Second(1, b, a, d)} {Third(a, c, true, two.Second.Rest)} {Third(a, c, false, two.Second.Rest)}");
        Console.WriteLine($"{two.First == one} {two.Second == one} {b == Color(50)} {d == Color(61)} {two == two with { First = Make(run) }}");
        (byte X, Four Y, byte Z, Eight W) all = (a, d, a, c);
        var (x, y, z, w) = all;
        Console.WriteLine($"{x} {y} {z} {w} {all.Y.Sum()} {all.W.Right.B}");
        Func(n => n == 0 ? b : d, c);
    }

    static void Func(Func<int, Four> pick, Eight rest) => Console.WriteLine($"{pick(0)} {pick(1)} {rest.Left}");

    static void Kept()
    {
        color = Color(run);
        eight = eight with { Left = color };
        odd = odd with { Color = eight.Right, Rest = eight };
        even = even with { Second = odd };
        Console.WriteLine($"{aByte} {color} {isOn} {eight} {odd} {even.Second.Rest.Left} {even.First.Color}");
        var holder = new Holder { Color = color };
        holder.Rest = holder.Rest with { Right = color };
        holder.Odd = holder.Odd with { Rest = holder.Rest };
        holder.Maybe = holder.Maybe is { } there ? there : holder.Odd.Color;
        Console.WriteLine($"{holder.Head} {holder.Color} {holder.Middle} {holder.Rest} {holder.Odd} {holder.Maybe is { } some && some.R == 3}");
    }

    static void Lists()
    {
        List<Four> fours = [Color(1), Color(2), color];
        List<Odd> odds = [Make(1), Make(2), odd];
        List<Even> evens = [even];
        fours.Add(fours[1]);
        fours[0] = odds[2].Color;
        odds.Insert(1, Make(9));
        odds[0] = odds[1] with { Rest = eight, Color = fours[3] };
        evens.Add(evens[0] with { First = odds[0] });
        evens[0] = evens[1];
        Console.WriteLine($"{fours.Select(one => $"{one.Sum()}").Join(" ")} {odds.Select(one => $"{one.Color.Sum()} {one.Rest.Right.A}").Join(", ")}");
        Console.WriteLine($"{evens[0].First.Rest} {evens[1].Second.Color} {odds[0].Rest.Left} {fours.Contains(Color(2))} {odds.Contains(Make(9))}");
        List<Mark> marks = [(byte)3, Color(4), eight, odds[1]];
        marks[0] = marks[3];
        marks.Add((byte)run);
        Console.WriteLine(marks.Select(one => Of(one)).Join(" | "));
        Dictionary<Four, Odd> byColor = [];
        foreach (var one in odds) byColor[one.Color] = one;
        foreach (var (key, value) in byColor.Pairs()) Console.WriteLine($"{key.R} {value.Rest.Right}");
        Mark? mark = null;
        for (var i = 0; i < 3; i++) mark = mark is { } last ? last is Four four ? new Eight(four, four) : (byte)i : Color(i);
        Console.WriteLine(mark is { } at ? Of(at) : "none");
    }

    static void Main()
    {
        run++;
        Parts();
        Kept();
        Lists();
    }
}
