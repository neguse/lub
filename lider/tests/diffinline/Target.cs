// The file tests/diffinline opens and edits.
static class DiffInlineTarget
{
    public static int Hp = 0;

    public static void Step()
    {
        Hp = 1;
        Hp = 2;
    }
}
