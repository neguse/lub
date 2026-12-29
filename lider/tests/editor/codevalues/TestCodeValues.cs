// What of a line of source can be pulled with the mouse (LineValues), and how a new value is written into it (NumberText).
//   - Numbers are found with their sign, but not in comments and strings, and not when writing them back would give another text (1e3f, 1_000, 10L, .5f, hex)
//   - A number belongs to a color, a vector, a quaternion or the angle of a rotation only if that is made of nothing but numbers
//   - The first step of a number is its last digit. Without a point it goes by the type, the size and the numbers beside it
//   - What a line gives to a field is known down to the parts of a vector and a color
//   - A value is written the way it stood there: with or without f, with a point only where one is needed, and never as `--`
using Lub;
using LiderCore;

class TestCodeValues : IGame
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
        Finds();
        Parts();
        Colors();
        Axes();
        Steps();
        Names();
        Gives();
        Writes();
        Test.Pass();
    }

    static LineValues Read(string line, LineState before = LineState.Code) => LineValues.Of(line, before);

    static void Numbers(string line, string want, LineState before = LineState.Code)
    {
        var got = Read(line, before).Numbers.Select(number => number.Text).Join(" ");
        Test.Check(got == want, $"the numbers of '{line}' are '{got}', want '{want}'");
    }

    static void Finds()
    {
        Numbers("    const int Cells = 40;", "40");
        Numbers("float a = -0.46f + b - 2f * (-3.50f);", "-0.46f 2f -3.50f");
        Numbers("return -1;", "-1");
        Numbers("case -1: x = y -2;", "-1 2");
        Numbers("if (x is -1 or -2 || y == -3)", "-1 -2 -3");
        Numbers("a[i -1] + f(2)-3 + b[0]-4", "1 2 3 0 4");
        Numbers("x = 0.5; // 0.25f", "0.5");
        Numbers("Say(\"1 2\", $\"{3}\", '4', 5);", "5");
        Numbers("1 /* 2 */ + 3", "1 3");
        Numbers("2 */ + 3", "3", LineState.Comment);
        Numbers("2 \"\"\" + 3", "3", LineState.RawText);
        Numbers("1e3f 1_000 10L 0xFFAA00 0b101 .5f 3u 2d 1.5.X 007 00.5f 1.0 v2 v.X3 123456789", "1.0 123456789");
        Numbers("parts[1..5]", "1 5");
        var number = Read("var x = a - -0.5f;").Numbers[0];
        Test.Check(number.Start == 12 && number.End == 17 && number.Value == -0.5, $"-0.5f is from {number.Start} to {number.End} and worth {number.Value}");
        Test.Check(Read("x = 123456791;").Numbers[0].Value == 123456791.0, "a number of nine digits is not kept");
    }

    // The part that number nth of the line belongs to, as its kind, its text and the text of its numbers
    static void Part(string line, int nth, ValueKind kind, string text, string numbers)
    {
        var part = Read(line).PartOf(nth);
        var got = line.Slice(part.Start, part.End - part.Start);
        var stands = line.Slice(part.From, part.To - part.From);
        Test.Check(part.Kind == kind && got == text && stands == numbers, $"number {nth} of '{line}' is in the {part.Kind} '{got}' with '{stands}', want the {kind} '{text}' with '{numbers}'");
    }

    static void Parts()
    {
        Part("Speed = 0.5f;", 0, ValueKind.Number, "0.5f", "0.5f");
        Part("At = new Vec3(0, -0.10f, 2);", 1, ValueKind.Vector, "new Vec3(0, -0.10f, 2)", "0, -0.10f, 2");
        Part("Turn = new Quat(0, 0.3827f, 0, 0.9239f);", 3, ValueKind.Quaternion, "new Quat(0, 0.3827f, 0, 0.9239f)", "0, 0.3827f, 0, 0.9239f");
        Part("Box(new Vec3(1, 2, 3), 0.5f)", 3, ValueKind.Number, "0.5f", "0.5f");
        // Something is worked out in it, or it is no vector of three numbers
        Part("At = new Vec3(0, -Ceiling - 2.5f, 0);", 0, ValueKind.Number, "0", "0");
        Part("At = new Vec3(0, -Ceiling - 2.5f, 0);", 1, ValueKind.Number, "2.5f", "2.5f");
        Part("At = new Vec3(1e3f, 0, 0);", 0, ValueKind.Number, "0", "0");
        Part("At = Vec3(1, 2, 3);", 0, ValueKind.Number, "1", "1");
        Part("At = new Vec2(1, 2);", 0, ValueKind.Number, "1", "1");
        Part("Turn = new Quat(0, 0, a, 1);", 0, ValueKind.Number, "0", "0");
        Part("At = new Vec3(1, 2,", 0, ValueKind.Number, "1", "1");
    }

    static void Inks(string line, string want)
    {
        var values = Read(line);
        var got = values.Colors.Select(part => $"{line.Slice(part.Start, part.End - part.Start)} [{line.Slice(part.From, part.To - part.From)}]").Join(" ");
        Test.Check(got == want, $"the colors of '{line}' are '{got}', want '{want}'");
    }

    static void Colors()
    {
        Inks("Ink = new Color(0.9f, 0.4f, 0.2f);", "new Color(0.9f, 0.4f, 0.2f) [0.9f, 0.4f, 0.2f]");
        Inks("Draw(new Color(1, 0, 0, 0.5f), Color.Hex(0xEFb68A));", "new Color(1, 0, 0, 0.5f) [1, 0, 0, 0.5f] Color.Hex(0xEFb68A) [0xEFb68A]");
        Inks("Color.Hex(0xEFB68A, 0.5f)", "Color.Hex(0xEFB68A, 0.5f) [0xEFB68A]");
        Inks("Hex(0xEFB68A) + 0xEFB68A + Color.Hex(0xFFF) + Color.Hex(rgb) + new Color(r, 0, 0) + new Color(1, 2)", "");
        Inks("// new Color(1, 0, 0)", "");
        var values = Read("new Color(1, 0, 0, 0.5f); Color.Hex(0xFF8000);");
        Test.Check(values.ColorOf(values.Colors[0]) == new Color(1, 0, 0, 0.5f), "the parts of a color are read wrong");
        Test.Check(values.ColorOf(values.Colors[1]) == Color.Hex(0xFF8000), "a hex color is read wrong");
        // The numbers of a color can be pulled one by one, but not a 0xRRGGBB
        Part("new Color(1, 0, 0);", 1, ValueKind.Number, "0", "0");
    }

    static void Axis(string line, int nth, Vec3? want)
    {
        var got = Read(line).AxisOf(nth);
        Test.Check(got == want, $"number {nth} of '{line}' turns around {(got is { } axis ? $"{axis}" : "nothing")}");
        Test.Check((Read(line).PartOf(nth).Kind == ValueKind.Angle) == (want != null), $"number {nth} of '{line}' is a {Read(line).PartOf(nth).Kind}");
    }

    static void Axes()
    {
        Axis("shape.Rotate(new Vec3(0, 0, 1), 0.5f)", 3, new Vec3(0, 0, 1));
        Axis("shape.Rotate(new Vec3(0, 0, 1), 0.5f)", 2, null);
        Axis("shape.Rotate(new Vec3(1, 0, 0.35f).Normalize(), 1).Move(new Vec3(1, 0, 0))", 3, new Vec3(1, 0, 0.35f));
        Axis("Quat.FromAxisAngle(Vec3.Up, -0.5f)", 0, new Vec3(0, 1, 0));
        Axis("Quat.FromAxisAngle(axis, 0.5f)", 0, null);
        Axis("Quat.FromAxisAngle(Vec3.Up, t * 0.5f)", 0, null);
        Axis("Quat.FromAxisAngle(Vec3.Up, 0.5f * t)", 0, null);
        Axis("Turned(new Vec3(0, 0, 1), 0.5f)", 3, null);
    }

    static void Step(string line, int nth, int want, bool isWhole = false)
    {
        var values = Read(line);
        Test.Check(values.DigitsOf(nth) == want && values.IsWhole(nth) == isWhole, $"number {nth} of '{line}' begins with digit {values.DigitsOf(nth)}, want {want}{(values.IsWhole(nth) ? " as an int" : "")}");
    }

    static void Steps()
    {
        Step("x = 0.46f;", 0, 2);
        Step("x = 0.00025f;", 0, 5);
        Step("const int Cells = 40;", 0, 0, true);
        Step("var n = (int)(x * 40);", 0, 0);
        Step("const float Wide = 40;", 0, 0);
        Step("const float Wide = 4;", 0, 1);
        Step("const float Wide = 1;", 0, 2);
        Step("const float Wide = 0;", 0, 1);
        // Beside the others in the same parentheses
        Step("At = new Vec3(0, 0.10f, 0);", 0, 2);
        Step("At = new Vec3(0, 40, 0);", 0, 0);
        Step("At = new Vec3(0, 4, 0);", 2, 1);
        Step("At = new Vec3(0, 0.100f, 3) + b * 0.0001f;", 0, 3);
        Step("Ink = new Color(1, 0, 0);", 0, 2);
        // Who knows what it takes
        Step("Foo(3, 0.25f);", 0, 1);
        Step("Foo(30, 0.25f);", 0, 0);
        Step("Foo(3);", 0, 0);
    }

    static void Name(List<string> lines, int nth, string want)
    {
        var got = LineValues.NameOf(lines, lines.Count, nth);
        Test.Check(got == want, $"number {nth} of '{lines[lines.Count - 1]}' is called '{got}', want '{want}'");
    }

    static void Names()
    {
        Name(["    public static int Cells = 40;"], 0, "Cells");
        Name(["    At = new Vec3(0, 0.5f, 0),"], 1, "At.y");
        Name(["    At = new Vec3(0, -Ceiling - 2.5f, 0),"], 1, "At.y");
        Name(["var body = Sdf.Sphere(0.46f)"], 0, "body Sphere");
        Name(["var body = Sdf.Sphere(0.46f)", "    .Move(new Vec3(0, 0.5f, 0))"], 1, "body Move.y");
        Name(["Key(Width, 0.5f);"], 0, "Key Width");
        Name(["Draw();", "return 0.5f;"], 0, "");
        Name(["return new Vec3(0, 1, 0);"], 1, "y");
        // The nearest name counts, not the first one of the line
        Name(["public float Speed = 3, Turn = 0.5f;"], 1, "Turn");
        Name(["bool waving = true; Color Paint = new Color(0.9f, 0.3f, 0.2f);"], 1, "Paint.g");
        Name(["var light = new Light { Power = 3, Way = new Vec3(0, 1, 0) };"], 0, "Power");
        Name(["var light = new Light { Power = 3, Way = new Vec3(0, 1, 0) };"], 2, "Way.y");
        Name(["case 3: size = 0.5f;"], 0, "");
        Name(["if (near) { size = 2; Shake(0.3f); }"], 1, "Shake");
        // What is closed before the value has nothing to do with it, and neither has a call around the name
        Name(["Draw(new Box { Size = 0.4f }, 0.7f);"], 0, "Size");
        Name(["Draw(new Box { Size = 0.4f }, 0.7f);"], 1, "Draw");
        Name(["bool waves = true; var body = new Box { Size = 0.4f }", "    .Move(0.5f)"], 0, "body Move");
        Name(["speed = Math.Clamp(speed + 0.5f, 0, 3);"], 2, "speed Clamp");
        Name(["speed = (0.5f + Foo((near + 3) * 2));"], 0, "speed");
        Name(["speed = (0.5f + Foo((near + 3) * 2));"], 1, "speed Foo");
        // What it is compared with, and what it is added to
        Name(["for (var i = 0; i < 10; i += 2)"], 1, "i");
        Name(["for (var i = 0; i < 10; i += 2)"], 2, "i");
        Name(["if (x == 3 || body.Size >= 0.5f)"], 0, "x");
        Name(["if (x == 3 || body.Size >= 0.5f)"], 1, "Size");
        Name(["speed += dt * 0.5f;"], 0, "speed");
        Name(["size = x == y ? 3 : 4;"], 1, "size");
        Name(["Func<float> grow = () => 0.5f;"], 0, "grow");
        Whole(["bool waving = true; Color Paint = new Color(0.9f, 0.3f, 0.2f);"], "Paint");
        Whole(["var sky = new Sky { Height = 3, Top = Color.Hex(0x3366FF) };"], "Top");
        Whole(["Draw(at, new Color(1, 0, 0));"], "Draw at");
    }

    // The name of the first color
    static void Whole(List<string> lines, string want)
    {
        var got = LineValues.NameOfWhole(lines, lines.Count, Read(lines[lines.Count - 1]).Colors[0]);
        Test.Check(got == want, $"the color of '{lines[lines.Count - 1]}' is called '{got}', want '{want}'");
    }

    static void Like(string was, double value, int digits, string want)
    {
        var got = NumberText.Like(was, value, digits);
        Test.Check(got == want, $"{value} with {digits} digits in the place of {was} is {got}, want {want}");
    }

    static void Given(string line, string want)
    {
        var got = Read(line).Gives().Select(number => $"{number.Name}{number.Part}={number.Value}").Join(" ");
        Test.Check(got == want, $"'{line}' gives '{got}', want '{want}'");
    }

    static void Gives()
    {
        Given("public float Speed = 0.50f; // 3", "Speed=0.50");
        Given("int a = -1, b = 2;", "a=-1 b=2");
        Given("new Thing { Speed = 0.5f, Turn = new Quat(0, 0, 0, 1) }", "Speed=0.5 Turn.X=0 Turn.Y=0 Turn.Z=0 Turn.W=1");
        Given("public Vec3 At = new Vec3(0, -0.10f, 2);", "At.X=0 At.Y=-0.10 At.Z=2");
        Given("Vec2 Size = new Vec2(3, 4f);", "Size.X=3 Size.Y=4");
        Given("Quat Turn = new Quat(0, 0, 0, 1);", "Turn.X=0 Turn.Y=0 Turn.Z=0 Turn.W=1");
        Given("Color Ink = new Color(1, 0.5f, 0);", "Ink.R=1 Ink.G=0.5 Ink.B=0");
        Given("Color Ink = Color.Hex(0xFF3300);", "Ink.R=1.000000 Ink.G=0.200000 Ink.B=0.000000");
        // Something is worked out with them, or nobody knows what the call makes of them
        Given("Speed = 2 * 0.5f;", "");
        Given("Speed = 0.5f * 2;", "");
        Given("Speed += 0.5f;", "");
        Given("Speed == 0.5f;", "");
        Given("Draw(0.5f);", "");
        Given("At = new Vec3(1, 2, 3) * 2;", "");
        Given("At = Make(1, 2, 3);", "");
        Given("At = new Vec3(0, Top, 2);", "");
    }

    static void Writes()
    {
        Like("0.46f", 0.5, 2, "0.50f");
        Like("0.46f", -0.004, 2, "0.00f");
        Like("0.46f", 0.46, 4, "0.4600f");
        Like("0.46f", 3.2, 0, "3f");
        Like("0.46f", 1234.5, -2, "1200f");
        Like("40", 41.2, 0, "41");
        Like("0", 0.25, 2, "0.25f");
        Like("0", 1, 2, "1");
        Like("0", -0.004, 2, "0");
        // A double without a point would be an int
        Like("1.5", 3, 0, "3.0");
        Like("40", 123456791, 0, "123456791");
        Like("0.00025f", 0.00026, 5, "0.00026f");
        Test.Check(NumberText.Short("0.500f", 1) == "0.5f" && NumberText.Short("0.500f", 2) == "0.50f" && NumberText.Short("1.00", 0) == "1.0" && NumberText.Short("100", 0) == "100", "zeros that are not needed stay, or others go");
        Test.Check(NumberText.InPlace("a--0.3f", 2, "-0.4f") == " -0.4f" && NumberText.InPlace("a-0.3f", 2, "0.4f") == "0.4f" && NumberText.InPlace("a - 0.3f", 4, "-0.4f") == "-0.4f", "a negative number behind a minus is written wrong");
        Test.Check(NumberText.Filled("0, 0.3827f,  0, 0.9239f", [0, 0, 1, 0.70712], 4) == "0, 0,  1, 0.7071f", $"the parts are written {NumberText.Filled("0, 0.3827f,  0, 0.9239f", [0, 0, 1, 0.70712], 4)}");
        // A part that is not changed stays as it is
        Test.Check(NumberText.Filled("0.90f, 1f, 0.2f", [0.9, 1, 0.25], 2) == "0.90f, 1f, 0.25f", "a part that is not changed is written anew");
        Test.Check(NumberText.Hex("0xEFB68A", new Color(1, 0.5f, 0)) == "0xFF8000" && NumberText.Hex("0xefb68a", new Color(1, 0.5f, 0)) == "0xff8000" && NumberText.Hex("0x123456", new Color(1, 0.5f, 0)) == "0xFF8000", "a hex color is written wrong");
        Test.Check(NumberText.Hex("0xEFB68A", new Color(2, -1, 0)) == "0xFF0000", "a color out of range is written wrong");
    }
}
