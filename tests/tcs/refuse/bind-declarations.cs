//---- a class with a class or a value in front of its { }
class Bat { }
class Big : Bat { } //! interface
record struct Cell(int X, int Y);
class Room : Cell { } //! interface
//---- one interface twice
interface IActor { void Act(); }
class Bat : IActor, IActor { public void Act() { } } //! twice
//---- one interface twice with a type parameter
interface IBox<T> { int Size(); }
interface IPair<A, B> { int Size(); }
class One<T> : IBox<T>, IBox<int> { public int Size() => 1; } //! may become the same
class Two<T, U> : IBox<T>, IPair<T, U>, IBox<U> { public int Size() => 1; } //! may become the same
class Three : IBox<string>, IBox<int>, IPair<int, string>, IPair<string, int> { public int Size() => 1; }
class Four<T> : IPair<T, int>, IBox<List<T>> { public int Size() => 1; }
//---- the methods that an interface asks for
interface IActor
{
    void Act();
    int Count(int by);
}
class A : IActor { public void Act() { } } //! Count
class B : IActor { public void Act() { } int Count(int by) => by; } //! public
class C : IActor { public void Act() { } public static int Count(int by) => by; } //! static
class D : IActor { public void Act() { } public long Count(int by) => by; } //! Count
class E : IActor { public void Act() { } public int Count(long by) => 3; } //! Count
class F : IActor { public void Act() { } public int Count() => 3; } //! Count
class G : IActor { public void Act() { } public int Count = 3; } //! Count
class H : IActor { public void Act() { } public int Count<T>(int by) => 3; } //! Count
//---- the names in a tuple that an interface asks for
interface IRange { (int Low, int High) Range(); }
class A : IRange { public (int Low, int High) Range() => (1, 2); }
class B : IRange { public (int From, int To) Range() => (1, 2); } //! Range
//---- the types of an interface with types to fill in
interface IBox<T> { T Get(); }
class A : IBox<int> { public string Get() => ""; } //! Get
//---- two interfaces that ask for different things under one name
interface IOne { int Get(); }
interface ITwo { string Get(); }
class A : IOne, ITwo { public int Get() => 3; } //! Get
//---- a static class with what belongs to objects
static class B { int size = 3; } //! static
static class C { int Size() => 3; } //! static
//---- objects of what has none
static class A { public static int Size = 3; }
interface IActor { void Act(); }
enum Kind { Bat }
union Some(int, string);
class Bat { }
record struct Cell(int X, int Y);
static class Makers
{
    static void Show()
    {
        _ = new A { }; //! static
        _ = new IActor { }; //! IActor
        _ = new Kind { }; //! Kind
        _ = new Some(3); //! Some
        _ = new Bat(); //! Bat
        _ = new Cell { X = 3 }; //! Cell
        _ = new List<int> { }; //! [ ]
        _ = new Bat(3); //! Bat
    }
}
//---- a static class as a type
static class Tools { }
static class Users
{
    static int A(Tools tools) => 3; //! Tools
    static List<Tools> B() => []; //! Tools
}
//---- fields that new does not fill, or fills wrongly
class Bat
{
    public required int Hp;
    public required string Name;
    public int Age = 3;
    public static int Count = 0;
    public const int Most = 3;
    public int Bite() => 3;
}
static class Makers
{
    static Bat A() => new Bat { Hp = 3 }; //! Name
    static Bat B() => new Bat { Hp = 3, Name = "a", Hp = 4 }; //! Hp
    static Bat C() => new Bat { Hp = 3, Name = "a", Size = 4 }; //! Size
    static Bat D() => new Bat { Hp = "3", Name = "a" }; //! string
    static Bat E() => new Bat { Hp = 3, Name = "a", Count = 3 }; //! Count
    static Bat F() => new Bat { Hp = 3, Name = "a", Most = 3 }; //! Most
    static Bat G() => new Bat { Hp = 3, Name = "a", Bite = 3 }; //! Bite
    static Bat H() => new Bat { }; //! Hp
}
//---- the parts of a value
record struct Cell(int X, int Y = 3);
static class Makers
{
    static Cell A() => new Cell(); //! at least one part
    static Cell B() => new Cell(1, 2, 3); //! 2 parts
    static Cell C() => new Cell("1"); //! string
    static Cell D() => new Cell(Y: 3); //! X
    static Cell E() => new Cell(1, X: 3); //! X
    static Cell F() => new Cell(1, Z: 3); //! Z
    static Cell G() => new Cell(X: 1, 3); //! name
}
//---- a value whose parts all have a value
record struct Cell(int X = 1, int Y = 2);
static class Makers { static Cell A() => new Cell(); } //! at least one part
//---- parts that get a value
record struct Cell(int X, int Y)
{
    public int Grow() { X = 3; return X; } //! X
    public int Turn() { this.Y = 3; return X; } //! Y
}
class Room { public Cell At = new Cell(1, 2); }
static class Rooms
{
    static void A(Cell cell) { cell.X = 3; } //! with
    static void B(Room room) { room.At.X = 3; } //! with
    static void C(List<Cell> cells) { cells[0].X++; } //! with
}
//---- a copy with other parts
record struct Cell(int X, int Y);
class Bat { public int Hp = 3; }
static class Cells
{
    static Cell A(Cell cell) => cell with { Z = 3 }; //! Z
    static Cell B(Cell cell) => cell with { X = 3, X = 4 }; //! X
    static Cell C(Cell cell) => cell with { X = "3" }; //! string
    static Bat D(Bat bat) => bat with { Hp = 4 }; //! record struct
    static int E(int one) => one with { X = 3 }; //! record struct
}
//---- the value that a part has when it is left out
record struct Cell(int X = "3"); //! string
record struct Room(int Size, Cell At = Cells.Start); //! before the program runs
record struct Way(int Length = 3, int Width); //! without a value
static class Cells { public static readonly Cell Start = new Cell(3); }
//---- the value of a part does not see the members by their names alone
enum Side { Left, Right }
record struct Two(int A, int B = Most) { public const int Most = 3; } //! write Two.Most
record struct Edge(int A, int B = Side) { public const int Side = 3; } //! Side is a type
record struct Cell(int Side, Side Other = Side.Right, int Most = Cell.Top) { const int Top = 3; }
static class Cells
{
    const int Top = 4;
    static int Add(int a, int b = Top) => a + b;
}
//---- fields in a value and in a union
record struct Cell(int X)
{
    int size = 3; //! static readonly
    static int count = 0; //! static
}
union Some(int, string)
{
    int size = 3; //! static readonly
    static int count = 0; //! static
}
//---- a value in itself
record struct A(int X, A Next); //! A
//---- a value in itself around another one
record struct A(int X, B? Next); //! A
record struct B(A Back); //! B
//---- a value in itself through a type to fill in
record struct Box<T>(T One);
record struct A(Box<A> Next); //! A
//---- a value that comes back to itself in the < > of what it holds: .NET does not load it
record struct Held<T>(List<T> All);
record struct Bare<T>(int Count);
record struct One<T>(T Of);
union Either<T>(T, string);
union Many<T>(List<T>, int);
record struct A(Held<A?> Next); //! put a class between
record struct B(Bare<B?> Next); //! put a class between
record struct C(Many<C?> Next); //! put a class between
record struct D(Held<One<D>> Next); //! put a class between
record struct E(Either<One<E>> Next); //! put a class between
record struct F(Held<Held<F?>> Next); //! put a class between
record struct G<T>(Held<G<T>?> Next, T Of); //! put a class between
record struct H<T>(Held<H<int>> Next, T Of); //! put a class between
record struct Left(Held<Right> Next); //! put a class between
record struct Right(Held<Left> Next); //! put a class between
record struct Top(Many<Low> Next); //! put a class between
record struct Low(Top Next); //! put a class between
record struct Inner<T>(Held<One<T>> Next);
record struct Outer(Inner<Outer> Next); //! put a class between
//---- a value that holds too much
record struct Eight<T>(T A, T B, T C, T D, T E, T F, T G, T H);
record struct Room(Eight<Eight<Eight<int>>> Fine, int N);
record struct Hall(Eight<Eight<Eight<Eight<int>>>> Parts, int N); //! too much
class Tools
{
    int Of(Eight<Room> all) => 3; //! too much
    int Ask<T>(T one) => Asked<Eight<T>>([]);
    int Asked<T>(List<T> all) => all.Count;
    public int Get(Room room, Eight<Eight<Eight<string>>> some) => Ask(1) + Ask(some); //! too much
}
//---- as much as a value may hold, and one more
record struct Two<T>(T A, T B);
record struct Room(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>>> All);
record struct Hall(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>>> All, int N); //! a Hall would hold too much
record struct Around(Room? Of); //! an Around would hold too much
//---- a union has room for what points to it, also when all its cases lead back to it
record struct Two<T>(T A, T B);
union Here(There, Everywhere);
union There(Here, Everywhere);
union Everywhere(Here, There);
record struct Room(Here A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B, Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>> C, Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>> D);
record struct Hall(Here A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> C); //! a Hall would hold too much
//---- as deep as values may stand in each other, and one deeper
record struct One<T>(T A);
record struct Ten<T>(One<One<One<One<One<One<One<One<One<T>>>>>>>>> A);
record struct Row(One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<One<int>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>> All);
record struct Room(Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<One<One<One<One<One<One<One<One<int>>>>>>>>>>>>>>>>> All);
record struct Hall(Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<One<One<One<One<One<One<One<One<One<int>>>>>>>>>>>>>>>>>> All); //! a Hall would have values more than 100 deep
class Bag { List<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<One<One<One<One<One<One<One<One<One<int>>>>>>>>>>>>>>>>>>> all = []; }
//---- a union holds as much as the case that holds most, and not all of them together
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
union Room(int, Most, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<byte>>>>>>>>>>>);
union Hall(int, Room); //! a Hall would hold too much
//---- a case that leads back to its union is only pointed to
record struct Two<T>(T A, T B);
union Tree(int, Fork);
record struct Fork(Tree Left, Tree Right, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> More);
record struct Wood(Fork Left, Fork Right); //! a Wood would hold too much
//---- unions as deep as values may stand in each other, and one deeper
union Or<T>(byte, T);
union Ten<T>(byte, Or<Or<Or<Or<Or<Or<Or<Or<Or<T>>>>>>>>>);
union Room(byte, Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Or<Or<Or<Or<Or<Or<Or<Or<int>>>>>>>>>>>>>>>>>);
union Hall(byte, Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Or<Or<Or<Or<Or<Or<Or<Or<Or<int>>>>>>>>>>>>>>>>>>); //! a Hall would have values more than 100 deep
class Bag { List<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Ten<Or<Or<Or<Or<Or<Or<Or<Or<Or<int>>>>>>>>>>>>>>>>>>> all = []; }
//---- unions that hold ever larger types
union Json<T>(int, Json<List<T>>, Json<Dictionary<string, T>>); //! end
union Half<T>(int, Other<T>);
record struct Other<T>(Half<List<T>> Next); //! end
//---- values with more types in them than there may be, made of what stands for the T's
union Many<A, B, C, D, E, F, G>(int, Many<B, A, C, D, E, F, G>, Many<B, C, D, E, F, G, A>); //! more than 4096 types
record struct Holder(Many<byte, int, long, float, double, bool, string> Of); //! a Holder would hold too much //! a Many<byte, int
record struct A1<T>(A2<List<T>> A, A2<HashSet<T>> B, A2<Queue<T>> C, A2<Grid<T>> D); //! more than 4096 types
record struct A2<T>(A3<List<T>> A, A3<HashSet<T>> B, A3<Queue<T>> C, A3<Grid<T>> D); //! more than 4096 types
record struct A3<T>(A4<List<T>> A, A4<HashSet<T>> B, A4<Queue<T>> C, A4<Grid<T>> D); //! more than 4096 types
record struct A4<T>(A5<List<T>> A, A5<HashSet<T>> B, A5<Queue<T>> C, A5<Grid<T>> D);
record struct A5<T>(A6<List<T>> A, A6<HashSet<T>> B, A6<Queue<T>> C, A6<Grid<T>> D);
record struct A6<T>(A7<List<T>> A, A7<HashSet<T>> B, A7<Queue<T>> C, A7<Grid<T>> D);
record struct A7<T>(A8<List<T>> A, A8<HashSet<T>> B, A8<Queue<T>> C, A8<Grid<T>> D);
record struct A8<T>(A9<List<T>> A, A9<HashSet<T>> B, A9<Queue<T>> C, A9<Grid<T>> D);
record struct A9<T>(T Of);
//---- types that stand in both of two count once
union Turned<A, B, C, D, E, F>(int, Turned<B, A, C, D, E, F>, Turned<B, C, D, E, F, A>);
union Five(Turned<byte, int, long, float, double, bool>, Turned<byte, int, long, float, double, string>, Turned<byte, int, long, float, bool, string>, Turned<byte, int, long, double, bool, string>, Turned<byte, int, float, double, bool, string>);
union Four(Turned<byte, int, long, float, double, string>, Turned<byte, int, long, float, bool, string>, Turned<byte, int, long, double, bool, string>, Turned<byte, int, float, double, bool, string>);
union Two(Turned<byte, int, float, double, bool, string>, Turned<byte, long, float, double, bool, string>);
union Most(Five, Four);
union More(Five, Two); //! a More would hold too much: more than 4096 types
//---- a union and its case lead to each other, and both hold too much for one reason
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
union Tree(int, Fork, More);
record struct Fork(Tree? Left, int Right);
record struct More(Most Of, int N); //! a More would hold too much
record struct Around(Tree Of);
//---- the same, and it is the union that adds the last one
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
record struct Fork(Tree? Left, int Right);
union Tree(int, Fork, More); //! a Tree would hold too much
record struct More(Most Of);
record struct Around(Fork Of);
static class Uses
{
    static Tree? tree = null;
    static int Ask() => Both().Left is { } left && left is int number ? number : 0;
    static (Tree? Left, Fork Right) Both() => (tree, new Fork(null, 1));
}
//---- what makes it too much comes with the T, and nothing in the source names it
record struct Two<T>(T A, T B);
static class Uses
{
    static int Ask<T>(T one) { Two<Two<T>>? two = null; return two == null ? 1 : 0; }
    static int More(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> most) => Ask(1) + Ask(most); //! would hold too much
}
//---- the cases of a union
interface IActor { void Act(); }
union B(int, int); //! already
union C(int, string?); //! ?
union D(int, IActor); //! interface
union E(int, (int Low, int High)); //! tuple
union F(int, Func<int>); //! Func
//---- a type filled in for a case
union Some<T>(T, int);
interface IActor { void Act(); }
static class Users
{
    static int A(Some<string> some) => 3;
    static int B(Some<int> some) => 3; //! int
    static int C(Some<int?> some) => 3; //! int?
    static int D(Some<IActor> some) => 3; //! IActor
    static int E<T>(T one) { List<Some<T>> all = []; return all.Count; }
    static int F() => E<(int Low, int High)>((1, 6)); //! a tuple is no case
}
//---- what an enum does not have
enum Kind { Bat, Slime }
static class Kinds
{
    static int A(Kind kind) => (int)kind; //! the enum Kind has no numbers
    static Kind C(Kind kind) => kind + 1; //! +
    static void D(Kind kind) { kind++; } //! number
    static int E(Kind kind) => kind; //! Kind
    static Kind F() => 0; //! int
    static bool G(Kind kind) => kind == 0; //! ==
    static Kind H(Kind kind) => kind | Kind.Bat; //! |
}
//---- the same name twice in an enum
enum Kind { Bat, Slime, Bat } //! Bat
//---- what an interface is asked
interface IActor { void Act(); }
class Bat : IActor { public void Act() { } public int Hp = 3; }
static class Actors
{
    static int A(IActor actor) => actor.Hp; //! Hp
    static bool B(IActor actor) => actor is Bat; //! union
    static Bat C(IActor actor) => actor; //! IActor
    static int D(IActor actor) => actor switch { Bat => 1, _ => 2 }; //! switch
}
//---- an interface that is not implemented
interface IActor { void Act(); }
class Bat { public void Act() { } }
static class Actors { static IActor A(Bat bat) => bat; } //! Bat
//---- a value of a T
interface IActor { void Act(); }
class Box<T>
{
    public required T One;
    public bool A(T other) => One == other; //! compared
    public string B() => $"{One}"; //! T
    public bool C() => One is int; //! union
    public int D() => One.Count; //! Count
    public void E() => One.Act(); //! Act
    public T F() => new T { }; //! T
    public T G() => null; //! null
    public T H() => 3; //! T
    public int I() => One switch { _ => 3 }; //! switch
}
//---- statics in a type with types to fill in
class Box<T>
{
    static int count = 0; //! static class
    const int Most = 3; //! static class
    static readonly List<int> All = []; //! static class
}
//---- a method of an interface with types to fill in, and with a value for a parameter
interface IActor
{
    void Act<T>(T one); //! type
    void Move(int by = 3); //! value
}
//---- a class that implements a method with types to fill in
interface IActor { void Act<T>(T one); } //! type
class Bat : IActor { public void Act<T>(T one) { } }
class Slime : IActor { public void Act(int one) { } }
//---- types that grow without an end
static class Deep { public static int Count<T>(T one, int depth) => depth == 0 ? 0 : Count<List<T>>([one], depth - 1); } //! end
class Tree<T> { List<Tree<List<T>>> all = []; } //! end
interface IStep<T> { void Go(IStep<List<T>> next); } //! end
class Step<T> : IStep<T> { public void Go(IStep<List<T>> next) { } }
interface IWay<T> { void Go(List<IWay<Pair<T>>> all); } //! end
record struct Pair<T>(T One, int Two);
//---- the same in steps that are each too long for a name
class Eight<A, B, C, D, E, F, G, H> { }
static class Deep
{
    static Eight<T, T, T, T, T, T, T, T> Up<T>(T one) => new Eight<T, T, T, T, T, T, T, T> { };
    public static Eight<Eight<T, T, T, T, T, T, T, T>, T, T, T, T, T, T, T> Far<T>(T one) => Deep.Turn(Up(Up(Up(Up(one)))), one);
    static Eight<Eight<T, T, T, T, T, T, T, T>, T, T, T, T, T, T, T> Turn<A, T>(A far, T one) => new Eight<Eight<T, T, T, T, T, T, T, T>, T, T, T, T, T, T, T> { };
    static int Count<T>(T one, int depth) => depth == 0 ? 0 : Count(Up(Up(Up(Up(one)))), depth - 1); //! end
    static int First<T>(T one, int depth) => Second(Up(Up(Up(Up((one, one))))), depth); //! end
    static int Second<T>(T one, int depth) => depth == 0 ? 0 : First(one, depth - 1);
    public static Step<Eight<T, T, T, T, T, T, T, T>> Next<T>(T one) => new Step<Eight<T, T, T, T, T, T, T, T>> { One = Up(one) }; //! end
}
interface IStep { void Go(); }
class Step<T> : IStep
{
    public required T One;
    public void Go() { _ = Deep.Next(Deep.Far(Deep.Far(Deep.Far(Deep.Far(One))))); } //! end //! end
}
//---- types with names of eight times the length in each step, and too long in the last
class Eight<A, B, C, D, E, F, G, H> { }
class C1<T> { public C2<Eight<T, T, T, T, T, T, T, T>>? Next = null; }
class C2<T> { public C3<Eight<T, T, T, T, T, T, T, T>>? Next = null; }
class C3<T> { public C4<Eight<T, T, T, T, T, T, T, T>>? Next = null; }
class C4<T> { public C5<Eight<T, T, T, T, T, T, T, T>>? Next = null; }
class C5<T> { }
static class Steps
{
    static int Good(C2<int> one) => one.Next == null ? 0 : 1;
    static int Bad(C1<int> one) => one.Next == null ? 0 : 1; //! no C5<...>?: it would have more than 4096 types in its name
    static int Get(int x) => F1<int>(x);
    static int F1<T>(int x) => F2<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F2<T>(int x) => F3<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F3<T>(int x) => F4<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F4<T>(int x) => x;
}
//---- the same with what stands for the T of a method
class Eight<A, B, C, D, E, F, G, H> { }
static class Steps
{
    static int Get(int x) => F1<int>(x); //! no Eight<...>: it would have more than 4096 types in its name
    static int F1<T>(int x) => F2<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F2<T>(int x) => F3<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F3<T>(int x) => F4<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F4<T>(int x) => F5<Eight<T, T, T, T, T, T, T, T>>(x);
    static int F5<T>(int x) => x;
}
static class Pairs
{
    static int Get(int x) => F1<int>(x); //! no (...): it would have more than 4096 types in its name
    static int F1<T>(int x) => F2<(T A, T B, T C, T D, T E, T F, T G, T H)>(x);
    static int F2<T>(int x) => F3<(T A, T B, T C, T D, T E, T F, T G, T H)>(x);
    static int F3<T>(int x) => F4<(T A, T B, T C, T D, T E, T F, T G, T H)>(x);
    static int F4<T>(int x) => F5<(T A, T B, T C, T D, T E, T F, T G, T H)>(x);
    static int F5<T>(int x) => x;
}
//---- the longest name there may be, in a list. A HashSet has a Dictionary<T, bool> in it, with one more
class P<A, B> { }
static class Steps
{
    static int Good(int x) => D1<int>(x);
    static int D1<T>(int x) => D2<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D2<T>(int x) => D3<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D3<T>(int x) => D4<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D4<T>(int x) => D5<P<P<T, T>, P<T, T>>>(x);
    static int D5<T>(int x)
    {
        List<T> all = [];
        return all.Count;
    }
}
static class Sets
{
    static int Bad(int x) => D1<int>(x); //! no Dictionary<...>: it would have more than 4096 types in its name
    static int D1<T>(int x) => D2<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D2<T>(int x) => D3<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D3<T>(int x) => D4<P<P<P<T, T>, P<T, T>>, P<P<T, T>, P<T, T>>>>(x);
    static int D4<T>(int x) => D5<P<P<T, T>, P<T, T>>>(x);
    static int D5<T>(int x)
    {
        HashSet<T> all = [];
        return x;
    }
}
//---- a type with too long a name becomes no other type, also in a method that nobody calls
class Eight<A, B, C, D, E, F, G, H> { }
interface IShape { }
union Either(int, string);
static class Steps
{
    static Eight<T, T, T, T, T, T, T, T> Up<T>(T one) => new Eight<T, T, T, T, T, T, T, T> { };
    static int Take(int number) => number;
    static int Get<T>(T one, bool isLate, List<int> numbers)
    {
        var long4 = Up(Up(Up(Up(one))));
        var long5 = Up(long4);
        long5 = isLate ? Up(long4) : long5;
        long5 = long4; //! no Eight<...>: it would have more than 4096 types in its name
        int number = long5; //! this is an Eight<...>, not an int
        string? name = long5; //! this is an Eight<...>, not a string?
        IShape shape = long5; //! this is an Eight<...>, not an IShape
        Either either = long5; //! this is an Eight<...>, not an Either
        if (long5) return 1; //! this is an Eight<...>, not a bool
        long5 = 1; //! this is an int, not an Eight<...>
        numbers.Add(long5); //! this is an Eight<...>, not an int
        numbers = [long5]; //! this is an Eight<...>, not an int
        var found = Take(long5); //! this is an Eight<...>, not an int
        var pair = (1L, long5);
        pair = (2, long5);
        (long A, int B) other = pair; //! no (...): it would have more than 4096 types in its name
        return long5; //! this is an Eight<...>, not an int
    }
}
//---- types as deep in a name as in a file, and one deeper. A ? is no type of its own there
static class Steps
{
    static int Good(int x) => D1<int>(x);
    static int Bad(int x) => D1<List<int>>(x); //! no List<...>?: it would have more than 4096 types in its name, or types more than 200 deep in each other
    static int D1<T>(int x) => D2<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D2<T>(int x) => D3<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D3<T>(int x) => D4<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D4<T>(int x) => D5<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D5<T>(int x) => D6<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D6<T>(int x) => D7<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D7<T>(int x) => D8<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D8<T>(int x) => D9<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D9<T>(int x) => D10<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D10<T>(int x) => D11<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D11<T>(int x) => D12<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D12<T>(int x) => D13<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D13<T>(int x) => D14<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D14<T>(int x) => D15<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D15<T>(int x) => D16<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D16<T>(int x) => D17<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D17<T>(int x) => D18<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D18<T>(int x) => D19<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D19<T>(int x) => D20<List<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>?>(x);
    static int D20<T>(int x) => E<List<List<List<List<List<List<List<List<List<T>?>?>?>?>?>?>?>?>?>(x);
    static int E<T>(int x) => x;
}
//---- a value that holds itself is asked what is in it
record struct Loop(int X, Loop Next) //! would have a Loop in it
{
    public static readonly Loop First = new Loop(1, First); //! needs its own value
}
static class Asks
{
    static List<Loop> all = [Loop.First];
    static string Text(Loop a) => $"{a}";
    static bool Same(Loop a, Loop b) => a == b;
}
//---- throw in what a field, a static and a const begin with
class Bat
{
    public int Hp = Rules.IsHard ? 3 : throw new Exception("too easy"); //! throw
    static int count = Rules.IsHard ? throw new Exception("too hard") : 3; //! throw
}
static class Rules
{
    public const bool IsHard = true;
    const int Lives = IsHard ? 3 : throw new Exception("too easy"); //! throw
    static readonly List<int> Scores = [IsHard ? 3 : throw new Exception("too easy")]; //! throw
}
//---- as much as the fields of an object may hold, and one more
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
class Room
{
    const int Many = 512;
    static int rooms = 0;
    public Most? A0 = null; public Most? A1 = null; public Most? A2 = null; public Most? A3 = null; public Most? A4 = null; public Most? A5 = null; public Most? A6 = null; public Most? A7 = null; public Most? A8 = null; public Most? A9 = null; public Most? A10 = null; public Most? A11 = null; public Most? A12 = null; public Most? A13 = null; public Most? A14 = null; public Most? A15 = null;
    public Most? A16 = null; public Most? A17 = null; public Most? A18 = null; public Most? A19 = null; public Most? A20 = null; public Most? A21 = null; public Most? A22 = null; public Most? A23 = null; public Most? A24 = null; public Most? A25 = null; public Most? A26 = null; public Most? A27 = null; public Most? A28 = null; public Most? A29 = null; public Most? A30 = null; public Most? A31 = null;
    public Most? A32 = null; public Most? A33 = null; public Most? A34 = null; public Most? A35 = null; public Most? A36 = null; public Most? A37 = null; public Most? A38 = null; public Most? A39 = null; public Most? A40 = null; public Most? A41 = null; public Most? A42 = null; public Most? A43 = null; public Most? A44 = null; public Most? A45 = null; public Most? A46 = null; public Most? A47 = null;
    public Most? A48 = null; public Most? A49 = null; public Most? A50 = null; public Most? A51 = null; public Most? A52 = null; public Most? A53 = null; public Most? A54 = null; public Most? A55 = null; public Most? A56 = null; public Most? A57 = null; public Most? A58 = null; public Most? A59 = null; public Most? A60 = null; public Most? A61 = null; public Most? A62 = null; public Most? A63 = null;
    public Most? A64 = null; public Most? A65 = null; public Most? A66 = null; public Most? A67 = null; public Most? A68 = null; public Most? A69 = null; public Most? A70 = null; public Most? A71 = null; public Most? A72 = null; public Most? A73 = null; public Most? A74 = null; public Most? A75 = null; public Most? A76 = null; public Most? A77 = null; public Most? A78 = null; public Most? A79 = null;
    public Most? A80 = null; public Most? A81 = null; public Most? A82 = null; public Most? A83 = null; public Most? A84 = null; public Most? A85 = null; public Most? A86 = null; public Most? A87 = null; public Most? A88 = null; public Most? A89 = null; public Most? A90 = null; public Most? A91 = null; public Most? A92 = null; public Most? A93 = null; public Most? A94 = null; public Most? A95 = null;
    public Most? A96 = null; public Most? A97 = null; public Most? A98 = null; public Most? A99 = null; public Most? A100 = null; public Most? A101 = null; public Most? A102 = null; public Most? A103 = null; public Most? A104 = null; public Most? A105 = null; public Most? A106 = null; public Most? A107 = null; public Most? A108 = null; public Most? A109 = null; public Most? A110 = null; public Most? A111 = null;
    public Most? A112 = null; public Most? A113 = null; public Most? A114 = null; public Most? A115 = null; public Most? A116 = null; public Most? A117 = null; public Most? A118 = null; public Most? A119 = null; public Most? A120 = null; public Most? A121 = null; public Most? A122 = null; public Most? A123 = null; public Most? A124 = null; public Most? A125 = null; public Most? A126 = null; public Most? A127 = null;
    public Most? A128 = null; public Most? A129 = null; public Most? A130 = null; public Most? A131 = null; public Most? A132 = null; public Most? A133 = null; public Most? A134 = null; public Most? A135 = null; public Most? A136 = null; public Most? A137 = null; public Most? A138 = null; public Most? A139 = null; public Most? A140 = null; public Most? A141 = null; public Most? A142 = null; public Most? A143 = null;
    public Most? A144 = null; public Most? A145 = null; public Most? A146 = null; public Most? A147 = null; public Most? A148 = null; public Most? A149 = null; public Most? A150 = null; public Most? A151 = null; public Most? A152 = null; public Most? A153 = null; public Most? A154 = null; public Most? A155 = null; public Most? A156 = null; public Most? A157 = null; public Most? A158 = null; public Most? A159 = null;
    public Most? A160 = null; public Most? A161 = null; public Most? A162 = null; public Most? A163 = null; public Most? A164 = null; public Most? A165 = null; public Most? A166 = null; public Most? A167 = null; public Most? A168 = null; public Most? A169 = null; public Most? A170 = null; public Most? A171 = null; public Most? A172 = null; public Most? A173 = null; public Most? A174 = null; public Most? A175 = null;
    public Most? A176 = null; public Most? A177 = null; public Most? A178 = null; public Most? A179 = null; public Most? A180 = null; public Most? A181 = null; public Most? A182 = null; public Most? A183 = null; public Most? A184 = null; public Most? A185 = null; public Most? A186 = null; public Most? A187 = null; public Most? A188 = null; public Most? A189 = null; public Most? A190 = null; public Most? A191 = null;
    public Most? A192 = null; public Most? A193 = null; public Most? A194 = null; public Most? A195 = null; public Most? A196 = null; public Most? A197 = null; public Most? A198 = null; public Most? A199 = null; public Most? A200 = null; public Most? A201 = null; public Most? A202 = null; public Most? A203 = null; public Most? A204 = null; public Most? A205 = null; public Most? A206 = null; public Most? A207 = null;
    public Most? A208 = null; public Most? A209 = null; public Most? A210 = null; public Most? A211 = null; public Most? A212 = null; public Most? A213 = null; public Most? A214 = null; public Most? A215 = null; public Most? A216 = null; public Most? A217 = null; public Most? A218 = null; public Most? A219 = null; public Most? A220 = null; public Most? A221 = null; public Most? A222 = null; public Most? A223 = null;
    public Most? A224 = null; public Most? A225 = null; public Most? A226 = null; public Most? A227 = null; public Most? A228 = null; public Most? A229 = null; public Most? A230 = null; public Most? A231 = null; public Most? A232 = null; public Most? A233 = null; public Most? A234 = null; public Most? A235 = null; public Most? A236 = null; public Most? A237 = null; public Most? A238 = null; public Most? A239 = null;
    public Most? A240 = null; public Most? A241 = null; public Most? A242 = null; public Most? A243 = null; public Most? A244 = null; public Most? A245 = null; public Most? A246 = null; public Most? A247 = null; public Most? A248 = null; public Most? A249 = null; public Most? A250 = null; public Most? A251 = null; public Most? A252 = null; public Most? A253 = null; public Most? A254 = null; public Most? A255 = null;
    public Most? A256 = null; public Most? A257 = null; public Most? A258 = null; public Most? A259 = null; public Most? A260 = null; public Most? A261 = null; public Most? A262 = null; public Most? A263 = null; public Most? A264 = null; public Most? A265 = null; public Most? A266 = null; public Most? A267 = null; public Most? A268 = null; public Most? A269 = null; public Most? A270 = null; public Most? A271 = null;
    public Most? A272 = null; public Most? A273 = null; public Most? A274 = null; public Most? A275 = null; public Most? A276 = null; public Most? A277 = null; public Most? A278 = null; public Most? A279 = null; public Most? A280 = null; public Most? A281 = null; public Most? A282 = null; public Most? A283 = null; public Most? A284 = null; public Most? A285 = null; public Most? A286 = null; public Most? A287 = null;
    public Most? A288 = null; public Most? A289 = null; public Most? A290 = null; public Most? A291 = null; public Most? A292 = null; public Most? A293 = null; public Most? A294 = null; public Most? A295 = null; public Most? A296 = null; public Most? A297 = null; public Most? A298 = null; public Most? A299 = null; public Most? A300 = null; public Most? A301 = null; public Most? A302 = null; public Most? A303 = null;
    public Most? A304 = null; public Most? A305 = null; public Most? A306 = null; public Most? A307 = null; public Most? A308 = null; public Most? A309 = null; public Most? A310 = null; public Most? A311 = null; public Most? A312 = null; public Most? A313 = null; public Most? A314 = null; public Most? A315 = null; public Most? A316 = null; public Most? A317 = null; public Most? A318 = null; public Most? A319 = null;
    public Most? A320 = null; public Most? A321 = null; public Most? A322 = null; public Most? A323 = null; public Most? A324 = null; public Most? A325 = null; public Most? A326 = null; public Most? A327 = null; public Most? A328 = null; public Most? A329 = null; public Most? A330 = null; public Most? A331 = null; public Most? A332 = null; public Most? A333 = null; public Most? A334 = null; public Most? A335 = null;
    public Most? A336 = null; public Most? A337 = null; public Most? A338 = null; public Most? A339 = null; public Most? A340 = null; public Most? A341 = null; public Most? A342 = null; public Most? A343 = null; public Most? A344 = null; public Most? A345 = null; public Most? A346 = null; public Most? A347 = null; public Most? A348 = null; public Most? A349 = null; public Most? A350 = null; public Most? A351 = null;
    public Most? A352 = null; public Most? A353 = null; public Most? A354 = null; public Most? A355 = null; public Most? A356 = null; public Most? A357 = null; public Most? A358 = null; public Most? A359 = null; public Most? A360 = null; public Most? A361 = null; public Most? A362 = null; public Most? A363 = null; public Most? A364 = null; public Most? A365 = null; public Most? A366 = null; public Most? A367 = null;
    public Most? A368 = null; public Most? A369 = null; public Most? A370 = null; public Most? A371 = null; public Most? A372 = null; public Most? A373 = null; public Most? A374 = null; public Most? A375 = null; public Most? A376 = null; public Most? A377 = null; public Most? A378 = null; public Most? A379 = null; public Most? A380 = null; public Most? A381 = null; public Most? A382 = null; public Most? A383 = null;
    public Most? A384 = null; public Most? A385 = null; public Most? A386 = null; public Most? A387 = null; public Most? A388 = null; public Most? A389 = null; public Most? A390 = null; public Most? A391 = null; public Most? A392 = null; public Most? A393 = null; public Most? A394 = null; public Most? A395 = null; public Most? A396 = null; public Most? A397 = null; public Most? A398 = null; public Most? A399 = null;
    public Most? A400 = null; public Most? A401 = null; public Most? A402 = null; public Most? A403 = null; public Most? A404 = null; public Most? A405 = null; public Most? A406 = null; public Most? A407 = null; public Most? A408 = null; public Most? A409 = null; public Most? A410 = null; public Most? A411 = null; public Most? A412 = null; public Most? A413 = null; public Most? A414 = null; public Most? A415 = null;
    public Most? A416 = null; public Most? A417 = null; public Most? A418 = null; public Most? A419 = null; public Most? A420 = null; public Most? A421 = null; public Most? A422 = null; public Most? A423 = null; public Most? A424 = null; public Most? A425 = null; public Most? A426 = null; public Most? A427 = null; public Most? A428 = null; public Most? A429 = null; public Most? A430 = null; public Most? A431 = null;
    public Most? A432 = null; public Most? A433 = null; public Most? A434 = null; public Most? A435 = null; public Most? A436 = null; public Most? A437 = null; public Most? A438 = null; public Most? A439 = null; public Most? A440 = null; public Most? A441 = null; public Most? A442 = null; public Most? A443 = null; public Most? A444 = null; public Most? A445 = null; public Most? A446 = null; public Most? A447 = null;
    public Most? A448 = null; public Most? A449 = null; public Most? A450 = null; public Most? A451 = null; public Most? A452 = null; public Most? A453 = null; public Most? A454 = null; public Most? A455 = null; public Most? A456 = null; public Most? A457 = null; public Most? A458 = null; public Most? A459 = null; public Most? A460 = null; public Most? A461 = null; public Most? A462 = null; public Most? A463 = null;
    public Most? A464 = null; public Most? A465 = null; public Most? A466 = null; public Most? A467 = null; public Most? A468 = null; public Most? A469 = null; public Most? A470 = null; public Most? A471 = null; public Most? A472 = null; public Most? A473 = null; public Most? A474 = null; public Most? A475 = null; public Most? A476 = null; public Most? A477 = null; public Most? A478 = null; public Most? A479 = null;
    public Most? A480 = null; public Most? A481 = null; public Most? A482 = null; public Most? A483 = null; public Most? A484 = null; public Most? A485 = null; public Most? A486 = null; public Most? A487 = null; public Most? A488 = null; public Most? A489 = null; public Most? A490 = null; public Most? A491 = null; public Most? A492 = null; public Most? A493 = null; public Most? A494 = null; public Most? A495 = null;
    public Most? A496 = null; public Most? A497 = null; public Most? A498 = null; public Most? A499 = null; public Most? A500 = null; public Most? A501 = null; public Most? A502 = null; public Most? A503 = null; public Most? A504 = null; public Most? A505 = null; public Most? A506 = null; public Most? A507 = null; public Most? A508 = null; public Most? A509 = null; public Most? A510 = null; public Most? A511 = null;
}
class Hall
{
    public Most? A0 = null; public Most? A1 = null; public Most? A2 = null; public Most? A3 = null; public Most? A4 = null; public Most? A5 = null; public Most? A6 = null; public Most? A7 = null; public Most? A8 = null; public Most? A9 = null; public Most? A10 = null; public Most? A11 = null; public Most? A12 = null; public Most? A13 = null; public Most? A14 = null; public Most? A15 = null;
    public Most? A16 = null; public Most? A17 = null; public Most? A18 = null; public Most? A19 = null; public Most? A20 = null; public Most? A21 = null; public Most? A22 = null; public Most? A23 = null; public Most? A24 = null; public Most? A25 = null; public Most? A26 = null; public Most? A27 = null; public Most? A28 = null; public Most? A29 = null; public Most? A30 = null; public Most? A31 = null;
    public Most? A32 = null; public Most? A33 = null; public Most? A34 = null; public Most? A35 = null; public Most? A36 = null; public Most? A37 = null; public Most? A38 = null; public Most? A39 = null; public Most? A40 = null; public Most? A41 = null; public Most? A42 = null; public Most? A43 = null; public Most? A44 = null; public Most? A45 = null; public Most? A46 = null; public Most? A47 = null;
    public Most? A48 = null; public Most? A49 = null; public Most? A50 = null; public Most? A51 = null; public Most? A52 = null; public Most? A53 = null; public Most? A54 = null; public Most? A55 = null; public Most? A56 = null; public Most? A57 = null; public Most? A58 = null; public Most? A59 = null; public Most? A60 = null; public Most? A61 = null; public Most? A62 = null; public Most? A63 = null;
    public Most? A64 = null; public Most? A65 = null; public Most? A66 = null; public Most? A67 = null; public Most? A68 = null; public Most? A69 = null; public Most? A70 = null; public Most? A71 = null; public Most? A72 = null; public Most? A73 = null; public Most? A74 = null; public Most? A75 = null; public Most? A76 = null; public Most? A77 = null; public Most? A78 = null; public Most? A79 = null;
    public Most? A80 = null; public Most? A81 = null; public Most? A82 = null; public Most? A83 = null; public Most? A84 = null; public Most? A85 = null; public Most? A86 = null; public Most? A87 = null; public Most? A88 = null; public Most? A89 = null; public Most? A90 = null; public Most? A91 = null; public Most? A92 = null; public Most? A93 = null; public Most? A94 = null; public Most? A95 = null;
    public Most? A96 = null; public Most? A97 = null; public Most? A98 = null; public Most? A99 = null; public Most? A100 = null; public Most? A101 = null; public Most? A102 = null; public Most? A103 = null; public Most? A104 = null; public Most? A105 = null; public Most? A106 = null; public Most? A107 = null; public Most? A108 = null; public Most? A109 = null; public Most? A110 = null; public Most? A111 = null;
    public Most? A112 = null; public Most? A113 = null; public Most? A114 = null; public Most? A115 = null; public Most? A116 = null; public Most? A117 = null; public Most? A118 = null; public Most? A119 = null; public Most? A120 = null; public Most? A121 = null; public Most? A122 = null; public Most? A123 = null; public Most? A124 = null; public Most? A125 = null; public Most? A126 = null; public Most? A127 = null;
    public Most? A128 = null; public Most? A129 = null; public Most? A130 = null; public Most? A131 = null; public Most? A132 = null; public Most? A133 = null; public Most? A134 = null; public Most? A135 = null; public Most? A136 = null; public Most? A137 = null; public Most? A138 = null; public Most? A139 = null; public Most? A140 = null; public Most? A141 = null; public Most? A142 = null; public Most? A143 = null;
    public Most? A144 = null; public Most? A145 = null; public Most? A146 = null; public Most? A147 = null; public Most? A148 = null; public Most? A149 = null; public Most? A150 = null; public Most? A151 = null; public Most? A152 = null; public Most? A153 = null; public Most? A154 = null; public Most? A155 = null; public Most? A156 = null; public Most? A157 = null; public Most? A158 = null; public Most? A159 = null;
    public Most? A160 = null; public Most? A161 = null; public Most? A162 = null; public Most? A163 = null; public Most? A164 = null; public Most? A165 = null; public Most? A166 = null; public Most? A167 = null; public Most? A168 = null; public Most? A169 = null; public Most? A170 = null; public Most? A171 = null; public Most? A172 = null; public Most? A173 = null; public Most? A174 = null; public Most? A175 = null;
    public Most? A176 = null; public Most? A177 = null; public Most? A178 = null; public Most? A179 = null; public Most? A180 = null; public Most? A181 = null; public Most? A182 = null; public Most? A183 = null; public Most? A184 = null; public Most? A185 = null; public Most? A186 = null; public Most? A187 = null; public Most? A188 = null; public Most? A189 = null; public Most? A190 = null; public Most? A191 = null;
    public Most? A192 = null; public Most? A193 = null; public Most? A194 = null; public Most? A195 = null; public Most? A196 = null; public Most? A197 = null; public Most? A198 = null; public Most? A199 = null; public Most? A200 = null; public Most? A201 = null; public Most? A202 = null; public Most? A203 = null; public Most? A204 = null; public Most? A205 = null; public Most? A206 = null; public Most? A207 = null;
    public Most? A208 = null; public Most? A209 = null; public Most? A210 = null; public Most? A211 = null; public Most? A212 = null; public Most? A213 = null; public Most? A214 = null; public Most? A215 = null; public Most? A216 = null; public Most? A217 = null; public Most? A218 = null; public Most? A219 = null; public Most? A220 = null; public Most? A221 = null; public Most? A222 = null; public Most? A223 = null;
    public Most? A224 = null; public Most? A225 = null; public Most? A226 = null; public Most? A227 = null; public Most? A228 = null; public Most? A229 = null; public Most? A230 = null; public Most? A231 = null; public Most? A232 = null; public Most? A233 = null; public Most? A234 = null; public Most? A235 = null; public Most? A236 = null; public Most? A237 = null; public Most? A238 = null; public Most? A239 = null;
    public Most? A240 = null; public Most? A241 = null; public Most? A242 = null; public Most? A243 = null; public Most? A244 = null; public Most? A245 = null; public Most? A246 = null; public Most? A247 = null; public Most? A248 = null; public Most? A249 = null; public Most? A250 = null; public Most? A251 = null; public Most? A252 = null; public Most? A253 = null; public Most? A254 = null; public Most? A255 = null;
    public Most? A256 = null; public Most? A257 = null; public Most? A258 = null; public Most? A259 = null; public Most? A260 = null; public Most? A261 = null; public Most? A262 = null; public Most? A263 = null; public Most? A264 = null; public Most? A265 = null; public Most? A266 = null; public Most? A267 = null; public Most? A268 = null; public Most? A269 = null; public Most? A270 = null; public Most? A271 = null;
    public Most? A272 = null; public Most? A273 = null; public Most? A274 = null; public Most? A275 = null; public Most? A276 = null; public Most? A277 = null; public Most? A278 = null; public Most? A279 = null; public Most? A280 = null; public Most? A281 = null; public Most? A282 = null; public Most? A283 = null; public Most? A284 = null; public Most? A285 = null; public Most? A286 = null; public Most? A287 = null;
    public Most? A288 = null; public Most? A289 = null; public Most? A290 = null; public Most? A291 = null; public Most? A292 = null; public Most? A293 = null; public Most? A294 = null; public Most? A295 = null; public Most? A296 = null; public Most? A297 = null; public Most? A298 = null; public Most? A299 = null; public Most? A300 = null; public Most? A301 = null; public Most? A302 = null; public Most? A303 = null;
    public Most? A304 = null; public Most? A305 = null; public Most? A306 = null; public Most? A307 = null; public Most? A308 = null; public Most? A309 = null; public Most? A310 = null; public Most? A311 = null; public Most? A312 = null; public Most? A313 = null; public Most? A314 = null; public Most? A315 = null; public Most? A316 = null; public Most? A317 = null; public Most? A318 = null; public Most? A319 = null;
    public Most? A320 = null; public Most? A321 = null; public Most? A322 = null; public Most? A323 = null; public Most? A324 = null; public Most? A325 = null; public Most? A326 = null; public Most? A327 = null; public Most? A328 = null; public Most? A329 = null; public Most? A330 = null; public Most? A331 = null; public Most? A332 = null; public Most? A333 = null; public Most? A334 = null; public Most? A335 = null;
    public Most? A336 = null; public Most? A337 = null; public Most? A338 = null; public Most? A339 = null; public Most? A340 = null; public Most? A341 = null; public Most? A342 = null; public Most? A343 = null; public Most? A344 = null; public Most? A345 = null; public Most? A346 = null; public Most? A347 = null; public Most? A348 = null; public Most? A349 = null; public Most? A350 = null; public Most? A351 = null;
    public Most? A352 = null; public Most? A353 = null; public Most? A354 = null; public Most? A355 = null; public Most? A356 = null; public Most? A357 = null; public Most? A358 = null; public Most? A359 = null; public Most? A360 = null; public Most? A361 = null; public Most? A362 = null; public Most? A363 = null; public Most? A364 = null; public Most? A365 = null; public Most? A366 = null; public Most? A367 = null;
    public Most? A368 = null; public Most? A369 = null; public Most? A370 = null; public Most? A371 = null; public Most? A372 = null; public Most? A373 = null; public Most? A374 = null; public Most? A375 = null; public Most? A376 = null; public Most? A377 = null; public Most? A378 = null; public Most? A379 = null; public Most? A380 = null; public Most? A381 = null; public Most? A382 = null; public Most? A383 = null;
    public Most? A384 = null; public Most? A385 = null; public Most? A386 = null; public Most? A387 = null; public Most? A388 = null; public Most? A389 = null; public Most? A390 = null; public Most? A391 = null; public Most? A392 = null; public Most? A393 = null; public Most? A394 = null; public Most? A395 = null; public Most? A396 = null; public Most? A397 = null; public Most? A398 = null; public Most? A399 = null;
    public Most? A400 = null; public Most? A401 = null; public Most? A402 = null; public Most? A403 = null; public Most? A404 = null; public Most? A405 = null; public Most? A406 = null; public Most? A407 = null; public Most? A408 = null; public Most? A409 = null; public Most? A410 = null; public Most? A411 = null; public Most? A412 = null; public Most? A413 = null; public Most? A414 = null; public Most? A415 = null;
    public Most? A416 = null; public Most? A417 = null; public Most? A418 = null; public Most? A419 = null; public Most? A420 = null; public Most? A421 = null; public Most? A422 = null; public Most? A423 = null; public Most? A424 = null; public Most? A425 = null; public Most? A426 = null; public Most? A427 = null; public Most? A428 = null; public Most? A429 = null; public Most? A430 = null; public Most? A431 = null;
    public Most? A432 = null; public Most? A433 = null; public Most? A434 = null; public Most? A435 = null; public Most? A436 = null; public Most? A437 = null; public Most? A438 = null; public Most? A439 = null; public Most? A440 = null; public Most? A441 = null; public Most? A442 = null; public Most? A443 = null; public Most? A444 = null; public Most? A445 = null; public Most? A446 = null; public Most? A447 = null;
    public Most? A448 = null; public Most? A449 = null; public Most? A450 = null; public Most? A451 = null; public Most? A452 = null; public Most? A453 = null; public Most? A454 = null; public Most? A455 = null; public Most? A456 = null; public Most? A457 = null; public Most? A458 = null; public Most? A459 = null; public Most? A460 = null; public Most? A461 = null; public Most? A462 = null; public Most? A463 = null;
    public Most? A464 = null; public Most? A465 = null; public Most? A466 = null; public Most? A467 = null; public Most? A468 = null; public Most? A469 = null; public Most? A470 = null; public Most? A471 = null; public Most? A472 = null; public Most? A473 = null; public Most? A474 = null; public Most? A475 = null; public Most? A476 = null; public Most? A477 = null; public Most? A478 = null; public Most? A479 = null;
    public Most? A480 = null; public Most? A481 = null; public Most? A482 = null; public Most? A483 = null; public Most? A484 = null; public Most? A485 = null; public Most? A486 = null; public Most? A487 = null; public Most? A488 = null; public Most? A489 = null; public Most? A490 = null; public Most? A491 = null; public Most? A492 = null; public Most? A493 = null; public Most? A494 = null; public Most? A495 = null;
    public Most? A496 = null; public Most? A497 = null; public Most? A498 = null; public Most? A499 = null; public Most? A500 = null; public Most? A501 = null; public Most? A502 = null; public Most? A503 = null; public Most? A504 = null; public Most? A505 = null; public Most? A506 = null; public Most? A507 = null; public Most? A508 = null; public Most? A509 = null; public Most? A510 = null; public Most? A511 = null;
    string b = ""; //! the fields of an object hold more than 2097152 values
    int c = 1;
}
class Around { public required Room A; public required Hall? B; }
//---- a field with a T in it counts like the largest value, whatever stands for the T
class Room<T>
{
    public required T A0; public required T A1; public required T A2; public required T A3; public required T A4; public required T A5; public required T A6; public required T A7; public required T A8; public required T A9; public required T A10; public required T A11; public required T A12; public required T A13; public required T A14; public required T A15;
    public required T A16; public required T A17; public required T A18; public required T A19; public required T A20; public required T A21; public required T A22; public required T A23; public required T A24; public required T A25; public required T A26; public required T A27; public required T A28; public required T A29; public required T A30; public required T A31;
    public required T A32; public required T A33; public required T A34; public required T A35; public required T A36; public required T A37; public required T A38; public required T A39; public required T A40; public required T A41; public required T A42; public required T A43; public required T A44; public required T A45; public required T A46; public required T A47;
    public required T A48; public required T A49; public required T A50; public required T A51; public required T A52; public required T A53; public required T A54; public required T A55; public required T A56; public required T A57; public required T A58; public required T A59; public required T A60; public required T A61; public required T A62; public required T A63;
    public required T A64; public required T A65; public required T A66; public required T A67; public required T A68; public required T A69; public required T A70; public required T A71; public required T A72; public required T A73; public required T A74; public required T A75; public required T A76; public required T A77; public required T A78; public required T A79;
    public required T A80; public required T A81; public required T A82; public required T A83; public required T A84; public required T A85; public required T A86; public required T A87; public required T A88; public required T A89; public required T A90; public required T A91; public required T A92; public required T A93; public required T A94; public required T A95;
    public required T A96; public required T A97; public required T A98; public required T A99; public required T A100; public required T A101; public required T A102; public required T A103; public required T A104; public required T A105; public required T A106; public required T A107; public required T A108; public required T A109; public required T A110; public required T A111;
    public required T A112; public required T A113; public required T A114; public required T A115; public required T A116; public required T A117; public required T A118; public required T A119; public required T A120; public required T A121; public required T A122; public required T A123; public required T A124; public required T A125; public required T A126; public required T A127;
    public required T A128; public required T A129; public required T A130; public required T A131; public required T A132; public required T A133; public required T A134; public required T A135; public required T A136; public required T A137; public required T A138; public required T A139; public required T A140; public required T A141; public required T A142; public required T A143;
    public required T A144; public required T A145; public required T A146; public required T A147; public required T A148; public required T A149; public required T A150; public required T A151; public required T A152; public required T A153; public required T A154; public required T A155; public required T A156; public required T A157; public required T A158; public required T A159;
    public required T A160; public required T A161; public required T A162; public required T A163; public required T A164; public required T A165; public required T A166; public required T A167; public required T A168; public required T A169; public required T A170; public required T A171; public required T A172; public required T A173; public required T A174; public required T A175;
    public required T A176; public required T A177; public required T A178; public required T A179; public required T A180; public required T A181; public required T A182; public required T A183; public required T A184; public required T A185; public required T A186; public required T A187; public required T A188; public required T A189; public required T A190; public required T A191;
    public required T A192; public required T A193; public required T A194; public required T A195; public required T A196; public required T A197; public required T A198; public required T A199; public required T A200; public required T A201; public required T A202; public required T A203; public required T A204; public required T A205; public required T A206; public required T A207;
    public required T A208; public required T A209; public required T A210; public required T A211; public required T A212; public required T A213; public required T A214; public required T A215; public required T A216; public required T A217; public required T A218; public required T A219; public required T A220; public required T A221; public required T A222; public required T A223;
    public required T A224; public required T A225; public required T A226; public required T A227; public required T A228; public required T A229; public required T A230; public required T A231; public required T A232; public required T A233; public required T A234; public required T A235; public required T A236; public required T A237; public required T A238; public required T A239;
    public required T A240; public required T A241; public required T A242; public required T A243; public required T A244; public required T A245; public required T A246; public required T A247; public required T A248; public required T A249; public required T A250; public required T A251; public required T A252; public required T A253; public required T A254; public required T A255;
    public required T A256; public required T A257; public required T A258; public required T A259; public required T A260; public required T A261; public required T A262; public required T A263; public required T A264; public required T A265; public required T A266; public required T A267; public required T A268; public required T A269; public required T A270; public required T A271;
    public required T A272; public required T A273; public required T A274; public required T A275; public required T A276; public required T A277; public required T A278; public required T A279; public required T A280; public required T A281; public required T A282; public required T A283; public required T A284; public required T A285; public required T A286; public required T A287;
    public required T A288; public required T A289; public required T A290; public required T A291; public required T A292; public required T A293; public required T A294; public required T A295; public required T A296; public required T A297; public required T A298; public required T A299; public required T A300; public required T A301; public required T A302; public required T A303;
    public required T A304; public required T A305; public required T A306; public required T A307; public required T A308; public required T A309; public required T A310; public required T A311; public required T A312; public required T A313; public required T A314; public required T A315; public required T A316; public required T A317; public required T A318; public required T A319;
    public required T A320; public required T A321; public required T A322; public required T A323; public required T A324; public required T A325; public required T A326; public required T A327; public required T A328; public required T A329; public required T A330; public required T A331; public required T A332; public required T A333; public required T A334; public required T A335;
    public required T A336; public required T A337; public required T A338; public required T A339; public required T A340; public required T A341; public required T A342; public required T A343; public required T A344; public required T A345; public required T A346; public required T A347; public required T A348; public required T A349; public required T A350; public required T A351;
    public required T A352; public required T A353; public required T A354; public required T A355; public required T A356; public required T A357; public required T A358; public required T A359; public required T A360; public required T A361; public required T A362; public required T A363; public required T A364; public required T A365; public required T A366; public required T A367;
    public required T A368; public required T A369; public required T A370; public required T A371; public required T A372; public required T A373; public required T A374; public required T A375; public required T A376; public required T A377; public required T A378; public required T A379; public required T A380; public required T A381; public required T A382; public required T A383;
    public required T A384; public required T A385; public required T A386; public required T A387; public required T A388; public required T A389; public required T A390; public required T A391; public required T A392; public required T A393; public required T A394; public required T A395; public required T A396; public required T A397; public required T A398; public required T A399;
    public required T A400; public required T A401; public required T A402; public required T A403; public required T A404; public required T A405; public required T A406; public required T A407; public required T A408; public required T A409; public required T A410; public required T A411; public required T A412; public required T A413; public required T A414; public required T A415;
    public required T A416; public required T A417; public required T A418; public required T A419; public required T A420; public required T A421; public required T A422; public required T A423; public required T A424; public required T A425; public required T A426; public required T A427; public required T A428; public required T A429; public required T A430; public required T A431;
    public required T A432; public required T A433; public required T A434; public required T A435; public required T A436; public required T A437; public required T A438; public required T A439; public required T A440; public required T A441; public required T A442; public required T A443; public required T A444; public required T A445; public required T A446; public required T A447;
    public required T A448; public required T A449; public required T A450; public required T A451; public required T A452; public required T A453; public required T A454; public required T A455; public required T A456; public required T A457; public required T A458; public required T A459; public required T A460; public required T A461; public required T A462; public required T A463;
    public required T A464; public required T A465; public required T A466; public required T A467; public required T A468; public required T A469; public required T A470; public required T A471; public required T A472; public required T A473; public required T A474; public required T A475; public required T A476; public required T A477; public required T A478; public required T A479;
    public required T A480; public required T A481; public required T A482; public required T A483; public required T A484; public required T A485; public required T A486; public required T A487; public required T A488; public required T A489; public required T A490; public required T A491; public required T A492; public required T A493; public required T A494; public required T A495;
    public required T A496; public required T A497; public required T A498; public required T A499; public required T A500; public required T A501; public required T A502; public required T A503; public required T A504; public required T A505; public required T A506; public required T A507; public required T A508; public required T A509; public required T A510; public required T A511;
}
class Hall<T>
{
    public required T A0; public required T A1; public required T A2; public required T A3; public required T A4; public required T A5; public required T A6; public required T A7; public required T A8; public required T A9; public required T A10; public required T A11; public required T A12; public required T A13; public required T A14; public required T A15;
    public required T A16; public required T A17; public required T A18; public required T A19; public required T A20; public required T A21; public required T A22; public required T A23; public required T A24; public required T A25; public required T A26; public required T A27; public required T A28; public required T A29; public required T A30; public required T A31;
    public required T A32; public required T A33; public required T A34; public required T A35; public required T A36; public required T A37; public required T A38; public required T A39; public required T A40; public required T A41; public required T A42; public required T A43; public required T A44; public required T A45; public required T A46; public required T A47;
    public required T A48; public required T A49; public required T A50; public required T A51; public required T A52; public required T A53; public required T A54; public required T A55; public required T A56; public required T A57; public required T A58; public required T A59; public required T A60; public required T A61; public required T A62; public required T A63;
    public required T A64; public required T A65; public required T A66; public required T A67; public required T A68; public required T A69; public required T A70; public required T A71; public required T A72; public required T A73; public required T A74; public required T A75; public required T A76; public required T A77; public required T A78; public required T A79;
    public required T A80; public required T A81; public required T A82; public required T A83; public required T A84; public required T A85; public required T A86; public required T A87; public required T A88; public required T A89; public required T A90; public required T A91; public required T A92; public required T A93; public required T A94; public required T A95;
    public required T A96; public required T A97; public required T A98; public required T A99; public required T A100; public required T A101; public required T A102; public required T A103; public required T A104; public required T A105; public required T A106; public required T A107; public required T A108; public required T A109; public required T A110; public required T A111;
    public required T A112; public required T A113; public required T A114; public required T A115; public required T A116; public required T A117; public required T A118; public required T A119; public required T A120; public required T A121; public required T A122; public required T A123; public required T A124; public required T A125; public required T A126; public required T A127;
    public required T A128; public required T A129; public required T A130; public required T A131; public required T A132; public required T A133; public required T A134; public required T A135; public required T A136; public required T A137; public required T A138; public required T A139; public required T A140; public required T A141; public required T A142; public required T A143;
    public required T A144; public required T A145; public required T A146; public required T A147; public required T A148; public required T A149; public required T A150; public required T A151; public required T A152; public required T A153; public required T A154; public required T A155; public required T A156; public required T A157; public required T A158; public required T A159;
    public required T A160; public required T A161; public required T A162; public required T A163; public required T A164; public required T A165; public required T A166; public required T A167; public required T A168; public required T A169; public required T A170; public required T A171; public required T A172; public required T A173; public required T A174; public required T A175;
    public required T A176; public required T A177; public required T A178; public required T A179; public required T A180; public required T A181; public required T A182; public required T A183; public required T A184; public required T A185; public required T A186; public required T A187; public required T A188; public required T A189; public required T A190; public required T A191;
    public required T A192; public required T A193; public required T A194; public required T A195; public required T A196; public required T A197; public required T A198; public required T A199; public required T A200; public required T A201; public required T A202; public required T A203; public required T A204; public required T A205; public required T A206; public required T A207;
    public required T A208; public required T A209; public required T A210; public required T A211; public required T A212; public required T A213; public required T A214; public required T A215; public required T A216; public required T A217; public required T A218; public required T A219; public required T A220; public required T A221; public required T A222; public required T A223;
    public required T A224; public required T A225; public required T A226; public required T A227; public required T A228; public required T A229; public required T A230; public required T A231; public required T A232; public required T A233; public required T A234; public required T A235; public required T A236; public required T A237; public required T A238; public required T A239;
    public required T A240; public required T A241; public required T A242; public required T A243; public required T A244; public required T A245; public required T A246; public required T A247; public required T A248; public required T A249; public required T A250; public required T A251; public required T A252; public required T A253; public required T A254; public required T A255;
    public required T A256; public required T A257; public required T A258; public required T A259; public required T A260; public required T A261; public required T A262; public required T A263; public required T A264; public required T A265; public required T A266; public required T A267; public required T A268; public required T A269; public required T A270; public required T A271;
    public required T A272; public required T A273; public required T A274; public required T A275; public required T A276; public required T A277; public required T A278; public required T A279; public required T A280; public required T A281; public required T A282; public required T A283; public required T A284; public required T A285; public required T A286; public required T A287;
    public required T A288; public required T A289; public required T A290; public required T A291; public required T A292; public required T A293; public required T A294; public required T A295; public required T A296; public required T A297; public required T A298; public required T A299; public required T A300; public required T A301; public required T A302; public required T A303;
    public required T A304; public required T A305; public required T A306; public required T A307; public required T A308; public required T A309; public required T A310; public required T A311; public required T A312; public required T A313; public required T A314; public required T A315; public required T A316; public required T A317; public required T A318; public required T A319;
    public required T A320; public required T A321; public required T A322; public required T A323; public required T A324; public required T A325; public required T A326; public required T A327; public required T A328; public required T A329; public required T A330; public required T A331; public required T A332; public required T A333; public required T A334; public required T A335;
    public required T A336; public required T A337; public required T A338; public required T A339; public required T A340; public required T A341; public required T A342; public required T A343; public required T A344; public required T A345; public required T A346; public required T A347; public required T A348; public required T A349; public required T A350; public required T A351;
    public required T A352; public required T A353; public required T A354; public required T A355; public required T A356; public required T A357; public required T A358; public required T A359; public required T A360; public required T A361; public required T A362; public required T A363; public required T A364; public required T A365; public required T A366; public required T A367;
    public required T A368; public required T A369; public required T A370; public required T A371; public required T A372; public required T A373; public required T A374; public required T A375; public required T A376; public required T A377; public required T A378; public required T A379; public required T A380; public required T A381; public required T A382; public required T A383;
    public required T A384; public required T A385; public required T A386; public required T A387; public required T A388; public required T A389; public required T A390; public required T A391; public required T A392; public required T A393; public required T A394; public required T A395; public required T A396; public required T A397; public required T A398; public required T A399;
    public required T A400; public required T A401; public required T A402; public required T A403; public required T A404; public required T A405; public required T A406; public required T A407; public required T A408; public required T A409; public required T A410; public required T A411; public required T A412; public required T A413; public required T A414; public required T A415;
    public required T A416; public required T A417; public required T A418; public required T A419; public required T A420; public required T A421; public required T A422; public required T A423; public required T A424; public required T A425; public required T A426; public required T A427; public required T A428; public required T A429; public required T A430; public required T A431;
    public required T A432; public required T A433; public required T A434; public required T A435; public required T A436; public required T A437; public required T A438; public required T A439; public required T A440; public required T A441; public required T A442; public required T A443; public required T A444; public required T A445; public required T A446; public required T A447;
    public required T A448; public required T A449; public required T A450; public required T A451; public required T A452; public required T A453; public required T A454; public required T A455; public required T A456; public required T A457; public required T A458; public required T A459; public required T A460; public required T A461; public required T A462; public required T A463;
    public required T A464; public required T A465; public required T A466; public required T A467; public required T A468; public required T A469; public required T A470; public required T A471; public required T A472; public required T A473; public required T A474; public required T A475; public required T A476; public required T A477; public required T A478; public required T A479;
    public required T A480; public required T A481; public required T A482; public required T A483; public required T A484; public required T A485; public required T A486; public required T A487; public required T A488; public required T A489; public required T A490; public required T A491; public required T A492; public required T A493; public required T A494; public required T A495;
    public required T A496; public required T A497; public required T A498; public required T A499; public required T A500; public required T A501; public required T A502; public required T A503; public required T A504; public required T A505; public required T A506; public required T A507; public required T A508; public required T A509; public required T A510;
    int b = 1;
    List<T> c = []; //! the fields of an object hold more than 2097152 values
}
class Around { public required Room<int> A; public required Hall<int> B; }
//---- as much as all static fields together may hold, and one more
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
class One
{
    static Most? a0 = null; static Most? a1 = null; static Most? a2 = null; static Most? a3 = null; static Most? a4 = null; static Most? a5 = null; static Most? a6 = null; static Most? a7 = null; static Most? a8 = null; static Most? a9 = null; static Most? a10 = null; static Most? a11 = null; static Most? a12 = null; static Most? a13 = null; static Most? a14 = null; static Most? a15 = null;
    static Most? a16 = null; static Most? a17 = null; static Most? a18 = null; static Most? a19 = null; static Most? a20 = null; static Most? a21 = null; static Most? a22 = null; static Most? a23 = null; static Most? a24 = null; static Most? a25 = null; static Most? a26 = null; static Most? a27 = null; static Most? a28 = null; static Most? a29 = null; static Most? a30 = null; static Most? a31 = null;
    static Most? a32 = null; static Most? a33 = null; static Most? a34 = null; static Most? a35 = null; static Most? a36 = null; static Most? a37 = null; static Most? a38 = null; static Most? a39 = null; static Most? a40 = null; static Most? a41 = null; static Most? a42 = null; static Most? a43 = null; static Most? a44 = null; static Most? a45 = null; static Most? a46 = null; static Most? a47 = null;
    static Most? a48 = null; static Most? a49 = null; static Most? a50 = null; static Most? a51 = null; static Most? a52 = null; static Most? a53 = null; static Most? a54 = null; static Most? a55 = null; static Most? a56 = null; static Most? a57 = null; static Most? a58 = null; static Most? a59 = null; static Most? a60 = null; static Most? a61 = null; static Most? a62 = null; static Most? a63 = null;
    static Most? a64 = null; static Most? a65 = null; static Most? a66 = null; static Most? a67 = null; static Most? a68 = null; static Most? a69 = null; static Most? a70 = null; static Most? a71 = null; static Most? a72 = null; static Most? a73 = null; static Most? a74 = null; static Most? a75 = null; static Most? a76 = null; static Most? a77 = null; static Most? a78 = null; static Most? a79 = null;
    static Most? a80 = null; static Most? a81 = null; static Most? a82 = null; static Most? a83 = null; static Most? a84 = null; static Most? a85 = null; static Most? a86 = null; static Most? a87 = null; static Most? a88 = null; static Most? a89 = null; static Most? a90 = null; static Most? a91 = null; static Most? a92 = null; static Most? a93 = null; static Most? a94 = null; static Most? a95 = null;
    static Most? a96 = null; static Most? a97 = null; static Most? a98 = null; static Most? a99 = null; static Most? a100 = null; static Most? a101 = null; static Most? a102 = null; static Most? a103 = null; static Most? a104 = null; static Most? a105 = null; static Most? a106 = null; static Most? a107 = null; static Most? a108 = null; static Most? a109 = null; static Most? a110 = null; static Most? a111 = null;
    static Most? a112 = null; static Most? a113 = null; static Most? a114 = null; static Most? a115 = null; static Most? a116 = null; static Most? a117 = null; static Most? a118 = null; static Most? a119 = null; static Most? a120 = null; static Most? a121 = null; static Most? a122 = null; static Most? a123 = null; static Most? a124 = null; static Most? a125 = null; static Most? a126 = null; static Most? a127 = null;
    static Most? a128 = null; static Most? a129 = null; static Most? a130 = null; static Most? a131 = null; static Most? a132 = null; static Most? a133 = null; static Most? a134 = null; static Most? a135 = null; static Most? a136 = null; static Most? a137 = null; static Most? a138 = null; static Most? a139 = null; static Most? a140 = null; static Most? a141 = null; static Most? a142 = null; static Most? a143 = null;
    static Most? a144 = null; static Most? a145 = null; static Most? a146 = null; static Most? a147 = null; static Most? a148 = null; static Most? a149 = null; static Most? a150 = null; static Most? a151 = null; static Most? a152 = null; static Most? a153 = null; static Most? a154 = null; static Most? a155 = null; static Most? a156 = null; static Most? a157 = null; static Most? a158 = null; static Most? a159 = null;
    static Most? a160 = null; static Most? a161 = null; static Most? a162 = null; static Most? a163 = null; static Most? a164 = null; static Most? a165 = null; static Most? a166 = null; static Most? a167 = null; static Most? a168 = null; static Most? a169 = null; static Most? a170 = null; static Most? a171 = null; static Most? a172 = null; static Most? a173 = null; static Most? a174 = null; static Most? a175 = null;
    static Most? a176 = null; static Most? a177 = null; static Most? a178 = null; static Most? a179 = null; static Most? a180 = null; static Most? a181 = null; static Most? a182 = null; static Most? a183 = null; static Most? a184 = null; static Most? a185 = null; static Most? a186 = null; static Most? a187 = null; static Most? a188 = null; static Most? a189 = null; static Most? a190 = null; static Most? a191 = null;
    static Most? a192 = null; static Most? a193 = null; static Most? a194 = null; static Most? a195 = null; static Most? a196 = null; static Most? a197 = null; static Most? a198 = null; static Most? a199 = null; static Most? a200 = null; static Most? a201 = null; static Most? a202 = null; static Most? a203 = null; static Most? a204 = null; static Most? a205 = null; static Most? a206 = null; static Most? a207 = null;
    static Most? a208 = null; static Most? a209 = null; static Most? a210 = null; static Most? a211 = null; static Most? a212 = null; static Most? a213 = null; static Most? a214 = null; static Most? a215 = null; static Most? a216 = null; static Most? a217 = null; static Most? a218 = null; static Most? a219 = null; static Most? a220 = null; static Most? a221 = null; static Most? a222 = null; static Most? a223 = null;
    static Most? a224 = null; static Most? a225 = null; static Most? a226 = null; static Most? a227 = null; static Most? a228 = null; static Most? a229 = null; static Most? a230 = null; static Most? a231 = null; static Most? a232 = null; static Most? a233 = null; static Most? a234 = null; static Most? a235 = null; static Most? a236 = null; static Most? a237 = null; static Most? a238 = null; static Most? a239 = null;
    static Most? a240 = null; static Most? a241 = null; static Most? a242 = null; static Most? a243 = null; static Most? a244 = null; static Most? a245 = null; static Most? a246 = null; static Most? a247 = null; static Most? a248 = null; static Most? a249 = null; static Most? a250 = null; static Most? a251 = null; static Most? a252 = null; static Most? a253 = null; static Most? a254 = null; static Most? a255 = null;
    static Most? a256 = null; static Most? a257 = null; static Most? a258 = null; static Most? a259 = null; static Most? a260 = null; static Most? a261 = null; static Most? a262 = null; static Most? a263 = null; static Most? a264 = null; static Most? a265 = null; static Most? a266 = null; static Most? a267 = null; static Most? a268 = null; static Most? a269 = null; static Most? a270 = null; static Most? a271 = null;
    static Most? a272 = null; static Most? a273 = null; static Most? a274 = null; static Most? a275 = null; static Most? a276 = null; static Most? a277 = null; static Most? a278 = null; static Most? a279 = null; static Most? a280 = null; static Most? a281 = null; static Most? a282 = null; static Most? a283 = null; static Most? a284 = null; static Most? a285 = null; static Most? a286 = null; static Most? a287 = null;
    static Most? a288 = null; static Most? a289 = null; static Most? a290 = null; static Most? a291 = null; static Most? a292 = null; static Most? a293 = null; static Most? a294 = null; static Most? a295 = null; static Most? a296 = null; static Most? a297 = null; static Most? a298 = null; static Most? a299 = null;
    public required Most A; public required Most B;
}
static class Other
{
    const int Many = 212;
    static Most? a0 = null; static Most? a1 = null; static Most? a2 = null; static Most? a3 = null; static Most? a4 = null; static Most? a5 = null; static Most? a6 = null; static Most? a7 = null; static Most? a8 = null; static Most? a9 = null; static Most? a10 = null; static Most? a11 = null; static Most? a12 = null; static Most? a13 = null; static Most? a14 = null; static Most? a15 = null;
    static Most? a16 = null; static Most? a17 = null; static Most? a18 = null; static Most? a19 = null; static Most? a20 = null; static Most? a21 = null; static Most? a22 = null; static Most? a23 = null; static Most? a24 = null; static Most? a25 = null; static Most? a26 = null; static Most? a27 = null; static Most? a28 = null; static Most? a29 = null; static Most? a30 = null; static Most? a31 = null;
    static Most? a32 = null; static Most? a33 = null; static Most? a34 = null; static Most? a35 = null; static Most? a36 = null; static Most? a37 = null; static Most? a38 = null; static Most? a39 = null; static Most? a40 = null; static Most? a41 = null; static Most? a42 = null; static Most? a43 = null; static Most? a44 = null; static Most? a45 = null; static Most? a46 = null; static Most? a47 = null;
    static Most? a48 = null; static Most? a49 = null; static Most? a50 = null; static Most? a51 = null; static Most? a52 = null; static Most? a53 = null; static Most? a54 = null; static Most? a55 = null; static Most? a56 = null; static Most? a57 = null; static Most? a58 = null; static Most? a59 = null; static Most? a60 = null; static Most? a61 = null; static Most? a62 = null; static Most? a63 = null;
    static Most? a64 = null; static Most? a65 = null; static Most? a66 = null; static Most? a67 = null; static Most? a68 = null; static Most? a69 = null; static Most? a70 = null; static Most? a71 = null; static Most? a72 = null; static Most? a73 = null; static Most? a74 = null; static Most? a75 = null; static Most? a76 = null; static Most? a77 = null; static Most? a78 = null; static Most? a79 = null;
    static Most? a80 = null; static Most? a81 = null; static Most? a82 = null; static Most? a83 = null; static Most? a84 = null; static Most? a85 = null; static Most? a86 = null; static Most? a87 = null; static Most? a88 = null; static Most? a89 = null; static Most? a90 = null; static Most? a91 = null; static Most? a92 = null; static Most? a93 = null; static Most? a94 = null; static Most? a95 = null;
    static Most? a96 = null; static Most? a97 = null; static Most? a98 = null; static Most? a99 = null; static Most? a100 = null; static Most? a101 = null; static Most? a102 = null; static Most? a103 = null; static Most? a104 = null; static Most? a105 = null; static Most? a106 = null; static Most? a107 = null; static Most? a108 = null; static Most? a109 = null; static Most? a110 = null; static Most? a111 = null;
    static Most? a112 = null; static Most? a113 = null; static Most? a114 = null; static Most? a115 = null; static Most? a116 = null; static Most? a117 = null; static Most? a118 = null; static Most? a119 = null; static Most? a120 = null; static Most? a121 = null; static Most? a122 = null; static Most? a123 = null; static Most? a124 = null; static Most? a125 = null; static Most? a126 = null; static Most? a127 = null;
    static Most? a128 = null; static Most? a129 = null; static Most? a130 = null; static Most? a131 = null; static Most? a132 = null; static Most? a133 = null; static Most? a134 = null; static Most? a135 = null; static Most? a136 = null; static Most? a137 = null; static Most? a138 = null; static Most? a139 = null; static Most? a140 = null; static Most? a141 = null; static Most? a142 = null; static Most? a143 = null;
    static Most? a144 = null; static Most? a145 = null; static Most? a146 = null; static Most? a147 = null; static Most? a148 = null; static Most? a149 = null; static Most? a150 = null; static Most? a151 = null; static Most? a152 = null; static Most? a153 = null; static Most? a154 = null; static Most? a155 = null; static Most? a156 = null; static Most? a157 = null; static Most? a158 = null; static Most? a159 = null;
    static Most? a160 = null; static Most? a161 = null; static Most? a162 = null; static Most? a163 = null; static Most? a164 = null; static Most? a165 = null; static Most? a166 = null; static Most? a167 = null; static Most? a168 = null; static Most? a169 = null; static Most? a170 = null; static Most? a171 = null; static Most? a172 = null; static Most? a173 = null; static Most? a174 = null; static Most? a175 = null;
    static Most? a176 = null; static Most? a177 = null; static Most? a178 = null; static Most? a179 = null; static Most? a180 = null; static Most? a181 = null; static Most? a182 = null; static Most? a183 = null; static Most? a184 = null; static Most? a185 = null; static Most? a186 = null; static Most? a187 = null; static Most? a188 = null; static Most? a189 = null; static Most? a190 = null; static Most? a191 = null;
    static Most? a192 = null; static Most? a193 = null; static Most? a194 = null; static Most? a195 = null; static Most? a196 = null; static Most? a197 = null; static Most? a198 = null; static Most? a199 = null; static Most? a200 = null; static Most? a201 = null; static Most? a202 = null; static Most? a203 = null; static Most? a204 = null; static Most? a205 = null; static Most? a206 = null; static Most? a207 = null;
    static Most? a208 = null; static Most? a209 = null; static Most? a210 = null; static Most? a211 = null;
}
record struct Last(int A)
{
    static readonly List<int> One = []; //! all static fields together hold more than 2097152 values
    static readonly List<int> Two = [];
}
