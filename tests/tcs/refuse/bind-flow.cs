//---- a variable of a pattern where it did not fit
class Bat { public int Hp = 3; }
union Some(int, string);
static class Tools
{
    static int A(int? a)
    {
        if (a is { } b) { }
        return b; //! b
    }
    static int B(int? a)
    {
        if (a is not { } b) return b; //! b
        return b;
    }
    static int C(int? a) => a is { } b || b > 3 ? 1 : 2; //! b
    static int D(int? a) => a is { } b ? 1 : b; //! b
    static int E(int? a, bool isOpen)
    {
        if (isOpen && a is { } b) return b;
        return b; //! b
    }
    static int F(int? a, bool isOpen)
    {
        if (isOpen || a is { } b) return b; //! b
        return 3;
    }
    static int G(int? a)
    {
        while (a is not { } b) { break; }
        return 3;
    }
    static int H(int? a, bool isOpen)
    {
        if (a is not { } b)
        {
            if (isOpen) return 3;
        }
        return b; //! b
    }
    static int I(int? a) => !(a is { } b) ? b : 3; //! b
    static int J(int? a)
    {
        _ = a is { } b;
        return b; //! b
    }
    static int K(Some some) => some is int a && some is string b ? 1 : a; //! a
    static int L(List<int> all, int? a) => all.Sum(one => a is { } b ? b : b); //! b
    static int M(int? a, bool isOpen)
    {
        if (a is { } b || isOpen)
        {
            b = b + 1; //! b
            return b;
        }
        return 3;
    }
    static int N(int? a, bool isOpen)
    {
        if (a is { } b || isOpen)
        {
            b += 1; //! b has no value here
            return b;
        }
        return 3;
    }
    static int O(int? a, bool isOpen)
    {
        if (a is { } b || isOpen)
        {
            b--; //! b has no value here
            return b;
        }
        return 3;
    }
}
//---- what is certain, and what is only possible
static class Tools
{
    static int A(int? a)
    {
        if (a is not { } b) return 3;
        return b;
    }
    static int B(int? a)
    {
        if (a is not { } b) throw new Exception("none");
        return b;
    }
    static int C(int? a, int? b)
    {
        if (a is not { } c || b is not { } d) return 3;
        return c + d;
    }
    static int D(List<int?> all)
    {
        var sum = 0;
        foreach (var one in all)
        {
            if (one is not { } number) continue;
            sum += number;
        }
        return sum;
    }
    static int E(int? a)
    {
        while (true)
        {
            if (a is { } b) return b;
        }
    }
    static int F(int? a)
    {
        if (a is { } b) return b;
        else b = 3;
        return b;
    }
    static int G() => nothing; //! nothing
}
//---- where no way leads
static class Tools
{
    // A jump that nobody comes to is no way out.
    static int Out(int n)
    {
        while (true)
        {
            return 3;
            break;
        }
    }
    static int Sections(int n)
    {
        switch (n)
        {
            case 1:
                return 3;
                break;
            default:
                return 4;
                break;
        }
    }
    static int A(int? a)
    {
        return 3;
        if (a is not { } b) return b; //! b has no value here
        return b;
    }
    static void B(int? a, List<int> all)
    {
        if (a is not { } b) return;
        return;
        _ = b + 1;
        while (true)
        {
            if (a is not { } c) _ = c; //! c has no value here
            else _ = c;
            _ = all.Any(one => true);
        }
    }
    static int C(int? a, bool isOpen)
    {
        while (isOpen)
        {
            if (a is { } b) break;
            continue;
            return b; //! b has no value here
        }
        return 3;
    }
    static int D(int? a)
    {
        while (true) { }
        return a is { } b ? 3 : b; //! b has no value here
    }
    static int E(int? a, int n)
    {
        switch (n)
        {
            case 1:
                throw new Exception("");
                if (a is { } b) return b;
                return b; //! b has no value here
            default: return 3;
        }
    }
}
//---- ways that do not end
static class Tools
{
    static int A(bool isOpen) //! A
    {
        while (isOpen) return 3;
    }
    static int B(List<int> all) //! B
    {
        foreach (var one in all) return one;
    }
    static int C() //! C
    {
        while (true) break;
    }
    static int D()
    {
        while (true) { }
    }
    static int E(bool isOpen) //! E
    {
        switch (isOpen)
        {
            case true: return 3;
            case false: return 4;
        }
    }
    static int F(bool isOpen)
    {
        switch (isOpen)
        {
            case true: return 3;
            default: return 4;
        }
    }
    static int G() //! G
    {
        if (true) return 3;
    }
    static int H(bool isOpen) //! H
    {
        if (isOpen) return 3;
        else if (!isOpen) return 4;
    }
    static int I()
    {
        outer: while (true)
        {
            while (true) continue outer;
        }
    }
    static int J() //! J
    {
        outer: while (true)
        {
            while (true) break outer;
        }
    }
    static int K() { throw new Exception("never"); }
    static int L() //! L
    {
        for (var i = 0; true; i++) { }
    }
}
