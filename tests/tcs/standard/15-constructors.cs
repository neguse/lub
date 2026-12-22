//---- 15.11.1: a constructor
class Bat
{
    int hp = 3;
    public Bat(int hp) { this.hp = hp; } //! there are no constructors
}
//---- 15.11.1: constructors that are one expression
class Player { int hp = 3; Player() => hp = 4; } //! constructors
//---- 15.11.1, 15.16.5.2: a class with parts
class Player(int hp) { int left = 3; } //! constructors
//---- 15.11.2: constructors
class Player
{
    int hp = 3;
    Player() : this(3) { } //! constructor
    Player(int hp) : base() { this.hp = hp; } //! constructor
}
//---- 15.11.3: initial values come into every new object
class Bat { public int Hp = 3; }
static class Bats { static int Two() => new Bat { }.Hp + new Bat { }.Hp; }
//---- 15.11.4: initial values, and then what stands in { }
class Bat
{
    public int Hp = 3;
    public required string Name;
    static Bat Boss() => new Bat { Name = "boss", Hp = 9 };
}
//---- 15.11.4: a constructor that goes on from the initial values
class Bat
{
    int hp = 3;
    public Bat() { hp = hp * 2; } //! there are no constructors
}
//---- 15.11.5: an object with the initial values alone
class Bat { public int Hp = 3; }
static class Bats { static Bat Make() => new Bat { }; }
//---- 15.11.5: an object with ( )
class Bat { public int Hp = 3; }
static class Bats { static Bat Make() => new Bat(); } //! write new Bat { }
//---- 15.11.6: a constructor that makes a copy
class Bat
{
    int hp = 3;
    public Bat(Bat other) { hp = other.hp; } //! there are no constructors
}
//---- 15.12: a constructor for the type itself
class Player
{
    static int count = 0;
    static Player() { count = 1; } //! constructor
}
//---- 15.13: a destructor
class Player { ~Player() { } } //! destructors
