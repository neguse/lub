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
    void B() { lock (this { hp = 4; } } //! there is no lock //! there is no ) to this
}
//---- a constructor is missing its )
class A
{
    A(int c //! there are no constructors
    static int D() => 1;
}
