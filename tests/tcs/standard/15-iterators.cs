//---- 15.14.1: a method that waits
class Save { static async System.Threading.Tasks.Task Load() { } } //! there is no async //! one word
//---- 15.14.2: a type that waits in its own way
class Job { }
class Save { static async Job Load() { await Load(); } } //! there is no async //! there is no await
//---- 15.14.3: a method that waits and gives back a value
class Save
{
    static async System.Threading.Tasks.Task<int> Size() => 3; //! there is no async //! one word
}
//---- 15.14.4: a method that waits and that nobody waits for
class Save { static async void Load() { } } //! there is no async
//---- 15.15.1, 15.15.4: a method that gives one value after another
class Dice
{
    static System.Collections.Generic.IEnumerable<int> Roll() //! one word
    {
        yield return 1; //! there is no yield
        yield return 6; //! there is no yield
        yield break; //! there is no yield
    }
}
//---- 15.15.2: IEnumerator as a result
class Dice { static System.Collections.Generic.IEnumerator<int> Roll() { yield return 6; } } //! one word //! there is no yield
//---- 15.15.3: IEnumerable as a parameter
class Dice { static int Sum(System.Collections.Generic.IEnumerable<int> rolls) => 1; } //! one word
//---- 15.15.5.1: what goes over a list
class Dice { static void Show(List<int> rolls) { var walk = rolls.GetEnumerator(); } } //! no method GetEnumerator
//---- 15.15.5.2: a step over a list
class Dice { static bool Next(System.Collections.Generic.IEnumerator<int> walk) => walk.MoveNext(); } //! one word
//---- 15.15.5.3: the value at which a walk stands
class Dice { static int Roll(System.Collections.Generic.IEnumerator<int> walk) => walk.Current; } //! one word
//---- 15.15.5.4: the end of a walk
class Dice { static void End(System.Collections.Generic.IEnumerator<int> walk) { walk.Dispose(); } } //! one word
//---- 15.15.6.1: a walk that nobody has begun
class Dice
{
    static System.Collections.Generic.IEnumerable<int> Roll() //! one word
    {
        yield return 6; //! there is no yield
    }
}
//---- 15.15.6.2: a type that foreach can walk over
class Bag
{
    List<int> sizes = [];
    public System.Collections.Generic.IEnumerator<int> GetEnumerator() //! one word
    {
        foreach (var size in sizes) yield return size; //! there is no yield
    }
}
class Dice { static void Show(Bag bag) { foreach (var item in bag) { } } }
