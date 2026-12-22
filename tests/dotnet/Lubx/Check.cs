namespace UseLubx;

/// 確かめて、違えばその場で止める。
static class Check
{
    public static void That(bool ok, string what)
    {
        if (!ok) throw new Exception($"not so: {what}");
    }

    public static void Near(float a, float b, string what)
    {
        if (Math.Abs(a - b) > 0.001f) throw new Exception($"{what}: {a} is not {b}");
    }
}
