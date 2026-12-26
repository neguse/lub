// Where lines begin and end (spaces.cs says how to read this).
//---- a { of a declaration, a statement or a lambda stands on a line of its own, and so does what follows it
class A {
    void B(int a) {
        if (a > 1) {
            B(1); } else if (a > 0) {
            B(0);
        } else {
            B(2);
        }
        while (a > 1) { a--;
        }
    }
}
//-- becomes
class A
{
    void B(int a)
    {
        if (a > 1)
        {
            B(1);
        }
        else if (a > 0)
        {
            B(0);
        }
        else
        {
            B(2);
        }
        while (a > 1)
        {
            a--;
        }
    }
}
//---- what stands on one line stays on one line
class A { int B() { return 1; } }
record struct C(int X) { public int D() => X; }
class E
{
    void F(int a)
    {
        if (a > 1) return;
        if (a > 0) { return; }
        a = 1; a = 2;
        var g = new E { }; List<int> h = [1, 2];
    }
}
//-- becomes
class A { int B() { return 1; } }
record struct C(int X) { public int D() => X; }
class E
{
    void F(int a)
    {
        if (a > 1) return;
        if (a > 0) { return; }
        a = 1; a = 2;
        var g = new E { }; List<int> h = [1, 2];
    }
}
//---- the { of a switch expression and of an initializer
class A
{
    public int X = 0;
    int B(int a, A c)
    {
        var d = new A {
            X = 1
        };
        var e = c with {
            X = 1
        };
        return a switch {
            1 => 2,
            _ => 3
        };
    }
}
//-- becomes
class A
{
    public int X = 0;
    int B(int a, A c)
    {
        var d = new A
        {
            X = 1
        };
        var e = c with
        {
            X = 1
        };
        return a switch
        {
            1 => 2,
            _ => 3
        };
    }
}
//---- lines are not cut and not joined, and empty lines stay
using Lub;


namespace A;
class B
{

    void C(int first, int second, int third)
    {
        C(first,
            second,


            third);
        C(1, 2,
            3
        );

    }


}
//-- becomes
using Lub;


namespace A;

class B
{

    void C(int first, int second, int third)
    {
        C(first,
            second,


            third);
        C(1, 2,
            3
        );

    }


}
//---- an empty line stands behind a namespace
using Lub;
namespace A;
class B { }
//-- becomes
using Lub;
namespace A;

class B { }
