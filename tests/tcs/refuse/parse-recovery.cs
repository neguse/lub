//---- several mistakes, each reported once, and what stands between them is read
using System.Collections; //! leave this line out
class A
{
    public int B { get; set; } //! there are no properties
    int c = 1;
    int d = ; //! expected a value
    void E()
    {
        c = 2 //! expected ;
        c = 3;
        var f = c +; //! expected a value
        if (c == 1)
        {
            var g = c c; //! expected ;
            Go(c, ; //! expected a value
            c++;
        }
        foreach (int h in c) c = h; //! a foreach is written with var
    }
    void I() => c switch { 1 => 2 //! expected }
    ;
    char j = 1; //! there is no char
}
struct K { } //! a struct is a record struct
class L { int M() => N ? 1; } //! expected :
//---- a { is missing in front of a body
class A
{
    static int B(int c) //! expected {
        var d = c;
        if (d > 1)
        {
            d = 2;
        }
        return d;
    }

    static int E() => 1;
}
//---- a { is missing behind an if
class A
{
    static int B(int c)
    {
        if (c > 1) //! expected {
            var d = c;
            c = d + 1;
        }
        else c = 2;
        return c;
    }

    static int E() => 1;
}
//---- a { is missing behind a class
class A //! expected {
    static int B(int c)
    {
        return c;
    }

    static int D() => 1;
}

class E { }
//---- a } is missing behind a method
class A
{
    static int B(int c)
    {
        if (c > 1)
        {
            c = 2;
        }
        return c; //! expected }

    static int D() => 1;
}

class E { }
//---- a } is missing behind an if
class A
{
    static int B(int c)
    {
        if (c > 1)
        {
            c = 2; //! expected }
        return c;
    }

    static int D() => 1;
}
//---- a } is missing behind a class
class A
{
    static int B(int c)
    {
        return c;
    } //! expected }

class E
{
    int f = 1;
}
//---- a } is missing at the end of the file
class A
{
    static int B(int c)
    {
        return c;
    } //! expected }
//---- a } is missing in ( )
class A
{
    static int B(Shot? c)
    {
        Go(new Enemy { Hp = 1); //! expected }
        return 2;
    }

    static int D() => 1;
}
//---- one } too many
class A
{
    static int B(int c)
    {
        return c;
    }
    } //! this } closes nothing

