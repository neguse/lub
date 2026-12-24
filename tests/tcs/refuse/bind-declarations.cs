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
