//---- 19.2.1, 19.2.3.1: interfaces with type parameters and without
interface IActor { void Step(); }
interface IPair<A, B>
{
    A First();
    B Second();
}
//---- 19.2.1: an interface with a constraint
interface IBox<T> where T : struct { T Get(); } //! there is no where
//---- 19.2.2: an interface that says who can see it
public interface IActor { void Step(); } //! a type has no public
//---- 19.2.3.1: an interface that says in which direction it changes
interface IBox<out T> { T Get(); } //! out
interface ISink<in T> { void Put(T item); } //! in
//---- 19.2.3.2, 19.4.1: static members that change with a type parameter
interface IBox<in T> { static T First() => default; } //! in front //! no word //! no body //! default
//---- 19.2.3.3: a box of a class as a box of its interface
interface IBox<out T> { T Get(); } //! no in and no out
interface IActor { }
class Bat : IActor { }
class Boxes { static IBox<IActor> Hide(IBox<Bat> box) => box; }
//---- 19.3, 19.4.1, 19.4.3: methods of an interface
interface IActor
{
    void Step();
    int Hurt(int amount, bool isMagic);
    (int Low, int High) Range();
    IActor? Next();
}
//---- 19.3, 19.4.6: an indexer in an interface
interface IBag { int this[int at] { get; } } //! this is a word of C#
//---- 19.4.1: a method of an interface that is not public
interface IActor { internal void Step(); } //! no word
class Bat : IActor { public void Step() { } }
//---- 19.4.2: a const and a static in an interface
interface IActor
{
    const int Most = 9; //! no word in front
    static int count = 0; //! no word in front
}
//---- 19.4.3: a method with a body in an interface
interface IActor { int Hp() => 3; } //! no body
//---- 19.4.3: a static method of an interface
interface IActor { static int Count() => 3; } //! no word //! no body
//---- 19.4.3: a static method that every class has to have
interface IActor { static abstract int Count(); } //! no word
//---- 19.4.3: a type parameter and a value for a parameter in a method of an interface
interface IActor
{
    void Take<T>(T item); //! no type parameters
    void Hurt(int amount = 1); //! no values
}
//---- 19.4.4: a property in an interface
interface IActor { int Hp { get; } } //! propert
//---- 19.4.5: an event in an interface
interface IActor { event System.Action Died; } //! event is a word of C#
//---- 19.4.7: static members of an interface
interface IActor
{
    static int count = 0; //! no word
    static abstract IActor operator +(IActor a, IActor b); //! no word //! operator
}
//---- 19.4.8: static members of an interface with everything
interface ICounted
{
    const int Most = 3; //! no word
    static ICounted() { } //! no word
    static void Main() { } //! no word //! no body
}
//---- 19.4.9: a type in an interface
interface IActor { enum Kind { Bat, Slime } } //! enum is a word of C#
//---- 19.4.10: two interfaces that both have a body for one method
interface IActor { void Step(); }
interface IBat : IActor { void IActor.Step() { } } //! takes no other one in
//---- 19.4.11: a method through its interface
interface IActor { void Step(); }
static class Actors { static void All(List<IActor> actors) { foreach (var actor in actors) actor.Step(); } }
//---- 19.4.11: a cast in front of a method of an interface
interface IActor { void Step(); }
class Bat : IActor
{
    public void Step() { }
    static void Move(Bat bat) { ((IActor)bat).Step(); } //! only one kind of number
}
//---- 19.5, 19.6.2: a method for one interface only
interface IActor { void Step(); }
class Bat : IActor { void IActor.Step() { } } //! public
//---- 19.6.1: a class with a method for its interface
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Bats { static IActor Make() => new Bat { }; }
//---- 19.6.1: a method that the interface asks for is missing
interface IActor { void Step(); }
class Bat : IActor { } //! Step
//---- 19.6.3: one interface with two types
interface IBox<T> { int Size(); }
class Bag : IBox<int>, IBox<string> { public int Size() => 1; }
//---- 19.6.3: two interfaces with a type parameter that are never the same
interface IBox<T> { int Size(); }
class Bag<T> : IBox<T>, IBox<List<T>> { public int Size() => 1; } //! may become the same
//---- 19.6.3: one interface with a type and with its ?
interface IBox<T> { int Size(); }
class Shelf : IBox<string>, IBox<string?> { public int Size() => 1; } //! IBox<string?> stands here twice
class Case : IBox<int>, IBox<int?> { public int Size() => 1; }
//---- 19.6.4: a method with a type parameter for an interface
interface IStore { void Put<T>(T item); } //! no type parameters
class Bag : IStore { public void Put<T>(T item) { } }
//---- 19.6.5: one method for two interfaces, with names of its own
interface IActor { void Move(int x, int y); }
interface IThing<T> { void Move(T x, T y); }
class Bat : IActor, IThing<int> { public void Move(int left, int down) { } }
//---- 19.6.5: a method of an interface that nobody else can see
interface IActor { void Step(); }
class Bat : IActor { void Step() { } } //! Step
//---- 19.6.5: a method that differs from its interface in a ?
class Bat { }
interface INest
{
    void Take(Bat bat);
    Bat? Next();
}
class Cave : INest
{
    public void Take(Bat? bat) { } //! void Take(Bat bat)
    public Bat Next() => new Bat { }; //! Bat? Next()
}
//---- 19.6.5: a method with a type parameter does not do what an interface asks for, nor a static one
interface IActor { void Act(); }
class Bat : IActor { public void Act<T>() { } } //! IActor asks for
class Slime : IActor { public static void Act() { } } //! IActor asks for
//---- 19.6.5: a method for two interfaces, with other names of its parameters
interface IActor { int Act(int power, string? name); }
interface IBeing { int Act(int force, string? word); }
class Bat : IActor, IBeing { public int Act(int by, string? of) => by; }
class Slime : IActor { public int Act(int power, string name) => power; } //! IActor asks for
//---- 19.6.6: a method for an interface that comes from the base class
interface IActor { void Step(); }
class Animal : IActor { public void Step() { } }
class Bat : Animal { } //! Animal is no interface
//---- 19.6.7: a base class and its interface once more
interface IActor { void Step(); }
class Animal : IActor { public void Step() { } }
class Bat : Animal, IActor { } //! has no method Step //! Animal is no interface
//---- 19.6.8: a class that leaves the method of its interface open
interface IActor { void Step(); }
abstract class Animal : IActor { public abstract void Step(); } //! there is no abstract //! there is no abstract
