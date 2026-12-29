// What the hand does to a value while it pulls at it. No text, mouse or picture is known here: ways are in px of the characters of the code window,
// and what comes out is what stands in the text from then on.
using Lub;

namespace LiderCore;

// A number that is pulled. It has no end, and the same way changes it by the same until the wheel is turned
class Dial
{
    // Which number of its line it is, how it stood there when it was opened, and whether it stays without a point
    public required int Nth;
    public required string First;
    public required double FirstValue;
    public required bool IsWhole;
    // The digit behind the point that a step changes (below 0: before it), and how many times ten finer the wheel has made it
    public required int Digits;
    public int Finer = 0;
    // Where the pull has it, not rounded, and what stands in the text
    public required double Value;
    public required string Text;

    // Tens of thousands
    const int Coarsest = -4;
    // Finer than this only for a number that is written finer
    const int Finest = 4;

    public static Dial Of(LineValues values, int nth)
    {
        var number = values.Numbers[nth];
        return new Dial { Nth = nth, First = number.Text, FirstValue = number.Value, IsWhole = values.IsWhole(nth), Digits = values.DigitsOf(nth), Value = number.Value, Text = number.Text };
    }

    // The number that stood there first
    public string Back()
    {
        Value = FirstValue;
        Text = First;
        return First;
    }

    int FinestDigit() => IsWhole ? 0 : Math.Max(Finest, NumberText.DigitsOf(First));

    // Something else than this has written the number
    public void Take(CodeNumber number)
    {
        Value = number.Value;
        Text = number.Text;
    }

    // The wheel was turned up by so many steps, and each makes a step ten times finer. It goes on from the number that is seen
    public void Roll(int steps)
    {
        Value = NumberText.ValueOf(Shown(Text)) ?? Value;
        var digits = Math.Clamp(Digits + steps, Coarsest, FinestDigit());
        Finer += digits - Digits;
        Digits = digits;
    }

    // Pulled by so many steps
    public string Pull(double steps) => To(Value + steps * NumberText.Unit(Digits), Digits);

    // The arrow of an axis (0: x) was pulled by moved in a picture in which 1 is zoom px long. The wheel makes it longer for the hand, not in the picture
    public string PullArrow(Vec2 moved, int axis, float zoom)
    {
        var px = PxFor1(zoom);
        var along = new SmallPicture(new Vec2(0, 0), px).At(SmallPicture.AxisOf(axis));
        return To(Value + moved.Dot(along) / along.LengthSq(), DigitsAt(px));
    }

    // Turned by the way that the hand went around its ring
    public string PullRing(float around)
    {
        var px = PxFor1(SmallPicture.RingPx);
        return To(Value + around / px, DigitsAt(px));
    }

    float PxFor1(float zoom) => zoom * Math.Pow(10, Finer);

    // The digit that is worth about one px, where 1 is px long
    int DigitsAt(float px)
    {
        var digits = Coarsest;
        while (digits < FinestDigit() && NumberText.Unit(digits) * px > 1.5)
            digits++;
        return digits;
    }

    // The number of so many digits that is nearest to value. The first one is one more of them, whatever digits it has
    string To(double value, int digits)
    {
        Value = value;
        var unit = NumberText.Unit(digits);
        var isFirst = Math.Abs(value - FirstValue) <= Math.Abs(value - Math.Round(value / unit) * unit);
        Text = isFirst ? First : NumberText.Like(First, value, digits);
        return Text;
    }

    // The number of the text as it is shown to the hand: down to the digit that a step changes
    public string Shown(string text) => NumberText.Fixed(NumberText.ValueOf(text) ?? Value, Math.Max(NumberText.DigitsOf(text), Math.Max(0, Digits)));
}

// How the small picture of a vector or a rotation is seen: a little from the left and from above, without perspective, so that x goes to the right, y up and z away.
// Zero is where 0 is in it, and 1 is Zoom px long
record struct SmallPicture(Vec2 Zero, float Zoom)
{
    // The size of a ring, and how long the longest vector is
    public const float RingPx = 64;
    const float TipPx = 54;

    public Vec2 At(Vec3 p) => new Vec2(Zero.X + (p.X * 0.866f - p.Z * 0.5f) * Zoom, Zero.Y - (p.Y * 0.927f + (p.X * 0.5f + p.Z * 0.866f) * 0.375f) * Zoom);

    // How much farther away than 0 the point is
    public static float Away(Vec3 p) => (p.X * 0.5f + p.Z * 0.866f) * 0.927f - p.Y * 0.375f;

    public static Vec3 AxisOf(int axis) => axis switch { 0 => new Vec3(1, 0, 0), 1 => new Vec3(0, 1, 0), _ => new Vec3(0, 0, 1) };

    // The zoom at which something of this length fills the picture, but 1 px is never less than this digit behind the point
    public static float FitFor(float length, int digits) => Math.Min(TipPx / Math.Max(0.0001f, length), (float)Math.Pow(10, digits));
}

// The hand that pulls a ring. It may go straight on and never come to an end, or around like the ring: what is forward turns with it
class RingHand
{
    // The way that turns the ring on (length 1)
    public required Vec2 Way;
    // After about so many px it is the way that the hand goes
    const float FollowPx = 14;

