//---- a } that is missing further up
class Bat { public int Hp = 1; }
class Game
{
    void Run(Bat bat)
    {
        if (bat.Hp > 1)
        {
            bat.
            //  ^= Hp
    }
    void Rest(Bat other)
    {
        other.
        //    ^= Hp
    }
}
//---- a ; that is missing on the line before
class Bat { public int Hp = 1; }
class Game
{
    void Run(Bat bat)
    {
        var hp = bat.Hp
        h
        //  ^ hp bat
        bat.Hp = 3
        bat.
        //  ^= Hp
    }
}
//---- a line in front that has been left alone, and would take the next name for its own
class Bat { public int Hp = 1; public Bat Me() => this; }
class Game
{
    void Word(Bat bat)
    {
        ba
        b
        //  ^ bat
        bat.
        //  ^= Hp Me
        Word(b
        //   ^ bat
    }
    void Point(Bat bat)
    {
        bat.
        b
        //  ^ bat -Hp
        bat.
        //  ^= Hp Me
    }
    void Value(Bat bat)
    {
        bat.Hp
        bat.
        //  ^= Hp Me
    }
    void Type(Bat bat)
    {
        List<Bat>
        bat.
        //  ^= Hp Me
    }
    void Variable(Bat bat)
    {
        var
        bat.
        //  ^= Hp Me
    }
    void Jump(Bat bat)
    {
        while (true)
        {
            break
            bat.
            //  ^= Hp Me
        }
    }
    void
    B
    //  ^ Bat Game
    Ba
    B
    //  ^ Bat Game
    Bat Near(Bat near) => n
    //                    ^ near
    int last = 1;
}
//---- a line that goes on with the one in front, which its indentation tells
class Bat { public int Hp = 1; public Bat Me() => this; }
class Game
{
    void Run(Bat bat)
    {
        var far = bat.
            Me().
            Me().
            M
            //  ^= Hp Me
        Bat
            near = b
            //     ^ bat -near
        bat
            .Me()
            .M
            // ^= Hp Me
    }
}
//---- a member further up that says nothing yet
class Bat { public int Hp = 1; }
class Game
{
    int
    void Half(
    public
    void Run(Bat bat)
    {
        bat.
        //  ^= Hp
    }
    int last = 1;
}
//---- a field that has only just been written, further down
class Game
{
    void Run()
    {
        s
        //  ^ speed Rest
        this.
        //   ^= speed Run Rest
    }
    void Rest() { bat. }
    float speed = 3;
}
//---- a type further down that is not whole
class Game
{
    void Run(Bat bat)
    {
        bat.
        //  ^= Hp Fly
    }
}
class Bat
{
    public int Hp = 1;
    public void Fly( { }
//---- no indentation, as long as the braces fit
class Bat { public int Hp = 1; }
class Game
{
void Run(Bat bat)
{
if (bat.Hp > 1)
{
var near = 1;
bat.
//  ^= Hp
n
//  ^ near bat
}
}
}
//---- a list whose lines are not indented, with its end further down
enum Kind { Bat, Owl }
record struct Part(int Id, Kind Kind);
static class Data
{
    static readonly List<Kind> Kinds = [
    Kind.Bat,
    Kind.O
    //   ^= Bat Owl
    K
    //^= Kind.Bat Kind.Owl Kind ...
    ];
    static readonly List<Part> Parts = [
new Part(1, Kind.Bat),
new Part(2, K
//          ^= Kind.Bat Kind.Owl Kind ...
new P
//  ^ Part
    ];
}
//---- a { that is not closed yet, on a line without its indentation
class Bat { public int Hp = 1; public Bat? Next = null; }
class Game
{
    void Run(Bat bat)
    {
if (bat.Hp > 1) { b
//                ^ bat
var other = new Bat { N
//                    ^ Next Hp
var other = new Bat { Next = b
//                           ^ bat
        bat.Hp = 1;
    }
}
//---- more than one line without its indentation
class Bat { public int Hp = 1; }
class Game
{
    void Run(List<Bat> bats)
    {
foreach (var bat in bats) {
if (bat.Hp > 1)
{
    bat.
    //  ^= Hp
        bats.Clear();
    }
    int last = 1;
}
//---- a } that is missing at the end of a type further up
class Bat
{
    public int Hp = 1;
class Game
{
    void Run(Bat bat)
    {
        bat.
        //  ^= Hp
        R
        //  ^ Run
    }
}
//---- a } that is missing at the end of a member further up
class Bat { public int Hp = 1; }
class Game
{
    void Wait()
    {
        while (true)
        {
            Run(new Bat { });
        }
    int last = 1;
    void Run(Bat bat)
    {
        bat.
        //  ^= Hp
        l
        //  ^ last
    }
}
//---- two types of one name
class Bat
{
    public int Hp = 1;
    void Hit(int by)
    {
        H
        //  ^ Hp Hit by -Mp -Cast
    }
}
class Bat
{
    public int Mp = 1;
    void Cast(int cost)
    {
        M
        //  ^ Mp Cast cost -Hp -Hit
        this.
        //   ^= Mp Cast
    }
}
class Game
{
    void Run(Bat bat)
    {
        bat.
        //  ^= Hp
    }
}
//---- a { that is missing further up
class Bat { public int Hp = 1; }
class Game
{
    int turn = 0;
    List<Bat> bats = [];
    void Step()
    {
        foreach (var bat in bats)
            turn += bat.Hp;
        }
    }
    int Rest(Bat bat) => bat.
    //                       ^= Hp
    int more = M
    //         ^ Most
    const int Most = 3;
    void Next(Bat other)
    {
        other.
        //    ^= Hp
    }
    B
    //  ^ Bat Game List
}
//---- a , that is missing
record struct Color(int R, int G);
class Bat { public int Hp = 1; public int Mp = 1; public Color Tint = new Color(1, 2); }
static class Tools { public static int Clamp(int number, int least) => number; }
class Game
{
    void Run(int hp, Color color)
    {
        var a = new Bat { Tint = new Color(1, 2) Hp = h
        //                                            ^ hp
        var b = new Bat
        {
            Hp = 1
            M
            //  ^= Mp Tint
            Mp = h
            //   ^ hp
        };
        var c = color with
        {
            R = 1
            G = h
            //  ^ hp
        };
        var d = hp switch
        {
            1 => 2
            2 => h
            //   ^ hp
        };
        var e = Tools.Clamp(
            1
            h
            //  ^ hp least: -number:
        );
        List<int> f = [
            1
            h
            //  ^ hp
        ];
        h
        //  ^ hp f
    }
}
//---- a value that is missing among others
record struct Color(int R, int G);
class Bat { public int Hp = 1; public int Mp = 1; public Color Tint = new Color(1, 2); }
static class Tools { public static int Clamp(int number, int least) => number; }
class Game
{
    void Run(int hp, Color color)
    {
        var a = new Bat
        {
            Hp =
            Mp = h
            //   ^ hp
        };
        var b = new Bat
        {
            Tint = new Color(
            Mp = h
            //   ^ hp
        };
        var c = new Bat
        {
            Hp = hp.,
            Mp = h
            //   ^ hp
        };
        var d = hp switch
        {
            1 =>
            2 => h
            //   ^ hp
        };
        var e = Tools.Clamp(hp., h
        //                       ^ hp least:
        var f = Tools.Clamp(, h
        //                    ^ hp least:
        List<int> g = [hp., h
        //                  ^ hp
        hp =
        color.R = h
        //        ^ hp
        h
        //  ^ hp d
    }
}
//---- a ) that is missing in front of a block
class Bat { public int Hp = 1; }
class Game
{
    void If(Bat bat)
    {
        if (bat.Hp > 1
        {
            b
            //  ^ bat
        }
    }
    void Foreach(List<Bat> bats)
    {
        foreach (var bat in bats
        {
            b
            //  ^ bat bats
        }
    }
    void While(Bat bat)
    {
        while (bat.
        {
            b
            //  ^ bat
        }
    }
    void Head(Bat bat
    {
        b
        //  ^ bat
    }
    void Line(Bat bat)
    {
        if (bat.Hp > 1
            b
            //  ^ bat
    }
}
//---- a case that stands in no switch
class Game
{
    void Run(int hp)
    {
        case
        h
        //  ^ hp
    }
}
