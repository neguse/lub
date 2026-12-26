// What `tcs format` makes of a file, each case behind a line `//---- title`. Behind `//-- becomes` stands what comes out.
//-- becomes
//---- operators and commas have a space around them or behind them
class A
{
    int B(int a,int b)
    {
        var c=a+b*2-(a%b)/4;
        c+=a  <<  2;
        var d=a<b&&b>=c||!(a==c)?1:-1;
        return c;
    }
}
//-- becomes
class A
{
    int B(int a, int b)
    {
        var c = a + b * 2 - (a % b) / 4;
        c += a << 2;
        var d = a < b && b >= c || !(a == c) ? 1 : -1;
        return c;
    }
}
//---- what stands in front of its value or behind it stays close to it
class A
{
    int B(List < int > xs, int ? most)
    {
        var a = - 1;
        a ++;
        var b = ! xs . Any ();
        var c = (int) 1.5f;
        return xs [ 0 ] + ~ a;
    }
}
//-- becomes
class A
{
    int B(List<int> xs, int? most)
    {
        var a = -1;
        a++;
        var b = !xs.Any();
        var c = (int)1.5f;
        return xs[0] + ~a;
    }
}
//---- a word in front of ( has a space, and a call has none
class A
{
    void B (int a, List<int> xs)
    {
        if(a > 1) B (1, xs);
        while(a > 1) B( 2,xs );
        for(var i = 0;i < 3;i ++) B(i, []);
        foreach(var x in xs) B(x, xs);
        return ;
    }
}
//-- becomes
class A
{
    void B(int a, List<int> xs)
    {
        if (a > 1) B(1, xs);
        while (a > 1) B(2, xs);
        for (var i = 0; i < 3; i++) B(i, []);
        foreach (var x in xs) B(x, xs);
        return;
    }
}
//---- a : has a space on both sides, but not in front of it behind a case or the name of an argument
class A:IB
{
    void C(int a)
    {
        D(a :1, b:2);
        switch (a)
        {
            case 1 :
                break;
        }
    }
}
//-- becomes
class A : IB
{
    void C(int a)
    {
        D(a: 1, b: 2);
        switch (a)
        {
            case 1:
                break;
        }
    }
}
//---- an arrow, a pattern and an initializer
record struct A(int X,int Y);
class B
{
    public int C()=>1;
    int D(List<int> xs, C? c)
    {
        if (c is{ }some) return xs.Select(x=>x*2).Count;
        var a = new A(1,2)with{X=3};
        List<int> e = [ 1,..xs ];
        return a.X switch{ 1 or 2=>1,_=>2 };
    }
}
//-- becomes
record struct A(int X, int Y);
class B
{
    public int C() => 1;
    int D(List<int> xs, C? c)
    {
        if (c is { } some) return xs.Select(x => x * 2).Count;
        var a = new A(1, 2) with { X = 3 };
        List<int> e = [1, .. xs];
        return a.X switch { 1 or 2 => 1, _ => 2 };
    }
}
//---- a value in a text is written like any other, and the text stays as it is
class A
{
    string B(int a) => $"a={ a }, {a+1:F2} { B( a ) }" + "a+b";
}
//-- becomes
class A
{
    string B(int a) => $"a={a}, {a + 1:F2} {B(a)}" + "a+b";
}
//---- space at the end of a line goes away
class A   
{
    int b = 1;	
   
    int c = 2; // d   
}
//-- becomes
class A
{
    int b = 1;

    int c = 2; // d   
}
