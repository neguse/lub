// What the hand does to a value that it pulls, without the text, the mouse and the pictures.
//   - On a scale the same way of the hand always changes the number by the same, however far it goes
//   - The wheel changes no number. The next pull goes on from the one that is seen, and writes it to the new digit
//   - Where the number comes back to the one that stood there first, it is written as it stood there
//   - An int is never pulled in less than ones
//   - Around a ring the hand may go straight on or around with it: the ring turns by the way it went
//   - An arrow changes its number by one last digit for about one px of the picture
//   - The hue of a gray and the saturation of black stay where they were
using Lub;
using LiderCore;

class TestPull : IGame
{
    bool ran = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (ran)
            return;
        ran = true;
        Pulls();
        Rolls();
        Arrows();
        Rings();
        Colors();
        Test.Pass();
    }

    static Dial On(string line, int nth = 0) => Dial.Of(LineValues.Of(line, LineState.Code), nth);

    static void Is(string got, string want, string what) => Test.Check(got == want, $"{what} is {got}, want {want}");

    static void Pulls()
    {
        var dial = On("x = 0.46f;");
        Is(dial.Pull(5), "0.51f", "0.46f after 5 steps");
        Is(dial.Pull(5), "0.56f", "0.46f after 5 steps more");
        Is(dial.Pull(4), "0.60f", "0.46f after 14 steps");
        Is(dial.Pull(100000), "1000.60f", "0.46f after a long way");
        Is(dial.Pull(-100014), "0.46f", "0.46f and back");
        Is(dial.Pull(-46), "0.00f", "0.46f down to 0");
        Is(dial.Pull(-0.3), "0.00f", "a little below 0");
        Is(dial.Pull(-0.3), "-0.01f", "0.6 steps below 0");
        Is(dial.Shown("-0.01f"), "-0.01", "the number in the box");

        // Ten times a tenth of a step
        dial = On("x = 0.46f;");
        for (var i = 0; i < 9; i++)
            _ = dial.Pull(0.1);
        Is(dial.Pull(0.1), "0.47f", "0.46f after ten tenths of a step");

        // What stood there first is one more of the numbers, whatever digits it has
        dial = On("x = 0.461f;");
        dial.Roll(-1);
        Is(dial.Pull(1), "0.47f", "0.461f after a step of 0.01");
        Is(dial.Pull(-1), "0.461f", "0.461f and back");

        var whole = On("const int Cells = 40;");
        Is(whole.Pull(1.4), "41", "an int after 1.4 steps");
        whole.Roll(3);
        Is(whole.Pull(-3.4), "38", "an int after the wheel");
        whole.Roll(-1);
        Is(whole.Pull(1), "50", "an int in tens");
        Is(On("const float Wide = 0;").Pull(3), "0.3f", "a 0 without a point");
        Is(On("const float Wide = 0;").Pull(10), "1", "a 0 that came to 1");
        // Finer than four digits only if it is written so
        dial = On("x = 0.00025f;");
        dial.Roll(9);
        Is(dial.Pull(1), "0.00026f", "0.00025f after a step");
        dial = On("x = 0.5f;");
        dial.Roll(9);
        Is(dial.Pull(1), "0.5001f", "0.5f in its finest steps");
        dial = On("x = 5;");
        dial.Roll(-9);
        Is(dial.Pull(1), "10000", "5 in its coarsest steps");
    }

    static void Rolls()
    {
        var dial = On("x = 0.46f;");
        _ = dial.Pull(5.4);
        dial.Roll(1);
        Is(dial.Shown("0.51f"), "0.510", "the number in the box after the wheel");
        Is(dial.Pull(1), "0.511f", "the first step after the wheel");
        dial.Roll(-3);
        Is(dial.Pull(1), "2f", "the first step after the wheel went back");
    }

    static void Arrows()
    {
        // 100 px for 1: a px is 0.01
        var one = SmallPicture.AxisOf(0);
        var dial = On("x = new Vec3(0, 0.10f, 0);", 1);
        var along = new SmallPicture(new Vec2(0, 0), 100).At(one);
        Is(dial.PullArrow(along, 0, 100), "1.10f", "0.10f along the arrow");
        dial = On("x = new Vec3(0, 0.10f, 0);", 1);
        // Across the arrow nothing goes on
        Is(dial.PullArrow(new Vec2(-along.Y, along.X), 0, 100), "0.10f", "0.10f across the arrow");
        List<string> twice = [];
        for (var i = 0; i < 2; i++)
        {
            var before = dial.Value;
            for (var k = 0; k < 40; k++)
                _ = dial.PullArrow(new Vec2(1, 0), 0, 100);
            twice.Add($"{dial.Value - before:F6}");
        }
        Test.Check(twice[0] == twice[1] && twice[0] != "0.000000", $"the same way changed it by {twice[0]} and by {twice[1]}");
        // Ten times finer
        dial = On("x = new Vec3(0, 0.10f, 0);", 1);
        dial.Roll(1);
        Is(dial.PullArrow(along, 0, 100), "0.200f", "0.10f along the arrow after the wheel");
        var up = new SmallPicture(new Vec2(50, 60), 10).At(new Vec3(0, 1, 0));
        Test.Check(up.X == 50 && up.Y < 60, "y does not go up in the picture");
        Test.Check(new SmallPicture(new Vec2(0, 0), 10).At(new Vec3(1, 0, 0)).X > 0 && SmallPicture.Away(new Vec3(0, 0, 1)) > 0, "x does not go to the right, or z not away");
    }

    static void Rings()
    {
        // Straight on for 3000 px: a radian is as long as the ring is wide
        var hand = new RingHand { Way = new Vec2(0, 1) };
        var turned = 0.0f;
        for (var i = 0; i < 300; i++)
            turned += hand.Around(new Vec2(0, 10));
        Test.Near(turned, 3000, "straight on", 0.5f);
        // Three times around a circle of the size of the ring, and back
        hand = new RingHand { Way = new Vec2(0, 1) };
        turned = 0;
        var steps = 200;
        var at = new Vec2(SmallPicture.RingPx, 0);
        for (var i = 1; i <= 3 * steps; i++)
        {
            var angle = i * 2 * Math.PI / steps;
            var next = new Vec2(Math.Cos(angle), Math.Sin(angle)) * SmallPicture.RingPx;
            turned += hand.Around(next - at);
            at = next;
        }
        Test.Near(turned / SmallPicture.RingPx, 6 * Math.PI, "three times around", 1);
        for (var i = 3 * steps - 1; i >= 0; i--)
        {
            var angle = i * 2 * Math.PI / steps;
            var next = new Vec2(Math.Cos(angle), Math.Sin(angle)) * SmallPicture.RingPx;
            turned += hand.Around(next - at);
            at = next;
        }
        Test.Near(turned / SmallPicture.RingPx, 0, "around and back", 0.6f);

        var line = LineValues.Of("x = new Quat(0, 0, 0, 1);", LineState.Code);
        var turn = Turning.Of("0, 0, 0, 1", line.QuaternionAt(0));
        Is(turn.Pull(1, Around(Math.PI / 2)), "0, 0.7071f, 0, 0.7071f", "a quarter around y");
        Is(turn.Pull(1, Around(-Math.PI / 2)), "0, 0, 0, 1", "a quarter around y and back");
        // Around the axes of the picture, not those of what is turned
        _ = turn.Pull(1, Around(Math.PI / 2));
        Is(turn.Pull(0, Around(Math.PI)), "0.7071f, 0, 0.7071f, 0", "a half around x after a quarter around y");
        for (var i = 0; i < 5000; i++)
            _ = turn.Pull(2, Around(0.01f));
        Test.Near(turn.Now.X * turn.Now.X + turn.Now.Y * turn.Now.Y + turn.Now.Z * turn.Now.Z + turn.Now.W * turn.Now.W, 1, "the length after many turns");
        Is(turn.Back(), "0, 0, 0, 1", "back again");
        turn.Roll(1);
        turn.Turned = 0;
        _ = turn.Pull(1, Around(1));
        Test.Near(turn.Turned, 0.1f, "a radian of the hand after the wheel went up");
        // Rounded they are not quite of length 1, but nobody else wrote them
        var before = turn.Now;
        turn.Take(turn.Text(), LineValues.Of(turn.Text(), LineState.Code).QuaternionAt(0));
        Test.Check(turn.Now == before, "its own numbers moved it");
        turn.Take("0, 2, 0, 0", new Quat(0, 2, 0, 0));
        Is(turn.Text(), "0, 1, 0, 0", "written by somebody else");
    }

    // Px of the hand for so many radians
    static float Around(float radians) => radians * SmallPicture.RingPx;

    static void Colors()
    {
        var shades = Shades.Of("0.90f, 0.4f, 0.2f", new Color(0.9f, 0.4f, 0.2f));
        Is(shades.Text(), "0.90f, 0.4f, 0.2f", "a color that was not changed");
        Is(shades.PickShade(0, 0), "1, 1, 1", "the upper left corner");
        Is(shades.PickShade(1, 0), "1, 0.29f, 0", "the upper right corner has the hue of before");
        Is(shades.PickShade(0.5f, 1), "0, 0, 0", "the lower edge");
        Is(shades.PickHue(1.0f / 3), "0, 0, 0", "another hue of black");
        Is(shades.PickShade(1, 0), "0, 1, 0", "the hue that black was given");
        shades = Shades.Of("1, 0, 0, 0.5f", new Color(1, 0, 0, 0.5f));
        Is(shades.PickAlpha(0.25f), "1, 0, 0, 0.75f", "a quarter down the band of alpha");
        Is(shades.PickHue(1), "1, 0, 0.01f, 0.75f", "the lower end of the hues");
        shades = Shades.Of("0xffffff", new Color(1, 1, 1));
        Is(shades.PickShade(1, 0), "0xff0000", "a hex color");
        // Something that shines goes up to where it shone
        shades = Shades.Of("4, 2, 0", new Color(4, 2, 0));
        Is(shades.PickShade(0, 0), "4, 4, 4", "the brightest gray of a light");
        Is(shades.PickShade(1, 0.5f), "2, 1, 0", "half of a light");
        var gray = Shades.Of("0.5f, 0.5f, 0.5f", new Color(0.5f, 0.5f, 0.5f));
        Is(gray.PickHue(0.5f), "0.5f, 0.5f, 0.5f", "another hue of a gray");
        Is(gray.PickShade(1, 0.5f), "0, 0.5f, 0.5f", "the hue that the gray was given");
        // Written by somebody else
        gray.Take("1, 0, 0", new Color(1, 0, 0));
        Test.Check(gray.Hue == 0 && gray.Rich == 1 && gray.Bright == 1, "the marks do not follow the text");
    }
}
