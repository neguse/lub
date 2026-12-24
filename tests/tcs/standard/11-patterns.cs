//---- 11.1, 11.2.1, 11.2.2, 11.2.8: is with a case
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Swings
{
    static bool IsMiss(Swing swing) => swing is Miss;
    static int Power(Swing swing) => swing is Hit hit ? hit.Power : 0;
    static int Read(Swing swing) => swing switch { Hit hit => hit.Power, Miss => 0 };
}
//---- 11.1, 11.2.3: is with a value
static class Rules
{
    static bool IsThree(int x) => x is 3; //! ==
    static bool IsNone(int? x) => x is null; //! == null
}
//---- 11.1: what a switch does not take
class Bat { public int Hp = 3; }
record struct Cell(int X);
static class Cave
{
    static int Object(Bat? bat) => bat switch { { } some => 1, null => 0 }; //! switch
    static int Value(Cell? cell) => cell switch { { } some => 1, null => 0 }; //! switch
    static int Number(float hp) => hp switch { var some => 1 }; //! switch
    static int Items(List<int>? xs) => xs switch { { } some => 1, null => 0 }; //! switch
    static int Pair(Cell cell, int hp) => (cell, hp) switch { (var some, 1) => 1, _ => 2 }; //! switch
}
//---- 11.2.1: a pattern in ( )
static class Rules { static int Size(int x) => x switch { 3 => 1, (5) => 3, _ => 4 }; } //! (
//---- 11.2.1: two patterns in ( )
static class Rules { static int Size(int x) => x switch { 3 => 1, (5 or 6) => 3, _ => 4 }; } //! (
//---- 11.2.1, 11.2.8: a case that the union has not
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Outcome(Hit, Miss);
static class Report { static bool IsLate(Outcome outcome) => outcome is Late; } //! Late
//---- 11.2.1, 11.2.8: `is not` beside a member of the name of the case
record struct Hit(int A);
record struct Miss(int B);
union Shot(Hit, Miss);
class Gun
{
    int Hit = 1;
    int Read(Shot shot) { if (shot is not Hit hit) return Hit; return hit.A; }
    bool HasMissed(Shot shot) => shot is not Hit; //! Hit is a member or a local here
}
//---- 11.2.1: a value where a union is asked, and a type where a number is
union Id(long, string);
static class Ids
{
    static int Of(Id id) => id switch { 3L => 1, _ => 2 }; //! asked for its cases, not for a value
    static int Of2(Id? id) => id switch { "a" => 1, _ => 2 }; //! asked for its cases, not for a value
    static int Of3(int id) => id switch { int => 1 }; //! only a union does
}
//---- 11.2.2: a class with a name behind an interface
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static void Step(IActor actor) { if (actor is Bat bat) bat.Step(); } } //! union
//---- 11.2.2, 11.2.8: is with a type parameter
static class Rules
{
    static bool IsText<T>(T thing) => thing is string; //! T
    static int Length<T>(T thing) => thing is string text ? 1 : 0; //! T
}
//---- 11.2.8, 12.15.12.1: is with a class
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static bool IsBat(IActor actor) => actor is Bat; } //! union
//---- 11.2.3: constants
enum Kind { Bat, Slime }
static class Rules
{
    const int Most = 9;
    static int Size(int x) => x switch { -1 => 0, Most => 2, 'a' => 3, _ => 4 };
    static int Hp(Kind? kind) => kind switch { Kind.Bat => 1, Kind.Slime => 2, null => 0 };
    static bool IsBoss(string name) => name switch { "bat" or "slime" => false, _ => true };
}
//---- 11.2.3: constants that are worked out
static class Rules { const int Low = 1; static int Size(int x) => x switch { Low + 1 => 1, _ => 4 }; } //! =>
//---- 11.2.3: a constant of a type of numbers in a pattern
static class Rules { static int Size(int x) => x switch { int.MaxValue => 1, _ => 4 }; } //! const
//---- 11.2.3: a constant with - in front
static class Rules { const int Low = 1; static int Size(int x) => x switch { -Low => 1, _ => 4 }; } //! -
//---- 11.2.3, 11.2.6: null and { } for what is never missing
static class Cave
{
    static int None(int hp) => hp switch { null => 1, _ => 2 }; //! null
    static int Some(int hp) => hp switch { { } some => some }; //! always there
}
//---- 11.2.4: var
static class Rules { static int Next(int x) => x switch { 9 => 0, var rest => rest + 1 }; static int Sum(int x, int y) => (x, y) switch { (0, var up) => up, (var right, _) => right }; }
//---- 11.2.4: var behind is, and for all parts at once
static class Rules
{
    static bool Has(int x) => x is var same; //! var
    static int Sum(int x, int y) => (x, y) switch { var (right, up) => right + up }; //! (
}
//---- 11.2.4, 11.2.6, 11.2.7: what takes null, and what does not
static class Cave
{
    static int Var(int? hp) => hp switch { 1 => 2, var some => some ?? 0 };
    static int Rest(int? hp) => hp switch { null => 0, _ => 1 };
    static int Both(int? hp) => hp switch { 1 => 2, { } some => some, null => 0 };
    static int Pair(bool isBat, int? hp) => (isBat, hp) switch { (true, { } some) => some, (false, { } some) => some + 1, (_, null) => 0 };
}
//---- 11.2.5: the parts of a tuple
static class Dice
{
    static (int Low, bool IsOpen) Range() => (1, true);
    static int Read() => Range() switch { (1, true) => 1, (_, false) => 2, _ => 3 };
    static int Both(int x, bool isOn) { switch ((x, isOn)) { case (1 or 2, true): return 1; default: return 2; } }
}
//---- 11.2.5: the parts of a record struct
record struct Cell(int X, int Y);
static class Cells { static int Read(Cell cell) => cell switch { (0, 0) => 1, _ => 2 }; } //! Cell
//---- 11.2.5: the parts of a tuple behind is
static class Cells { static bool IsFirst(int x, int y) => (x, y) is (0, 0); } //! type
//---- 11.2.5: the parts of a value in ( )
record struct Cell(int X, int Y);
union Place(Cell, int);
static class Places { static int Read(Place place) => place switch { Cell(1, 2) => 2, _ => 3 }; } //! =>
//---- 11.2.5: a tuple inside of an object
static class Rules { static bool IsPair(object box) => box is (1, 2); } //! object //! type
//---- 11.2.5: more parts than the tuple has, and parts of what is no tuple
static class Pairs
{
    static int Of(int a, int b) => (a, b) switch { (1, 2, 3) => 1, _ => 2 }; //! 3 patterns for 2 values
    static int Of2(int a) => a switch { (1, 2) => 1, _ => 2 }; //! an int is no tuple
}
//---- 11.2.6: { } with a name
static class Bats
{
    static int Hp(int? hp) { if (hp is not { } left) return 0; return left; }
    static int Read(int? hp) => hp switch { { } left => left, null => 0 };
}
//---- 11.2.6: the parts of a value in a pattern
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
//---- 11.2.6: the parts of a value behind is
record struct Cell(int X, int Y);
record struct Pair(Cell First);
static class Places
{
    static bool IsFirst(Cell cell) => cell is { X: 0, Y: 1 }; //! { }
    static bool IsLong(Pair pair) => pair is { First.X: 0 }; //! { }
}
//---- 11.2.6: is with what is never missing
static class Rules { static bool Has(int x) => x is { } y; } //! int
//---- 11.2.7: _
static class Dice { static int Read(int x, int y) => (x, y) switch { (1, _) => 1, _ => 2 }; }
//---- 11.2.8: a case beside a member of its name
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
class Bat
{
    Hit Hit = new Hit(3);
    int Power(Swing swing) => swing is Hit ? 1 : swing switch { Hit hit => hit.Power, Miss => this.Hit.Power };
}
//---- 11.2.8: a case alone that is the name of a member or of a local too
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
class Bat
{
    Hit Hit = new Hit(3);
    int Power(Swing swing) => swing switch { Hit => 1, Miss => 0 }; //! Hit is a member
    bool IsAny(Swing swing) => swing is Hit or Miss; //! Hit is a member
    static int Local(Swing swing) { var Miss = 3; return swing switch { Hit hit => hit.Power, Miss => 0 }; } //! Miss is a member
}
//---- 11.2.9: a comparison
static class Rules { static int Size(int x) => x switch { 3 => 1, < 3 => 2, _ => 4 }; } //! < and >
//---- 11.2.9, 11.2.10: two comparisons
static class Rules { static int Size(int x) => x switch { 3 => 1, >= 9 and <= 12 => 2, _ => 4 }; } //! < and >
//---- 11.2.10: or, and not behind is
union Drop(int, string, bool);
static class Drops
{
    static bool IsText(Drop drop) => drop is string or bool;
    static bool IsThing(Drop drop) => drop is not int;
    static int Size(int x) => x switch { 1 or 2 => 1, _ => 2 };
}
//---- 11.2.10: `is not` takes one case
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Outcome(Hit, Miss, Late);

