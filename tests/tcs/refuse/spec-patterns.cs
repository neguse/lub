//---- `is not` takes one case
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Outcome(Hit, Miss, Late);

static class Report
{
    static bool IsLate(Outcome outcome) => outcome is not Hit or Miss; //! is not Hit
}
