//---- the locals, the nearest first, then the own type, then the types
class Bat { }
class Game
{
    int turn = 0;
    static int count = 0;
    void Run(int hp, List<Bat> bats)
    {
        var first = 1;
        foreach (var bat in bats)
        {
            var near = 2;
            n
            //  ^= near bat first bats hp turn count Run Rest Bat Game ...
        }
    }
    static void Rest() { }
}
//---- not what comes later, what has ended, and what is just being made
class Game
{
    void Run(int hp)
    {
        if (hp > 1)
        {
            var ended = 1;
        }
        var own = o
        //        ^ hp -ended -own -later
        var made = 2;
        o
        //  ^ hp made -ended -later
        var later = 3;
    }
}
//---- without an object there is only what is static
class Game
{
    int turn = 0;
    static int count = 0;
    void Run() { }
    static void Rest()
    {
        x
        //  ^ count Rest -turn -Run
    }
}
//---- the name of a pattern is there where it fits
class Bat { public int Hp = 1; }
class Game
{
    Bat? target = null;
    void Run()
    {
        if (target is { } bat && b
        //                       ^ bat target
        if (target is { } bat || b
        //                       ^ target -bat
        if (target is { } one)
        {
            o
            //  ^ one
        }
        else
        {
            o
            //  ^ -one
        }
        if (target is not { } two) return;
        t
        //  ^ two -one
    }
}
//---- the names of a switch belong to their section
record struct Hit(int By);
record struct Died(string Why);
union Event(Hit, Died);
class Game
{
    void Run(Event happened)
    {
        switch (happened)
        {
            case Hit hit:
                var by = hit.By;
                break;
            case Died died:
                d
                //  ^ died happened -hit -by
                break;
        }
    }
}
//---- in a lambda there is what stands around it
class Bat { public int Hp = 1; }
class Game
{
    int least = 1;
    void Run(List<Bat> bats, int hp)
    {
        var strong = bats.Where(bat => b
        //                             ^ bat hp bats least -strong
    }
}
//---- a lambda in a method of a value does not see the value
record struct Cell(int X, int Y)
{
    static int count = 0;
    void Run(List<int> rows)
    {
        x
        //  ^ X Y rows count
        var big = rows.Where(row => r
        //                          ^ row rows count -X -Y
    }
}
//---- behind each beginning of a value
class Game
{
    int hp = 1;
    int Of(int a, int b) => a;
    int Run(List<int> rows)
    {
        hp = h
        //   ^ hp
        hp += h
        //    ^ hp
        hp = 1 + h
        //       ^ hp
        hp = Of(1, h
        //         ^ hp
        hp = rows[h
        //        ^ hp
        rows = [1, .. r
        //            ^ rows
        hp = hp > 1 ? h
        //            ^ hp
        hp = hp > 1 ? 2 : h
        //                ^ hp
        hp = (h
        //    ^ hp
        hp = -h
        //    ^ hp
        var text = $"{h
        //            ^ hp
        while (h
        //     ^ hp
        for (var i = 0; i < h
        //                  ^ hp i
        foreach (var row in r
        //                  ^ rows -row
        return h
        //     ^ hp
    }
    int Short() => h
    //             ^ hp
}
//---- the loops that have a name, behind break and continue
class Game
{
    void Run(int hp, List<int> rows)
    {
        outer: while (hp > 0)
        {
            inner: foreach (var row in rows)
            {
                while (true)
                {
                    break x
                    //    ^= inner outer
                    continue x
                    //       ^= inner outer
                    break x
                    //    ^ outer: loop, line 6
                }
            }
            break x
            //    ^= outer
        }
        while (true)
        {
            break x
            //    ^=
        }
    }
}
//---- no name can stand in a comment, a text or a number, nor where a new one is made
class Game
{
    void Run(int hp)
    {
        // hp
        // ^=
        var text = "hp";
        //          ^=
        var other = $"hp {hp}";
        //            ^=
        /* hp */
        // ^=
        var half = 0.5f;
        //           ^=
        var n
        //  ^=
        foreach (var n
        //           ^=
    }
    void N
    //   ^=
}
class N
//    ^=
//---- a name that hides a type stands there once for each
enum Kind { Bat, Slime }
class Enemy
{
    Kind Kind = Kind.Bat;
    void Run()
    {
        K
        //  ^= Kind Run Kind Enemy ...
    }
}
//---- the type parameters of the method and of the type
class Box<T>
{
    void Run<U>(U one)
    {
        o
        //  ^ one T U
    }
    static void Rest() { }
}
