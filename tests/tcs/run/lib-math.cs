// The functions of Math from Sin down give the same bits on every OS: the hash of their results for a fixed row of inputs is in the table here.
// There is one table, not one for each OS.
namespace LibMath;

static class Program
{
    const int points = 2000;
    static int state = 0;

    // "name = hash", one function per line.
    static readonly List<string> expected = [
        "sin = 720166134",
        "cos = 1865121772",
        "tan = 282405857",
        "atan2 = 1882406979",
        "exp = 153003627",
        "log = -625845371",
        "pow = -16876670",
        "pow2 = -884350922",
    ];

    // Makes a value in [lo, hi) from the upper 24 bits of a linear congruential generator (wrapping at 32 bits)
    static float Next(float lo, float hi)
    {
        state = state * 1664525 + 1013904223;
        return lo + (hi - lo) * (((state >> 8) & 0xffffff) / 16777216f);
    }

    // The bit pattern of IEEE-754 binary32.
    // NaN differs by CPU, so all NaNs are folded into one.
    // Doubling and halving need no rounding, so shift until the mantissa is in [2^23, 2^24) and count the exponent.
    static int Bits(float x)
    {
        // Only NaN is not equal to itself
        if (x != x) return 0x7fc00000;
        int sign = x < 0 || (x == 0 && 1 / x < 0) ? -2147483647 - 1 : 0;
        float a = Math.Abs(x);
        if (a == 0) return sign;
        if (a > 3.4028235e38f) return sign | 0x7f800000;
        int e = 150;
        while (a >= 16777216f) { a *= 0.5f; e++; }
        while (a < 8388608f && e > 1) { a *= 2f; e--; }
        if (a < 8388608f) return sign | (int)a;
        return sign | (e << 23) | ((int)a - 8388608);
    }

    static float Apply(string name, float a, float b)
    {
        switch (name)
        {
            case "sin": return Math.Sin(a);
            case "cos": return Math.Cos(a);
            case "tan": return Math.Tan(a);
            case "atan2": return Math.Atan2(a, b);
            case "exp": return Math.Exp(a);
            case "log": return Math.Log(a);
            case "pow2": return Math.Pow(a, 2f);
            default: return Math.Pow(a, b);
        }
    }

    // 1-argument functions list the range of a, and 2-argument functions the ranges of a and b
    static void Digest(string name, List<float> ranges, bool binary)
    {
        state = 1;
        int h = -2128831035;
        int step = binary ? 4 : 2;
        for (int r = 0; r < ranges.Count; r += step)
        {
            for (int i = 0; i < points; i++)
            {
                float a = Next(ranges[r], ranges[r + 1]);
                float b = binary ? Next(ranges[r + 2], ranges[r + 3]) : 0f;
                h = (h ^ Bits(Apply(name, a, b))) * 16777619;
            }
        }
        var got = $"{name} = {h}";
        var found = false;
        for (int i = 0; i < expected.Count; i++)
        {
            if (expected[i] == got) found = true;
        }
        Console.WriteLine(found ? $"{name} ok" : $"not in the table: {got}");
    }

    static void Main()
    {
        List<float> trig = [-4f, 4f, -1e4f, 1e4f, -1e30f, 1e30f];
        List<float> logs = [0f, 4f, 0f, 1e30f];
        Digest("sin", trig, false);
        Digest("cos", trig, false);
        Digest("tan", trig, false);
        Digest("atan2", [-4f, 4f, -4f, 4f, -1e6f, 1e6f, -1f, 1f], true);
        Digest("exp", [-1f, 1f, -110f, 110f], false);
        Digest("log", logs, false);
        Digest("pow", [0f, 4f, -30f, 30f, -4f, 4f, -4f, 4f], true);
        Digest("pow2", [-1e-19f, 1e-19f], false);
    }
}