static class Report
{
    static bool IsLate(Outcome outcome) => outcome is not Hit or Miss; //! is not Hit
}
//---- 11.2.10: and between two patterns, not in a switch
static class Rules
{
    static int Size(int x) => x switch
    {
        1 and var y => y, //! and
        _ => 4,
    };
}
//---- 11.2.10: not in a switch
static class Rules { static int Size(int x) => x switch { not 3 => 1, _ => 4 }; } //! not
//---- 11.2.10: a name in one side of or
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
//---- 11.2.11, 11.2.12: a list in a pattern
static class Rules
{
    static bool IsPair(List<int> bag) => bag is [1, 2]; //! List
    static bool Begins(List<int> bag) => bag is [1, ..]; //! List
}
//---- 11.2.11, 11.2.12: a part of a list in a pattern
static class Bags { static bool Begins(List<int> bag) => bag is [1, .. var rest]; } //! List
//---- 11.3, 11.4: every way has one line
enum Kind { Bat, Slime }
static class Kinds
{
    static int Hp(Kind kind) => kind switch { Kind.Bat => 1, Kind.Slime => 2 };
    static int Size(Kind kind, bool isBig) => (kind, isBig) switch { (Kind.Bat, true) => 2, (_, false) => 1, (Kind.Slime, _) => 3 };
}
//---- 11.3: a line that nothing reaches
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
//---- 11.3: a value that stands twice
static class Kinds
{
    static int Hp(int kind) => kind switch
    {
        1 => 1,
        2 or 1 => 2, //! take all
        _ => 3,
    };
}
//---- 11.3: a side of or that nothing reaches
static class Cave { static int Hp(bool isBat) => isBat switch { true => 1, true or false => 2 }; } //! all of this already
//---- 11.2.10: what takes everything, beside something else
static class Cave
{
    static int One(int hp) => hp switch { 1 or _ => 3 }; //! takes everything
    static int Pair(int a, int b) => (a, b) switch { (1, 2) or (_, _) => 3 }; //! takes everything
}
//---- 11.2.10: is with every case, and with one case twice
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Swings
{
    static bool IsAny(Swing swing) => swing is Hit or Miss;
    static bool IsHit(Swing swing) => swing is Hit or Hit; //! Hit stands here twice
}
//---- 11.3: a side of or in a part of a tuple that nothing reaches
static class Pairs
{
    static int Of(int a, int b) => (a, b) switch
    {
        (1, _) => 1,
        (1 or 2, _) => 2, //! take all of this already
        _ => 3,
    };
    static int Of2(int a) => a switch { 1 or 1 => 1, _ => 2 }; //! take all of this already
    static int Of3(int a, bool b) => (a, b) switch { (1, true) => 1, (1 or 2, true or false) => 2, _ => 3 };
}
//---- 11.3, 11.4: every way of a T?
enum Kind { Bat, Slime }
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Kinds
{
    static int Of(bool? isBig) => isBig switch { true => 1, false => 2, null => 3 };
    static int Of2(Kind? kind) => kind switch { Kind.Bat => 1, null => 2, Kind.Slime => 3 };
    static int Of3(Swing? swing) => swing switch { null => 0, Hit hit => hit.Power, Miss => 2 };
    static int Of4(string? name) => name switch { null => 0, { } text => text.ByteCount() };
    static int Of5(bool? isBig) => isBig switch { true => 1, false => 2 }; //! null
}
//---- 11.3: default behind all the names
enum Kind { Bat, Slime }
static class Kinds
{
    static int Of(Kind kind)
    {
        switch (kind)
        {
            case Kind.Bat: return 1;
            case Kind.Slime: return 2;
            default: return 3; //! take all of this already
        }
    }
    static int Of2(Kind kind) => kind switch { Kind.Bat => 1, Kind.Slime => 2, _ => 3 }; //! take all of this already
}
//---- 11.4: a switch that forgets a name
enum Kind { Bat, Slime, Ghost }
static class Kinds
{
    static int Hp(Kind kind) => kind switch //! Ghost
    {
        Kind.Bat => 1,
        Kind.Slime => 2,
    };
}
//---- 11.4: a switch over a number without the rest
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
