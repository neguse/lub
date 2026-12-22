// The file tests/diffside opens and edits.
static class DiffSideTarget
{
    public static int Hp = 0;

    public static void Step()
    {
        Hp = 1;
        Hp = 2;
    }
}
