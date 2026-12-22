//---- a field without a value
class Player { int hp; } //! initial value
//---- constructors that are one expression
class Player { int hp = 3; Player() => hp = 4; } //! constructors
//---- several fields in one line
class Player { int hp = 3, mana = 2; } //! ;
//---- readonly for an object
class Player { readonly int hp = 3; } //! readonly
//---- volatile
class Player { volatile int hp = 3; } //! volatile
//---- static readonly for what can be const
static class Rules { static readonly int Lives = 3; } //! const
//---- const for what can not be
record struct Cell(int X, int Y);
static class Rules { const Cell Start = new Cell(1, 1); } //! static readonly
//---- a constant that is worked out while running
static class Rules
{
    static int Twice(int x) => x * 2;
    const int Lives = Twice(3); //! known before
}
//---- two constants that read each other
static class Rules
{
    const int Lives = Hearts + 1; //! Lives
    const int Hearts = Lives - 1;
}
//---- a static that is changed after it is set
record struct Cell(int X, int Y);
static class Rules
{
    static readonly Cell Start = new Cell(1, 1);
    static void Move() { Start = new Cell(2, 2); } //! Start
}
//---- required with a value
class Player { public required int Hp = 3; } //! required
//---- required that others can not see
class Player { required int hp; } //! public
//---- a private field that says so
class Player { private int hp = 3; } //! private
//---- protected, internal and both
class Player
{
    protected int hp = 3; //! protected
    internal int mana = 3; //! internal
}
//---- private and protected
class Player { private protected int hp = 3; } //! private //! protected
//---- an initial value that calls a method
class Player
{
    static int Roll() => 4;
    int hp = Roll(); //! Roll
}
//---- an initial value that reads what can change
class Player
{
    static int most = 3;
    int hp = most; //! most
}
//---- an initial value that reads the list of a static readonly
class Player
{
    static readonly List<int> Hits = [1, 2];
    static int most = Hits.Count; //! Hits
    static List<int> same = Hits; //! Hits
}
//---- an initial value that reads another field of the object
class Player
{
    int most = 3;
    int hp = most; //! most
}
//---- an initial value that asks for a case
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Rules
{
    static readonly Swing First = new Hit(3);
    const int Lives = 3;
    static int power = First is Hit hit ? hit.Power : Lives; //! is
}
//---- two methods with one name
class Player
{
    void Hurt(int amount) { }
    void Hurt(string by) { } //! Hurt
}
//---- two methods with one name, one of them static
class Player
{
    void Hurt(int amount) { }
    static void Hurt(long amount) { } //! Hurt
    static void Show() { Hurt(1); } //! this
}
//---- a field and a method with one name
class Player
{
    int hp = 3;
    int hp() => 3; //! hp
}
//---- a method with the name of its class
class Player { int Player() => 3; } //! Player
//---- names that C# gives to every type
class Player
{
    string ToString() => "player"; //! ToString
    bool Equals(Player other) => true; //! Equals
    int GetHashCode() => 1; //! GetHashCode
    int get_Hp() => 1; //! get_Hp
    int op_Addition() => 1; //! op_Addition
}
//---- names that C# gives to a record struct
record struct Cell(int X, int Y)
{
    int Deconstruct() => X; //! Deconstruct
    string PrintMembers() => ""; //! PrintMembers
}
//---- a part that is written again as a field
record struct Cell(int X, int Y) { public int X = X; } //! ( )
//---- a field in a record struct
record struct Cell(int X, int Y) { int sum = 0; } //! ( )
//---- a record struct that says how it is shown
record struct Cell(int X, int Y) { public override string ToString() => "cell"; } //! override
//---- a constructor of a record struct
record struct Cell(int X, int Y) { public Cell() : this(1, 1) { } } //! constructor
//---- a method that changes nothing and says so
record struct Cell(int X, int Y) { public readonly int Sum() => X + Y; } //! in front
//---- ref, out, in and params
class Player
{
    void Swap(ref int a) { } //! ref
    void Read(out int a) { a = 1; } //! out
    void Look(in int a) { } //! in
    void Peek(ref readonly int a) { } //! no ref //! readonly
    void All(params List<int> a) { } //! params
    void Keep(scoped int a) { } //! scoped
}
//---- a method that gives back a place
class Player
{
    int hp = 3;
    public ref int Hp() => hp; //! ref
}
//---- a default value that is worked out
class Player { void Hurt(int amount = Most()) { } static int Most() => 3; } //! known before
//---- a default value for a union
record struct Coin(int Worth);
record struct Heart();
union Drop(Coin, Heart, int);
class Chest
{
    void Fill(Drop drop = 3) { } //! null
    void Hide(Drop? drop = 3) { } //! null
    void Empty(Drop? drop = null) { }
}
record struct Slot(int Index, Drop Drop = 3); //! null
//---- a parameter without a default value behind one with one
class Player { void Hurt(int amount = 1, string by) { } } //! without a value
//---- a method that others write
class Player { extern static void Beep(); } //! extern
//---- a method that hides another
class Player { new int Hp() => 3; } //! new
//---- an arrow in front of an assignment
class Player { int hp = 3; void Hurt() => hp -= 1; } //! ;
//---- a method that gives back a value and does not
class Player { int Hp() { } } //! Hp
//---- a method that gives back nothing and does
class Player { void Hurt() { return 3; } } //! gives nothing
//---- an extension of every type
static class Everything { static int Twice<T>(this T thing) => 2; } //! this
//---- an extension in a class with objects
class Player { static int Twice(this int number) => number * 2; } //! this
//---- an extension by reference
static class Numbers { static void Add(this ref int number) { } } //! ref
//---- an extension that C# never finds
static class Words { static string PadLeft(this string word, int width) => word; } //! PadLeft
//---- an extension that a member hides
class Player { int hp = 3; }
static class Players
{
    static int hp(this Player player) => 4;
    static int Hp(Player player) => player.hp(); //! hp
}
//---- two extensions that fit
static class Numbers { public static int Twice(this int number) => number * 2; }
static class Others { public static int Twice(this int number) => number + number; }
static class Game { static int Four() => 2.Twice(); } //! Twice
//---- an extension of a wider number
static class Numbers { public static long Twice(this long number) => number * 2; }
static class Game { static long Four() => 2.Twice(); } //! Twice
//---- operators that are not there
record struct Money(long Cents)
{
    public static bool operator <(Money a, Money b) => a.Cents < b.Cents; //! + - * / and %
    public static bool operator >(Money a, Money b) => a.Cents > b.Cents; //! + - * / and %
    public static Money operator ++(Money a) => new Money(a.Cents + 1); //! + - * / and %
    public static bool operator !(Money a) => a.Cents == 0; //! + - * / and %
    public static Money operator +(Money a) => a; //! two parameters
    public void operator +=(Money a) { } //! public static //! + - * / and %
    public static Money operator checked +(Money a, Money b) => a; //! + - * / and %
    public static Money operator <<(Money a, Money b) => a; //! + - * / and %
}
//---- operators that change a type
record struct Money(long Cents)
{
    public static implicit operator Money(long cents) => new Money(cents); //! converts
    public static explicit operator long(Money money) => money.Cents; //! converts
}
//---- an operator between two other types
record struct Money(long Cents) { public static int operator +(int a, int b) => a - b; } //! Money
//---- two operators that fit
record struct Speed(float X)
{
    public static Speed operator *(Speed a, int b) => a;
    public static Speed operator *(Speed a, float b) => a;
    public static Speed Twice(Speed a) => a * 'c'; //! *
}
