// The file tests/liveline opens and edits.
static class LiveLineTarget
{
    public static int Hp = 0;

    public static void Step()
    {
        Hp = 1;
        Hp = 2;
    }
}
