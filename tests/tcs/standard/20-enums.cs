//---- 20.1, 20.2, 20.4: names, and a comma behind the last one
enum Kind { Bat, Slime, Ghost, }
class Actor { public Kind Kind = Kind.Slime; }
//---- 20.2: the type below an enum
enum Kind : byte { Bat, Slime } //! no type
//---- 20.2: an enum without a name
enum Kind { } //! expected a name
//---- 20.3: an enum that says who can see it
public enum Kind { Bat, Slime } //! a type has no public
//---- 20.4: the numbers of an enum
enum Kind { Bat, Slime = 2 } //! no numbers
//---- 20.4: an enum of two halves
enum Kind { Bat, Slime, Bat } //! Bat
//---- 20.4, 20.6: 0 where an enum stands
enum Kind { Bat, Slime }
static class Kinds
{
    static Kind First() => 0; //! this is an int
    static bool IsFirst(Kind kind) => kind == 0; //! there is no == for Kind and int
    static Kind Both(Kind kind) => kind | Kind.Slime; //! there is no | for Kind and Kind
}
//---- 20.4: a name of an enum that is the name of the enum
enum Kind { Kind, Other }
static class Kinds { static bool IsKind(Kind kind) => kind == Kind.Kind; }
//---- 20.5: all the names of an enum
enum Kind { Bat, Slime }
static class Kinds { static List<Kind> All() => Enum.GetValues<Kind>(); }
//---- 20.5: what .NET has besides for every enum
enum Kind { Bat, Slime }
static class Kinds
{
    static Kind Read(string text) => Enum.Parse<Kind>(text); //! only Enum.GetValues
    static bool Has(Kind kind) => kind.HasFlag(Kind.Bat); //! no method HasFlag
    static void Show(Enum kind) { } //! Enum stands only in
}
//---- 20.6: names that are compared
enum Kind { Bat, Slime }
static class Kinds
{
    static bool Same(Kind a, Kind b) => a == b;
    static bool IsBefore(Kind a, Kind b) => a < b;
}
//---- 20.6: a name out of its number
enum Kind { Bat, Slime }
static class Kinds { static Kind Of(int number) => (Kind)number; } //! only one kind of number
//---- 20.6: the number of a name, and what C# calculates with names
enum Kind { Bat, Slime }
static class Kinds
{
    static int Number(Kind kind) => (int)kind; //! has no numbers
    static Kind Next(Kind kind) => kind + 1; //! no + for Kind and int
    static int Between(Kind a, Kind b) => a - b; //! no - for Kind and Kind
    static Kind Both(Kind a, Kind b) => a | b; //! no | for Kind and Kind
    static Kind Rest(Kind kind) => ~kind; //! no ~ for a Kind
    static void Count(Kind kind) { kind++; } //! only a number counts up
}
