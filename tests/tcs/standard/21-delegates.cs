//---- 21.1, 21.6: a function that is a parameter
static class Tools
{
    static int Twice(Func<int, int> step, int number) => step(step(number));
}
//---- 21.1: a function that gives nothing, and one that takes five values
static class Tools
{
    static void Run(Action step) { } //! no type Action
    static void Fill(Func<int, int, int, int, int, int> of) { } //! at most 4 values
}
//---- 21.3: a function as an object
static class Tools { static int Call(Func<int> get) => get.Invoke(); } //! no method Invoke
//---- 21.4: a function that is handed on
static class Tools
{
    static int Once(Func<int> get) => get();
    static int Twice(Func<int> get) => Once(get) + Once(() => get());
}
//---- 21.4: a function that gives an object where one of the interface is asked for
interface IActor { }
class Bat : IActor { }
static class Actors
{
    static IActor Make(Func<IActor> make) => make();
    static IActor Next(Func<Bat> make) => Make(make); //! not a Func<IActor>
}
//---- 21.4, 21.5: a method by its name, and with new
static class Tools
{
    static int Two() => 2;
    static int Call(Func<int> get) => get();
    static int Four() => Call(Two); //! () => Two()
    static int Six() => Call(new Func<int>(Two)); //! a Func stands only as the type of a parameter //! () => Two()
}
//---- 21.5: a lambda as an argument
static class Tools
{
    static int Call(Func<int, int, int> of) => of(1, 2);
    static int Three() => Call((a, b) => a + b);
}
//---- 21.5: two functions in one, and whether two are the same
static class Tools
{
    static void Both(Func<int> a, Func<int> b) { var both = a + b; } //! only called //! only called
    static bool Same(Func<int> a, Func<int> b) => a == b; //! can not be compared
}
//---- 21.6: a function that may be missing
static class Tools { static void Call(Func<int>? get) { get?.Invoke(); } } //! a Func is always there //! ?.