    static int D() => 1;
}
//---- one } too many behind a class
class A
{
}
} //! this } closes nothing
class B { }
//---- a ; is missing
class A
{
    int b = 1 //! expected ;
    static int C(int d)
    {
        var e = d //! expected ;
        d = e //! expected ;
    }
    static int F() => 1 //! expected ;
}
//---- nested too deeply
class A
{
    static int B(int c) => (((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((((c))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))))); //! nested too deeply
    static int D() => 1;
}
//---- $"..." nested too deeply
class A
{
    static string B(int c) => $"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{$"{c}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"}"; //! nested too deeply
    static int D() => 1;
}
//---- a ( is missing its end
class A
{
    public int B(int c //! expected )
    {
        return c;
    }
    static int D() => 1;
}
//---- a ( behind a word that TinyC# does not have is missing its end
class A
{
    int hp = 3;
    void B()
    {
        lock //! there is no lock
        (this { hp = 4; } //! there is no ) to this
    }
}
//---- a ) too many in { } that stand in ( )
class A
{
    static void B(int c)
    {
        Go(d => { c = 1); }, //! a lambda is one expression
            c +); //! expected a value
        c = 2 + ; //! expected a value
    }
    static int D() => 1 + ; //! expected a value
}
//---- a constructor is missing its )
class A
{
    A(int c //! there are no constructors
    static int D() => 1;
}
//---- a , is missing at the end of a line
enum Kind
{
    Bat //! expected ,
    Slime,
    Wolf //! expected ,
    Bear
}
class A
{
    static readonly List<int> all =
    [
        1 //! expected ,
        2,
        3 //! expected ,
        4
    ];
    static void B(int c, Color d)
    {
        var e = new Bat
        {
            Hp = 1 //! expected ,
            Mp = 2
        };
        var f = d with
        {
            R = 1 //! expected ,
            G = 2,
        };
        var g = c switch
        {
            1 => 2 //! expected ,
            2 => 3,
            3 => 4 //! expected ,
            _ => 5
        };
        Go(
            c //! expected ,
            c
        );
        c = 2 + ; //! expected a value
    }
}
//---- a , is missing in a line, in front of a Name =
class A
{
    static void B(int c)
    {
        var d = new Bat { Hp = 1 Mp = 2, Xp = 3 Yp = 4 }; //! expected , //! expected ,
        c = 2 + ; //! expected a value
    }
}
//---- each of several can have a mistake
enum Kind { Bat, 2, Slime, 3 } //! expected a name //! expected a name
class A
{
    static void B(int c)
    {
        Go(c +, c, -, c); //! expected a value //! expected a value
        List<int> d = [c +, 2, c -]; //! expected a value //! expected a value
        var e = new Bat { Hp = , Mp = 2, Xp = , Yp = 3 }; //! expected a value //! expected a value
        var f = c switch { 1 => , 2 => 3, => 4, _ => c * }; //! expected a value //! expected a type //! expected a value
        c = 2 + ; //! expected a value
    }
}
//---- a ) or ] is missing in front of what closes the brackets around it
record struct Part(int Id, List<int> Kinds);
class A
{
    static readonly List<Part> Parts = [
        new Part(1, [2), //! expected ]
        new Part(2 +, [3]), //! expected a value
        new Part(3, [4) //! expected ]
    ];
    static void B(int c)
    {
        Go(
            [Max(1, 2, 3], //! expected )
            4 +, //! expected a value
            Max(5, [6, 7), //! expected ]
            8 +, //! expected a value
            9], //! expected )
            10 + //! expected a value
        );
        Go(Max(1, [2, 3), //! expected ]
            4 +, //! expected a value
            5);
        c = 2 + ; //! expected a value
    }
}
//---- a line where a bracket stands alone has no more than one
class A
{
    static void B(int c)
    {
        Go(new Vec31, 2, 3), 4 +); //! behind the type stands ( )
        Go(5, 6], 7 +); //! expected )
        Go(c(, 8 +); //! expected a value
        c = 9 + ; //! expected a value
    }
}
//---- a value is missing, and the next line is one of its own
class A
{
    static void B(int c, Color d)
    {
        var e = new Bat
        {
            Hp =
            Mp = 2, //! an assignment is a statement
            Xp = 3 + , //! expected a value
            Yp = 4
        };
        var f = c switch
        {
            1 =>
            2 => 3, //! a lambda can stand only as an argument
            _ => 4 + //! expected a value
        };
        c =
        d.R = 3; //! an assignment is a statement
        c = 2 + ; //! expected a value
    }
}
//---- a list whose lines are not indented
record struct Part(int Id, int Kind);
class A
{
    static readonly List<Part> Parts = [
new Part(1, 2),
new Part(2, ), //! expected a value
new Part(3, 4) //! expected ,
new Part(5, //! expected )
new Part([6, 7), //! expected ]
new Part(8, 9)
    ];
    static int B() => 1 + ; //! expected a value
}
//---- a ( or [ has been left alone, and the lines below are none of it
class A
{
    static void B(int c, Color d)
    {
        var e = new Bat
        {
            Tint = new Color( //! expected )
            Mp = 2,
            Xp = 3,
            Yp = 4 + , //! expected a value
            Items = [1, //! expected ]
            Zp = 5,
            Np = 6
        };
        Go( //! expected )
        c = 2;
        Go(c, //! expected )
        d.R = 3;
        List<int> f = [ //! expected ]
        Go(1, 2);
        Go(c +, //! expected a value
        c, 3);
        c = 2 + ; //! expected a value
    }
}
//---- who writes a List with { } hears it once
class A
{
    static List<int> B() => new List<int> { 1, 2, 3 }; //! a List is written [a, b]
    static int C() => 1 + ; //! expected a value
}
//---- a ) is missing in front of a block
class A
{
    static void B(int c, List<int> d)
    {
        if (c > 1 //! expected )
        {
            c = 2 + ; //! expected a value
        }
        foreach (var e in d //! expected )
        {
            c = 2 + ; //! expected a value
        }
        while (c. //! expected the name of a field or a method
        {
            c = 2 + ; //! expected a value
        }
    }
    static int D() => 1;
}
//---- a case outside of a switch, or in a block in it
class A
{
    static void B(int c)
    {
        case 1: //! stand directly in the { } of a switch
        c = 2 + ; //! expected a value
        switch (c)
        {
            case 1:
            {
                break;
                default: //! stand directly in the { } of a switch
            }
        }
    }
}
