//---- statements that only C# has
class A
{
    static int b = 0;
    static int C(int d)
    {
        do { b++; } while (b < 3); //! there is no do
        try { b++; } catch (Exception e) { b--; } finally { b = 1; } //! there is no try
        lock (b) { b++; } //! there is no lock
        using (var f = Open()) { b++; } //! there is no using in a method
        using var g = Open(); //! there is no using in a method
        goto end; //! there is no goto
        checked { b++; } //! there is no checked
        unchecked { b++; } //! there is no unchecked
        b = unchecked(int.MaxValue + 1); //! there is no unchecked; whole numbers wrap without it, but among constants alone what does not fit is an error: put one into a local first
        unsafe { b++; } //! there is no unsafe
        fixed (int* p = b) { b++; } //! there is no fixed
        yield return 1; //! there is no yield
        await Step(); //! there is no await
        const int H = 1; //! a const stands in a type
        ; //! a ; alone is no statement
        return b;
    }
    static int I = 1;
}
//---- the rest of statements that only C# has
class A
{
    static void B(int c)
    {
        catch { c++; } //! there is no catch
        c++;
        finally { c++; } //! there is no finally
        scoped var d = c; //! there is no scoped
        try c++; //! there is no try
        extern alias E; //! there is no extern
        c = c + 1;
    }
}
//---- a catch and a finally that stand before the end of the try
class A
{
    static void B(int c)
    {
        try { c++; catch } (Exception e) { c--; } //! there is no try //! there is no catch //! expected )
    }
    static void F(int c)
    {
        try { c++; finally } { c--; } //! there is no try //! there is no finally
    }
}
//---- variables
class A
{
    static void B(int c)
    {
        int d; //! gets its value where it is made
        var e; //! gets its value where it is made
        int f = 1, g = 2; //! one variable
        int h, i; //! one variable
        (int j, int k) = (1, 2); //! expected
        (c, d) = (d, c); //! var (a, b) = ...;
        var (l) = 1; //! two parts or more
        var (m, (n, o)) = 1; //! expected a name or _
        var (p, q); //! expected =
        ref int r = ref c; //! there is no ref
        int[] s = [1]; //! there are no arrays
        uint t = 1; //! there is no uint
        Cave.World u = 1; //! a name of one word
        int is = 1; //! is a word of C#
        var _ = 1; //! _ is no name
        c = 1;
    }
}
//---- assignments
class A
{
    static int b = 0;
    static void C(int d)
    {
        ++b; //! x++;
        --b; //! x--;
        b = d = 1; //! an assignment is a statement
        b = d++; //! x++ and x-- are statements
        b = 1 + d--; //! x++ and x-- are statements
        d + 1; //! a value alone is no statement
        d; //! a value alone is no statement
        (d) = 1; //! without ( ) around it
        C(d) = 1; //! only a variable, a field or an element
        1 = d; //! only a variable, a field or an element
        (C(d)); //! a value alone is no statement
        new A { }; //! a value alone is no statement
        "a"; //! a value alone is no statement
        this = 1; //! only a variable, a field or an element
        if (d = 1) d = 2; //! an assignment is a statement
        while (d++ < 3) d = 2; //! x++ and x-- are statements
        _ += 1; //! expected =
        d =+ 1; //! there is no + in front
    }
}
//---- what no statement begins with
class A
{
    static void B(int c)
    {
        in c; //! expected a statement
        is 3; //! expected a statement
        , c = 3; //! expected a statement
    }
}
//---- if and switch
class A
{
    static void B(int c)
    {
        if c == 1 return; //! expected (
        if (c == 1) var d = 1; //! a variable is made in a block
        if (c == 1) int e = 1; //! a variable is made in a block
        if (c == 1); //! a ; alone is no statement
        if (c == 1) { } else; //! a ; alone is no statement
        else c = 1; //! has no if in front
        if () c = 1; //! expected a value
        if (c == 1 c = 2; //! expected )
        switch (c) { } //! expected case or default
        switch (c)
        {
            case 1: //! has statements
            case 2: return;
            case _: return; //! default:
        }
        switch (c)
        {
            case 1 when c > 1: return; //! there is no when
            case > 1: return; //! no patterns with < and >
            case 1 and 2: return; //! there is no and
            default: goto case 1; //! there is no goto
        }
        switch (c, c) //! switch ((a, b))
        {
            case (1, 2): return;
            default: return;
        }
    }
}
//---- a statement that has been forgotten
class A
{
    static void B(int c)
    {
        if (c == 1) //! expected a statement
    }
    static void C(List<int> d)
    {
        foreach (var e in d) //! expected a statement
    }
    static int D(int e)
    {
        if (e == 1) return 1;
        else //! expected a statement
    }
    static int F(int e)
    {
        switch (e)
        {
            case 1: while (e > 2) //! expected a statement
            case 2: return 1;
            default: return 2;
        }
    }
    static int G() => 1;
}
//---- loops
class A
{
    static void B(List<int> c)
    {
        for (;;) { } //! a for makes its own variable
        for (var i = 0; ; i++) { } //! a for has a condition
        for (var i = 0; i < 3;) { } //! a for has a step
        for (var i = 0, j = 1; i < 3; i++) { } //! one variable
        for (var i = 0; i < 3; i++, i--) { } //! a for has one step
        for (i = 0; i < 3; i++) { } //! a for makes its own variable
        for (var i = 0; i < 3; ++i) { } //! x++;
        for (var i = 0; i < 3; i) { } //! a value alone is no statement
        foreach (int d in c) { } //! a foreach is written with var
        foreach (d in c) { } //! a foreach is written with var
        foreach ((int e, int f) in c) { } //! a foreach is written with var
        foreach (var d of c) { } //! expected in
        foreach (var (d) in c) { } //! two parts or more
        while c.Count > 1 { } //! expected (
        for (var i = 0; i < 3; i++) var g = 1; //! a variable is made in a block
        c.Add(1);
    }
}
//---- names of loops
class A
{
    static void B(List<int> c)
    {
        d: c.Add(1); //! only a loop has a name
        e: { } //! only a loop has a name
        if (c.Count > 1) f: while (true) break f; //! a loop with a name stands in a block
        while (true) g: while (true) break g; //! a loop with a name stands in a block
        if (c.Count > 1) return;
        else h: while (true) break h; //! a loop with a name stands in a block
        break 1; //! expected ;
        continue while; //! expected ;
        i: j: while (true) break; //! only a loop has a name
    }
}
//---- methods in methods
class A
{
    static int B(int c)
    {
        int D(int e) => e; //! a method stands in a type
        static int F(int e) //! a method stands in a type
        {
            return e;
        }
        void G() { } //! a method stands in a type
        T H<T>(T e) => e; //! a method stands in a type
        return D(c);
    }
}
//---- throw
class A
{
    static int B(int c)
    {
        throw; //! throw new Exception
        throw new Failure("a"); //! throw new Exception
        throw new Exception(); //! expected a value
        throw new Exception("a", 1); //! expected )
        throw c; //! throw new Exception
        c = c + throw new Exception("a"); //! a throw stands as a statement
        return throw new Exception("a"); //! a throw stands as a statement
    }
}
//---- words of C# with statements behind them
class A
{
    static void B(int c, List<int> d)
    {
        do c++; while (c < 3); //! there is no do
        do { c++; } while (c < 4); //! there is no do
        try { c = 1; } //! there is no try
        catch (Exception e) when (e != null) { c = 2; }
        finally { goto f; } //! there is no goto
        for (ref int g = ref c; g < 3; g++) { } //! there is no ref
        foreach (ref var h in d) { goto i; } //! there is no ref //! there is no goto
        c = 5 //! expected ;
    }
    static int J(int k)
    {
        switch (k)
        {
            default: return 1; //! default stands behind all the others
            case 1: return 2;
        }
    }
}
