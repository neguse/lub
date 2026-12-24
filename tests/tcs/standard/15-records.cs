//---- 15.16.1: a record that is an object
record Player(string Name) { public int Hp = 3; } //! a record is a record struct
//---- 15.16.2: two objects with the same in them
record class Bat(int Hp); //! a record is a record struct
class Bats { static bool Same() => new Bat(3) == new Bat(3); }
//---- 15.16.3: a copy of an object
record class Bat(int Hp); //! a record is a record struct
class Bats { static Bat Twin(Bat bat) => bat with { Hp = 4 }; }
//---- 15.16.4: an object as text
class Bat { public int Hp = 3; }
class Bats { static string Show(Bat bat) => $"{bat}"; } //! no text of its own
//---- 15.16.5.1: a record that is an object, with its parts
record Cell(int X, int Y); //! record struct
//---- 15.16.5.1: a record that says that it is an object
record class Cell(int X, int Y); //! record struct
//---- 15.16.5.1: a record with a base record
record Cell(int X); //! record struct
record Wall(int X) : Cell(X); //! record struct
//---- 15.16.4, 15.16.5.1: a record that is an object, with everything that C# lets it have
record Cell(int X, int Y) //! record struct
{
    public sealed override string ToString() => "cell";
}
record Wall(int X, int Y) : Cell(X, Y); //! record struct
//---- 15.16.5.2: a record that is made from its parts
record Bat(int Hp); //! a record is a record struct
class Bats { static Bat Make() => new Bat(3); }
//---- 15.16.5.3: a property for a part of a record
record Bat(int Hp) { public int Hp { get; init; } = Hp; } //! a record is a record struct
//---- 15.16.5.4: an object that is taken apart
record Cell(int X, int Y); //! a record is a record struct
class Cells { static void Show(Cell cell) { var (x, y) = cell; } }
