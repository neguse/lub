// Values as deep in each other as they may stand, and one that holds as much as it may: every step of tcs, C, the VM and .NET get along with them.
namespace Deep;

// Nine deep each.
record struct One<T>(T Of);
record struct Ones<T>(One<One<One<One<One<One<One<One<T>>>>>>>> Of);
union Or<T>(byte, T);
union Ors<T>(byte, Or<Or<Or<Or<Or<Or<Or<Or<T>>>>>>>>);
record struct Two<T>(T A, T B);
record struct Most(Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> A, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<int>>>>>>>>>> B);
union Room(int, Most);
union Tree(int, Fork);
record struct Fork(Tree Left, Tree Right);

static class Program
{
    static Ones<T> In<T>(T value) => new Ones<T>(new One<One<One<One<One<One<One<One<T>>>>>>>>(new One<One<One<One<One<One<One<T>>>>>>>(new One<One<One<One<One<One<T>>>>>>(new One<One<One<One<One<T>>>>>(new One<One<One<One<T>>>>(new One<One<One<T>>>(new One<One<T>>(new One<T>(value)))))))));
    static T Out<T>(Ones<T> one) => one.Of.Of.Of.Of.Of.Of.Of.Of.Of;
    static Ors<T> Put<T>(T value)
    {
        Or<T> a = value;
        Or<Or<T>> b = a;
        Or<Or<Or<T>>> c = b;
        Or<Or<Or<Or<T>>>> d = c;
        Or<Or<Or<Or<Or<T>>>>> e = d;
        Or<Or<Or<Or<Or<Or<T>>>>>> f = e;
        Or<Or<Or<Or<Or<Or<Or<T>>>>>>> g = f;
        Or<Or<Or<Or<Or<Or<Or<Or<T>>>>>>>> h = g;
        return h;
    }
    static T Take<T>(Ors<T> one)
    {
        if (one is Or<Or<Or<Or<Or<Or<Or<Or<T>>>>>>>> a
            && a is Or<Or<Or<Or<Or<Or<Or<T>>>>>>> b
            && b is Or<Or<Or<Or<Or<Or<T>>>>>> c
            && c is Or<Or<Or<Or<Or<T>>>>> d
            && d is Or<Or<Or<Or<T>>>> e
            && e is Or<Or<Or<T>>> f
            && f is Or<Or<T>> g
            && g is Or<T> h
            && h is T inside) return inside;
        throw new Exception("a byte");
    }
    static Two<T> Both<T>(T value) => new Two<T>(value, value);
    static bool Same<T>(T one, T other)
    {
        List<T> all = [one];
        return all.Contains(other);
    }
    static int Sum(Tree tree) => tree switch { int n => n, Fork fork => Sum(fork.Left) + Sum(fork.Right) };

    static void Values()
    {
        var deep = In(In(In(In(In(In(In(In(In(In(In(7)))))))))));
        var same = In(In(In(In(In(In(In(In(In(In(In(7)))))))))));
        var other = In(In(In(In(In(In(In(In(In(In(In(8)))))))))));
        List<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<int>>>>>>>>>>>> all = [deep, other];
        Console.WriteLine($"{deep == same} {deep == other} {all.Contains(other)} {Out(Out(Out(Out(Out(Out(Out(Out(Out(Out(Out(all[1])))))))))))}");
        Dictionary<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<Ones<int>>>>>>>>>>>, int> byDeep = [];
        byDeep[deep] = 1;
        byDeep[other] = 2;
        byDeep[same] = 3;
        Console.WriteLine($"{byDeep.Count} {byDeep[deep]} {byDeep[other]}");
    }

    static void Unions()
    {
        var deep = Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(7)))))))))));
        var same = Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(7)))))))))));
        var other = Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(Put(8)))))))))));
        List<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<int>>>>>>>>>>>> all = [deep, (byte)3, other];
        Console.WriteLine($"{Same(deep, same)} {Same(deep, other)} {all.Contains(other)} {Take(Take(Take(Take(Take(Take(Take(Take(Take(Take(Take(all[2])))))))))))} {all[1] is byte}");
        Dictionary<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<Ors<int>>>>>>>>>>>, int> byDeep = [];
        byDeep[deep] = 1;
        byDeep[other] = 2;
        byDeep[same] = 3;
        Console.WriteLine($"{byDeep.Count} {byDeep[deep]} {byDeep[other]}");
    }

    static void Large()
    {
        Room room = new Most(Both(Both(Both(Both(Both(Both(Both(Both(Both(Both(3)))))))))), Both(Both(Both(Both(Both(Both(Both(Both(Both(Both(4)))))))))));
        List<Room> rooms = [1, room, 2];
        Console.WriteLine($"{Same(rooms[1], room)} {Same(rooms[0], room)} {(rooms[1] is Most most ? most.B.A.A.A.A.A.A.A.A.A.B : 0)} {rooms.Contains(2)} {rooms.Contains(3)}");
        Tree tree = 1;
        for (var i = 0; i < 12; i++) tree = new Fork(tree, tree);
        Console.WriteLine($"{Sum(tree)} {Same(tree, new Fork(tree, tree))}");
    }

    static void Main()
    {
        Values();
        Unions();
        Large();
    }
}