    // How far it went on around the ring with this move
    public float Around(Vec2 moved)
    {
        var on = moved.Dot(Way);
        // Across the way, it goes neither on nor back
        if (Math.Abs(on) > moved.Length() * 0.5f)
            Way = (Way * FollowPx + moved * (on < 0 ? -1 : 1)).Normalize();
        return on;
    }
}

// A quaternion that the rings turn
class Turning
{
    // Its four numbers as they stood there when it was opened, and what they are
    public required string First;
    public required Quat FirstTurn;
    // Not rounded, and of length 1
    public required Quat Now;
    // How far this pull went (radians), and how many times ten finer the wheel has made it
    public float Turned = 0;
    public int Finer = 0;
    // With fewer digits its length would not be 1
    const int Digits = 4;
    // Finer than its digits nothing changes, and coarser it only jumps
    const int MostFiner = 2;

    public static Turning Of(string text, Quat turn) => new Turning { First = text, FirstTurn = turn, Now = turn.Normalize() };

    // These are the numbers in the text now. If something else than this has written them, it goes on from there
    public void Take(string text, Quat turn)
    {
        if (text != Text())
            Now = turn.Normalize();
    }

    // The numbers that stood there first
    public string Back()
    {
        Now = FirstTurn.Normalize();
        return First;
    }

    public void Roll(int steps)
    {
        Finer = Math.Clamp(Finer + steps, -MostFiner, MostFiner);
    }

    // Turned around an axis of the picture (0: x) by the way that the hand went around its ring
    public string Pull(int axis, float around)
    {
        var radians = around / (SmallPicture.RingPx * Math.Pow(10, Finer));
        Turned += radians;
        Now = (Quat.FromAxisAngle(SmallPicture.AxisOf(axis), radians) * Now).Normalize();
        return Text();
    }

    // The numbers the way they stood there first
    public string Text() => NumberText.Filled(First, [Now.X, Now.Y, Now.Z, Now.W], Digits);
}

// A color that is picked. Its marks stay where they are when its numbers are rounded: a gray keeps the hue that it was given, and black its richness too
class Shades
{
    // Its numbers as they stood there when it was opened, and the color
    public required string First;
    public required Color FirstColor;
    public required Color Now;
    // From 0 to 1
    public float Hue = 0;
    public float Rich = 0;
    public float Bright = 0;
    // What the brightest part is at the upper edge of the square: 1, or more for something that shines
    public float Gain = 1;

    public static Shades Of(string text, Color color)
    {
        var shades = new Shades { First = text, FirstColor = color, Now = color };
        shades.Read(color);
        return shades;
    }

    // These are the numbers in the text now. If something else than this has written them, the marks go there
    public void Take(string text, Color color)
    {
        if (text != Text())
            Read(color);
    }

    void Read(Color color)
    {
        Now = color;
        var most = Math.Max(color.R, Math.Max(color.G, color.B));
        var spread = most - Math.Min(color.R, Math.Min(color.G, color.B));
        Gain = Math.Max(1, most);
        Bright = Math.Max(0, most / Gain);
        if (most > 0)
            Rich = Math.Min(1, spread / most);
        if (spread <= 0)
            return;
        var hue = most == color.R ? (color.G - color.B) / spread : most == color.G ? 2 + (color.B - color.R) / spread : 4 + (color.R - color.G) / spread;
        Hue = (hue < 0 ? hue + 6 : hue) / 6;
    }

    // The color that stood there first
    public string Back()
    {
        Read(FirstColor);
        return First;
    }

    // A point of the square was picked, from 0 to 1 to the right and down: to the right it is richer, and up brighter
    public string PickShade(float right, float down)
    {
        Rich = right;
        Bright = 1 - down;
        return Mix();
    }

    // So far down the band of the hues
    public string PickHue(float down)
    {
        // The last one is the first again
        Hue = Math.Min(0.999f, down);
        return Mix();
    }

    // So far down the band that goes out
    public string PickAlpha(float down)
    {
        Now = Now with { A = 1 - down };
        return Text();
    }

    string Mix()
    {
        Now = Mixed(Hue, Rich, Bright * Gain) with { A = Now.A };
        return Text();
    }

    // The numbers of the color the way they stood there first
    public string Text()
    {
        if (NumberText.IsHexColor(First))
            return NumberText.Hex(First, Now);
        var digits = 2;
        foreach (var number in LineValues.Of(First, LineState.Code).Numbers)
            digits = Math.Max(digits, Math.Min(3, NumberText.DigitsOf(number.Text)));
        return NumberText.Filled(First, [Now.R, Now.G, Now.B, Now.A], digits);
    }

    public static Color Mixed(float hue, float rich, float bright)
    {
        var h = (hue - Math.Floor(hue)) * 6;
        var low = bright * (1 - rich);
        var rise = bright * (1 - rich * (1 - (h - Math.Floor(h))));
        var fall = bright * (1 - rich * (h - Math.Floor(h)));
        return (int)h switch
        {
            0 => new Color(bright, rise, low),
            1 => new Color(fall, bright, low),
            2 => new Color(low, bright, rise),
            3 => new Color(low, fall, bright),
            4 => new Color(rise, low, bright),
            _ => new Color(bright, low, fall),
        };
    }
}
