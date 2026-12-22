//---- `is not` takes one case
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Outcome(Hit, Miss, Late);

static class Report
{
    static bool IsLate(Outcome outcome) => outcome is not Hit or Miss; //! is not Hit
}
//---- is with a value
static class Rules
{
    static bool IsThree(int x) => x is 3; //! ==
    static bool IsNone(int? x) => x is null; //! == null
}
//---- is with what is never missing
static class Rules { static bool Has(int x) => x is { } y; } //! int
//---- a constant of a type of numbers in a pattern
static class Rules { static int Size(int x) => x switch { int.MaxValue => 1, _ => 4 }; } //! const
//---- a comparison
static class Rules { static int Size(int x) => x switch { 3 => 1, < 3 => 2, _ => 4 }; } //! < and >
//---- two comparisons
static class Rules { static int Size(int x) => x switch { 3 => 1, >= 9 and <= 12 => 2, _ => 4 }; } //! < and >
//---- a pattern in ( )
static class Rules { static int Size(int x) => x switch { 3 => 1, (5) => 3, _ => 4 }; } //! (
//---- two patterns in ( )
static class Rules { static int Size(int x) => x switch { 3 => 1, (5 or 6) => 3, _ => 4 }; } //! (
//---- and between two patterns, not in a switch
static class Rules
{
    static int Size(int x) => x switch
    {
        1 and var y => y, //! and
        _ => 4,
    };
}
//---- not in a switch
static class Rules { static int Size(int x) => x switch { not 3 => 1, _ => 4 }; } //! not
//---- when
static class Rules
{
    static int Size(int x, bool isLarge)
    {
        switch (x)
        {
            case 3 when isLarge: //! when
                return 1;
            default: return 2;
        }
    }
}
//---- the parts of a value in a pattern
record struct Cell(int X, int Y);
union Place(Cell, int);
static class Places
{
    static int Read(Place place) => place switch
    {
        Cell { X: 0 } => 1, //! =>
        _ => 3,
    };
}
//---- the parts of a value in ( )
record struct Cell(int X, int Y);
union Place(Cell, int);
static class Places { static int Read(Place place) => place switch { Cell(1, 2) => 2, _ => 3 }; } //! =>
//---- the parts of a value behind is
record struct Cell(int X, int Y);
record struct Pair(Cell First);
static class Places
{
    static bool IsFirst(Cell cell) => cell is { X: 0, Y: 1 }; //! { }
    static bool IsLong(Pair pair) => pair is { First.X: 0 }; //! { }
}
//---- a list in a pattern
static class Rules
{
    static bool IsPair(List<int> bag) => bag is [1, 2]; //! List
    static bool Begins(List<int> bag) => bag is [1, ..]; //! List
}
//---- a case that the union has not
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Outcome(Hit, Miss);
static class Report { static bool IsLate(Outcome outcome) => outcome is Late; } //! Late
//---- a switch that forgets a name
enum Kind { Bat, Slime, Ghost }
static class Kinds
{
    static int Hp(Kind kind) => kind switch //! Ghost
    {
        Kind.Bat => 1,
        Kind.Slime => 2,
    };
}
//---- a switch that gives back something for every case, and nothing behind it
static class Kinds
{
    static int Show(bool isBat) //! return
    {
        switch (isBat)
        {
            case true: return 1;
            case false: return 2;
        }
    }
}
//---- a switch over a number without the rest
static class Kinds
{
    static int Hp(int kind)
    {
        switch (kind) //! default
        {
            case 1: return 1;
        }
        return 2;
    }
}
//---- a line that nothing reaches
enum Kind { Bat, Slime }
static class Kinds
{
    static int Hp(Kind kind) => kind switch
    {
        Kind.Bat => 1,
        Kind.Slime => 2,
        _ => 3, //! take all
    };
}
//---- a value that stands twice
static class Kinds
{
    static int Hp(int kind) => kind switch
    {
        1 => 1,
        2 or 1 => 2, //! take all
        _ => 3,
    };
}
//---- a switch over a float
static class Kinds { static int Hp(float kind) => kind switch { 1.5f => 1, _ => 2 }; } //! float
//---- a name in one side of or
record struct Hit(int Power);
record struct Miss(int Power);
union Swing(Hit, Miss);
static class Swings
{
    static int Power(Swing swing) => swing switch
    {
        Hit hit or Miss miss => 1, //! or
    };
}
//---- a name on a path where the pattern did not match
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Swings
{
    static int Power(Swing swing)
    {
        if (swing is Hit hit) return hit.Power;
        return hit.Power; //! hit
    }
}
//---- a switch over a type parameter
static class Rules { static int Size<T>(T thing) => thing switch { int => 1, _ => 2 }; } //! T
//---- is with a type parameter
static class Rules
{
    static bool IsText<T>(T thing) => thing is string; //! T
    static int Length<T>(T thing) => thing is string text ? 1 : 0; //! T
}
//---- a method that ends without a value
enum Kind { Bat, Slime }
static class Kinds
{
    static int Hp(Kind kind) //! Hp
    {
        switch (kind)
        {
            case Kind.Bat: return 1;
            case Kind.Slime: return 2;
        }
    }
}
//---- a tuple inside of an object
static class Rules { static bool IsPair(object box) => box is (1, 2); } //! object //! type
