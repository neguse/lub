namespace TinyCs.Tests;

// The diagnostics of a compile are sorted by (file in the order the host gave them, start offset, code, message), and a diagnostic that is the same
// in all of these is reported once. A construct that fails to parse is a missing name, a missing type, a missing body or an expression the parser kept
// nothing of, and one that fails to bind is an error type, a body with no node for it, or a statement with an error: what follows from it reports nothing more,
// so a diagnostic that only an earlier error caused does not exist
public class DiagnosticOrderTests
{
    // The C# error of the binder (CS0029) and the refusal of the subset checks (TCS1001) at one place are sorted by code, two refusals there by message.
    // The four `+` and `*` nodes that start at `3000000000u` refuse UIntArithmetic once. b.cs is given first, so its diagnostics come first
    [Fact]
    public void Diagnostics_AreSortedByFileStartCodeAndMessage_AndDeduplicated()
    {
        var result = Checker.Check(
            [
                """
                public static class B
                {
                    public static uint M(uint d) { string s = 3000000000u; return 3000000000u * d + d * 2u + d; }
                }
                """,
                "public static class A { public static int N() => Missing; }",
            ],
            ["b.cs", "a.cs"]);

        Assert.Equal(
            [
                "b.cs(3,47): error CS0029: Cannot implicitly convert type 'uint' to 'string'",
                "b.cs(3,47): error TCS1001: unsupported syntax: UIntRange",
                "b.cs(3,67): error TCS1001: unsupported syntax: UIntArithmetic",
                "b.cs(3,67): error TCS1001: unsupported syntax: UIntRange",
                "b.cs(3,85): error TCS1001: unsupported syntax: UIntArithmetic",
                "a.cs(1,50): error CS0103: The name 'Missing' does not exist in the current context",
            ],
            result.Errors);
    }

    public static TheoryData<string, string[]> Cascades => new()
    {
        // An expression whose type is an error: its member, its call and the conversion of its value report nothing more
        {
            """
            public static class P
            {
                public static int Run()
                {
                    var made = Missing.Make();
                    int n = made.Size;
                    return n + made.Count();
                }
            }
            """,
            ["(5,20): error CS0103: The name 'Missing' does not exist in the current context"]
        },
        // A member with a default implementation needs no implementation, and an explicit implementation implements its member (no CS0535)
        {
            """
            public interface IShape { int Area() => 0; }
            public interface ICount { int Count(); }
            public class Square : IShape, ICount { int ICount.Count() => 4; }
            """,
            [
                "(1,27): error TCS1001: unsupported syntax: InterfaceDefaultMember",
                "(3,44): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation",
            ]
        },
        // A refused local function is a local of an error type in its block: a call of it is not an unknown name
        {
            """
            public static class P
            {
                public static int Run(int n)
                {
                    int Twice(int v) => v * 2;
                    return Twice(n);
                }
            }
            """,
            ["(5,13): error TCS1001: unsupported syntax: LocalFunctionStatement"]
        },
        // A value that goes to a place of a refused type (the return of a host type) has no node and no refusal of its own
        {
            """
            using System.IO;
            public static class P
            {
                static Stream Open() => null;
            }
            """,
            ["(4,12): error TCS1002: unsupported API: System.IO.Stream"]
        },
        // A refused type is an error type: the initializer, the indexing and the default value of a multidimensional array or a wide tuple report nothing more
        {
            """
            public static class P
            {
                public static int Run()
                {
                    int[,] grid = new int[2, 2] { { 1, 2 }, { 3, 4 } };
                    grid[0, 1] = 5;
                    var more = new int[,] { { 6 } };
                    (int, int, int, int, int, int, int, int) wide = default;
                    return grid[1, 1] + more[0, 0] + wide.Item1;
                }
            }
            """,
            [
                "(5,9): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(5,32): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(7,24): error TCS1001: unsupported syntax: MultiDimensionalArray",
                "(8,9): error TCS1001: unsupported syntax: TupleArity",
            ]
        },
        // A member of a BCL type outside the subset is a member that type has, also where a property pattern names it: no C# error about a missing member
        {
            """
            using System.Collections.Generic;
            public static class P
            {
                public static bool Run(ICollection<int> c)
                {
                    return c is { Count: 3 };
                }
            }
            """,
            ["(6,23): error TCS1002: unsupported API: System.Collections.Generic.ICollection<T>.Count"]
        },
        // A statement the binder has no node for is reported once: by the layer that refused the form (no "conversion from int to long", no "pattern constant")
        {
            """
            public static class P
            {
                public static bool Run(object o)
                {
                    long x = 1;
                    return o is 5;
                }
            }
            """,
            [
                "(5,9): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
                "(6,21): error TCS1001: unsupported syntax: BoxedValuePattern(int)",
            ]
        },
        // A member whose name is missing after its type is incomplete and declares nothing: no member named '', no field of type void, no type that is a name read after it
        {
            """
            public class P
            {
                static void? F;
                static int? ? V = 7;
                public static void? Main() { }
            }
            """,
            [
                "(3,16): error CS1001: Identifier expected",
                "(3,19): error CS1001: Identifier expected",
                "(4,17): error CS1001: Identifier expected",
                "(4,21): error CS1001: Identifier expected",
                "(5,23): error CS1001: Identifier expected",
                "(5,29): error CS1001: Identifier expected",
            ]
        },
        // Malformed text the parser reads on as Roslyn does, reported where Roslyn reports it and nothing after it: a type whose `>` is missing before the name it
        // declares, an argument list whose `,` is missing, a case label outside a switch (reported after the token before it), an object initializer whose member
        // has no name, and a predefined type that is not the receiver of a member
        {
            """
            using System.Collections.Generic;
            public class C { public int A; }
            public static class P
            {
                static void Use(int a, int b) { }
                public static void Main()
                {
                    List<int x = null;
                    Use(1 2);
                    int y = 1;
                    case 1: y = 2;
                    var c = new C { = 2 };
                    var t = int;
                    System.Console.WriteLine(x.Count + y + c.A);
                }
            }
            """,
            [
                "(8,18): error CS1003: Syntax error, '>' expected",
                "(9,15): error CS1003: Syntax error, ',' expected",
                "(10,19): error CS1003: Syntax error, 'switch' expected",
                "(12,25): error CS1525: Invalid expression term '='",
                "(13,17): error CS1525: Invalid expression term 'int'",
            ]
        },
        // A body that is missing (the parameters stop before it) is not the body of a member declared without one
        {
            """
            public class P
            {
                static void F(int? ? v) { }
            }
            """,
            [
                "(3,24): error CS1001: Identifier expected",
                "(3,27): error CS1001: Identifier expected",
                "(3,29): error CS1031: Type expected",
            ]
        },
        // A list with an element the parser could not read has no count: the call, the delegate invocation, the overload outside the subset,
        // the element of a dictionary initializer, the deconstruction, the indexing and the lambda it is the list of report nothing about it
        {
            """
            using System.Collections.Generic;
            public class C { public C(int v) { } }
            public static class P
            {
                static int Read(int x) => x;
                public static void Run(int[] a)
                {
                    int r = Read(7,);
                    var c = new C(7,);
                    System.Func<int, int> f = x => x;
                    int s = f(7,);
                    System.Console.WriteLine(7,);
                    var d = new Dictionary<int, int> { { 1, 2, }, { 1, , 2 } };
                    var (p, q,) = (3, 4);
                    int i, j, k;
                    (i, (j, k,)) = (3, (4, 5));
                    int e = a[1,];
                    System.Func<int, int> g = (x,) => x;
                }
            }
            """,
            [
                "(8,24): error CS1525: Invalid expression term ')'",
                "(9,25): error CS1525: Invalid expression term ')'",
                "(11,21): error CS1525: Invalid expression term ')'",
                "(12,36): error CS1525: Invalid expression term ')'",
                "(13,52): error CS1525: Invalid expression term '}'",
                "(13,60): error CS1525: Invalid expression term ','",
                "(14,19): error CS1001: Identifier expected",
                "(16,19): error CS1525: Invalid expression term ')'",
                "(17,21): error CS1525: Invalid expression term ']'",
                "(18,38): error CS1001: Identifier expected",
            ]
        },
        // A name, an operand, a pattern, the type of a creation, a format and a constant the parser could not read bind to nothing that is reported:
        // no clash of two missing parameter names, no member '' of a type or a namespace, no operator on an error, no constant expected, no target-typed new()
        {
            """
            public static class P
            {
                static void Use(int, int) { }
                public static void Run(object o, int n, int? m)
                {
                    var x = new int ?? ();
                    m ??= ;
                    var y = n. ;
                    var z = o is ;
                    var w = n is > ;
                    var q = new ;
                    var s = n.ToString(;
                    const int c = ;
                    var u = System. ;
                }
                enum E { A = , B }
            }
            """,
            [
                "(3,24): error CS1001: Identifier expected",
                "(3,29): error CS1001: Identifier expected",
                "(6,25): error CS1526: A new expression requires an argument list or an initializer",
                "(6,29): error CS1525: Invalid expression term ')'",
                "(7,15): error CS1525: Invalid expression term ';'",
                "(8,20): error CS1001: Identifier expected",
                "(9,22): error CS1525: Invalid expression term ';'",
                "(10,24): error CS1525: Invalid expression term ';'",
                "(11,21): error CS1031: Type expected",
                "(12,28): error CS1525: Invalid expression term ';'",
                "(13,23): error CS1525: Invalid expression term ';'",
                "(14,25): error CS1001: Identifier expected",
                "(16,18): error CS1525: Invalid expression term ','",
            ]
        },
        // An expression that is missing before a keyword ends before it: the statement the keyword starts is read as one, not as the rest of an expression
        {
            """
            public static class P
            {
                static int Read(int x) => x;
                public static int Run()
                {
                    Read(
                    return 0;
                }
            }
            """,
            ["(7,9): error CS1525: Invalid expression term 'return'"]
        },
        // A refused declaration still declares what it declares. The parts of a partial type are one type: a member of one part is named in another
        {
            """
            partial class P
            {
                public static int Run() => Twice(Count);
            }
            partial class P
            {
                static int Count = 2;
                static int Twice(int n) => n * 2;
            }
            """,
            [
                "(1,1): error TCS1001: unsupported syntax: PartialTypeDeclaration",
                "(5,1): error TCS1001: unsupported syntax: PartialTypeDeclaration",
            ]
        },
        // The top-level statements are a part of the partial type Program
        {
            """
            System.Console.WriteLine(Twice(Count));
            partial class Program
            {
                static int Count = 2;
                static int Twice(int n) => n * 2;
            }
            """,
            ["(2,1): error TCS1001: unsupported syntax: PartialTypeDeclaration"]
        },
        // A type with a refused base: what C# finds through the base (a member, the conversion to the base, the implementation of an interface member,
        // the enumerator, an object initializer of a base member) is an error that is not reported
        {
            """
            using System.Collections.Generic;
            public interface IShape { int Area(); }
            public class Base : IShape { public int Size; public int Area() => Size; }
            public class Derived : Base, IShape
            {
                public int Twice() => Size * 2;
            }
            public class Items : List<int>
            {
                public int Sum() { int s = 0; foreach (var i in this) s += i; return s + Count; }
            }
            public static class P
            {
                public static int Run()
                {
                    Base b = new Derived { Size = 3 };
                    var d = (Derived)b;
                    return d.Area() + d.Twice() + d.Size;
                }
            }
            """,
            [
                "(4,24): error TCS1001: unsupported syntax: ClassInheritance(Base)",
                "(8,22): error TCS1001: unsupported syntax: ClassInheritance(System.Collections.Generic.List<int>)",
            ]
        },
        // A call that only the expanded form of a refused params parameter applies to
        {
            """
            public static class P
            {
                static int Sum(params int[] xs) => xs.Length;
                public static int Run() => Sum(1, 2, 3) + Sum();
            }
            """,
            ["(3,20): error TCS1001: unsupported syntax: ParamsParameter"]
        },
        // A type parameter of the generic type a refused nested type is nested in is an error type in it
        {
            "public class G<T> { public class Inner { public T Value; } }",
            ["(1,21): error TCS1001: unsupported syntax: NestedTypeInGenericType"]
        },
        // A constant as a refused double has no value: the relational patterns of it are not reported
        {
            """
            public static class P
            {
                public static string Classify(double d) => d switch { < -4.0 => "low", > 10 => "high", _ => "ok" };
            }
            """,
            [
                "(3,35): error TCS1001: unsupported syntax: DoubleType (numbers are int and float)",
                "(3,62): error TCS1001: unsupported syntax: DoubleLiteral (write a float literal with the f suffix)",
            ]
        },
        // The variables a refused list or tuple pattern declares are locals of an error type
        {
            """
            using System.Collections.Generic;
            public static class P
            {
                public static int Run(List<int> xs, (int, int) t)
                {
                    if (xs is [_, var second, ..]) return second;
                    if (t is (var a, var b)) return a + b;
                    if (t is (1, +)) return 1;
                    return 0;
                }
            }
            """,
            [
                "(6,19): error TCS1001: unsupported syntax: ListPattern",
                "(7,18): error TCS1001: unsupported syntax: TuplePattern",
                "(8,18): error TCS1001: unsupported syntax: TuplePattern",
            ]
        },
        // A refused event and a refused indexer declare their members, of an error type: their uses, and the implementations of an interface's, report nothing more
        {
            """
            public delegate void Handler(int x);
            public interface INotify { event Handler Changed; int this[int i] { get; } }
            public class Model : INotify
            {
                public event Handler Changed;
                public int this[int i] => i;
                public void Touch() { Changed?.Invoke(1); }
            }
            public class Other : INotify
            {
                event Handler INotify.Changed { add { } remove { } }
                int INotify.this[int i] => i;
            }
            public static class P
            {
                public static int Run(Model m, INotify n)
                {
                    m.Changed += x => { };
                    n.Changed -= null;
                    return m[1] + n[2];
                }
            }
            """,
            [
                "(1,8): error TCS1001: unsupported syntax: DelegateDeclaration",
                "(2,28): error TCS1001: unsupported syntax: EventDeclaration",
                "(2,55): error TCS1001: unsupported syntax: member: IndexerDeclaration",
                "(5,5): error TCS1001: unsupported syntax: EventDeclaration",
                "(6,16): error TCS1001: unsupported syntax: member: IndexerDeclaration",
                "(11,5): error TCS1001: unsupported syntax: EventDeclaration",
                "(12,9): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation",
            ]
        },
        // A refused conversion operator, indexer and operator, and an operator of an interface (of a constraint), declare their members: what they give is an error
        {
            """
            public struct Meters
            {
                public int Value;
                public static implicit operator Meters(int v) => new Meters { Value = v };
                public int this[int i] => Value;
                public static Meters operator ++(Meters m) => m;
            }
            public interface IAdd<T> where T : IAdd<T> { static abstract T operator +(T a, T b); }
            public static class P
            {
                public static int Run()
                {
                    Meters m = 5;
                    m++;
                    return m[0];
                }
                static U Sum<U>(U a, U b) where U : IAdd<U> => a + b;
            }
            """,
            [
                "(4,5): error TCS1001: unsupported syntax: ConversionOperatorDeclaration",
                "(5,16): error TCS1001: unsupported syntax: StructMember(IndexerDeclaration)",
                "(6,5): error TCS1001: unsupported syntax: OperatorDeclaration(++)",
                "(8,46): error TCS1001: unsupported syntax: InterfaceOperatorDeclaration",
            ]
        },
        // A name qualified with a refused alias names what the alias target has, and `global::` names the type that a parameter of the name hides.
        // Each alias is refused where it is written, in the type of a local and in the type a new makes
        {
            """
            using G = System.Collections.Generic;
            public class A { public static int X; }
            public static class P
            {
                public static int Run(int A)
                {
                    global::A.X += A;
                    G::List<int> xs = new G::List<int>();
                    return xs.Count;
                }
            }
            """,
            ["(8,9): error TCS1001: unsupported syntax: AliasQualifiedName", "(8,31): error TCS1001: unsupported syntax: AliasQualifiedName"]
        },
        // A type parameter of a refused explicit implementation has the constraints of the member it implements, with the type arguments of the interface it names,
        // as in C#: its conversion to the class of its constraint is the one C# has, which the subset has no node for, as anywhere else
        {
            """
            public interface I<Z> { void H<T>(T t) where T : Z; }
            public class C : I<string>
            {
                void I<string>.H<T>(T t) { string s = t; }
            }
            """,
            ["(4,10): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation", "(4,43): error TCS1001: unsupported syntax: conversion from T to string"]
        },
        // A row that refuses a construct for every output leaves it without a node, and the binder says nothing more of it: `+=` of a delegate (no
        // "assignment += on delegate"), a struct put into an interface (the row decides before the conversion: no "conversion from M to IShape"),
        // a number read out of an object by a pattern (no "pattern variable of int on object"), an out argument that is no local of a method of the program
        // (no "out argument that is not a local", which the row of out arguments says)
        {
            """
            using System;
            public interface IShape { int Area(); }
            public struct M : IShape { public int X; public int Area() => X; }
            public static class P
            {
                static int _f;
                static void Try(out int x) { x = 1; }
                public static int Run(object o)
                {
                    Action a = () => { };
                    a += () => { };
                    IShape s = new M { X = 3 };
                    Try(out _f);
                    return o switch { int n when n > 0 => n, _ => s.Area() };
                }
            }
            """,
            [
                "(11,9): error TCS1001: unsupported syntax: DelegateCombine",
                "(12,20): error TCS1001: unsupported syntax: StructBoxing",
                "(13,13): error TCS1001: unsupported syntax: OutArgumentNotDeclaration",
                "(14,27): error TCS1001: unsupported syntax: BoxedValuePattern(int)",
            ]
        },
        // What the parser kept nothing of has no count and no node: a list of targets with a missing one, a pair of an initializer with a missing expression
        {
            """
            using System.Collections.Generic;
            public static class P
            {
                public static void Run()
                {
                    int a, b, c;
                    (a, (b, c,)) = (3, (4, 5));
                    var d = new Dictionary<int, int> { { 1, , 2 } };
                }
            }
            """,
            ["(7,19): error CS1525: Invalid expression term ')'", "(8,49): error CS1525: Invalid expression term ','"]
        },
        // The body of a lambda is an operand of the lambda: an error in it leaves the lambda, and the cast of it, without a node, and says nothing more
        {
            """
            using System;
            public static class P
            {
                public static int Run()
                {
                    int value = ((Func<int>)(() =>
                    {
                        int n = "s";
                        return n;
                    }))();
                    return value;
                }
            }
            """,
            ["(8,21): error CS0029: Cannot implicitly convert type 'string' to 'int'"]
        },
        // A long is refused where it comes into the program (here the types written): a name of a variable of it has no node and refuses nothing more
        {
            """
            public static class P
            {
                public static long Sum(long value, long other)
                {
                    return value + other;
                }
            }
            """,
            [
                "(3,19): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
                "(3,28): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
                "(3,40): error TCS1001: unsupported syntax: LongType (numbers are int and float)",
            ]
        },
        // A const whose value the constants pass did not find reported why where it is declared: a name of it, alone or on its type, refuses nothing more
        {
            """
            public static class P
            {
                const int X = Undefined + 1;
                public static int Run() => X * 2 + P.X;
            }
            """,
            ["(3,19): error CS0103: The name 'Undefined' does not exist in the current context"]
        },
        // A switch expression with an arm whose value failed has the error type: no arm is converted to the type the others chose, and the expression to nothing
        {
            """
            public static class P
            {
                public static int Run(int k) { int r = k switch { 1 => undefinedU, 2 => 2.5f, _ => 0 }; return r; }
            }
            """,
            ["(3,60): error CS0103: The name 'undefinedU' does not exist in the current context"]
        },
        // A lambda whose body has an error with the parameters of an overload does not apply to it. When it applies to none, it reports the errors of its body
        // with the overload it has the fewest with (K: CS0103, not also CS1061 of int), and the call reports nothing; when it applies to one, that one is chosen
        {
            """
            using System;
            public class K { public int V; }
            public static class P
            {
                static int M(Func<int, int> f) => f(1);
                static int M(Func<K, int> f) => 2;
                public static int Run() { return M(x => x.V + undefinedR) + M(x => x.V); }
            }
            """,
            ["(7,51): error CS0103: The name 'undefinedR' does not exist in the current context"]
        },
    };

    [Theory]
    [MemberData(nameof(Cascades))]
    public void ADiagnosticOnlyAnEarlierErrorCaused_DoesNotExist(string source, string[] expected)
    {
        Assert.Equal(expected, Checker.Check([source]).Errors);
    }

    // A refusal is reported where it is made, whatever else is reported: a C# error in the same statement (CS0103 in the body of the foreach), or after it,
    // does not hide the refusal of the foreach (TCS1001: a foreach deconstructs no Dictionary)
    [Fact]
    public void ARefusal_IsReportedWhetherACSharpErrorIsInItsStatementOrInTheNext()
    {
        const string inside = """
            using System.Collections.Generic;
            public static class P
            {
                public static int Run(Dictionary<int, int> d)
                {
                    int n = 0;
                    foreach (var (k, v) in d) { int q = missing; n += k; }
                    return n;
                }
            }
            """;
        string after = inside.Replace("foreach (var (k, v) in d) { int q = missing; n += k; }", "foreach (var (k, v) in d) { n += k; } int q = missing;");
        Assert.Equal(
            ["(7,9): error TCS1001: unsupported syntax: foreach deconstruction over Dictionary", "(7,45): error CS0103: The name 'missing' does not exist in the current context"],
            Checker.Check([inside]).Errors);
        Assert.Equal(
            ["(7,9): error TCS1001: unsupported syntax: foreach deconstruction over Dictionary", "(7,55): error CS0103: The name 'missing' does not exist in the current context"],
            Checker.Check([after]).Errors);
    }

    // Each refusal is reported where it is made, also when another diagnostic is in its statement: the refusal of a foreach that deconstructs the type of a collection
    // whose expression has a refused argument, and the refusal of an interpolation next to the C# error of the constant it is the value of
    public static TheoryData<string, string[]> Unhidden => new()
    {
        {
            """
            using System.Collections.Generic;
            public static class P
            {
                static Dictionary<int, int> Get(int x) => new Dictionary<int, int>();
                public static int Run()
                {
                    int n = 0;
                    foreach (var (k, v) in Get((int)5L)) { n += k; }
                    return n;
                }
            }
            """,
            [
                "(8,9): error TCS1001: unsupported syntax: foreach deconstruction over Dictionary",
                "(8,41): error TCS1001: unsupported syntax: integer literal out of the int / uint range",
            ]
        },
        {
            """
            public static class P
            {
                const string X = $"{null}";
                public static string Run() => X;
            }
            """,
            [
                "(3,22): error CS0133: The expression being assigned to 'X' must be constant",
                "(3,22): error TCS1001: unsupported syntax: interpolation of null",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Unhidden))]
    public void ARefusal_IsReportedWhateverElseItsStatementHas(string source, string[] expected)
    {
        Assert.Equal(expected, Checker.Check([source]).Errors);
    }

    // A syntax error does not hide what the rest of the program has: the refusal of the `as` and the C# error of another member are reported beside it
    [Fact]
    public void ASyntaxError_DoesNotHideARefusalOrACSharpErrorElsewhere()
    {
        var result = Checker.Check(["""
            public static class Q
            {
                public static int Bad() { int x = ; return 0; }
                public static object Box() { object o = new Q2(); return o as Q2; }
                public static int Wrong() { string s = 1; return 0; }
            }
            public class Q2 { }
            """]);

        Assert.Equal(
            [
                "(3,39): error CS1525: Invalid expression term ';'",
                "(4,62): error TCS1001: unsupported syntax: as Q2",
                "(5,44): error CS0029: Cannot implicitly convert type 'int' to 'string'",
            ],
            result.Errors);
    }

    // A refused static constructor and a refused destructor declare nothing a program can name, and their bodies bind: what the subset leaves out in them
    // and C#'s errors in them are reported, as Roslyn reports the error
    [Fact]
    public void TheBodyOfARefusedStaticConstructorOrDestructor_ReportsWhatIsInIt()
    {
        var result = Checker.Check(["""
            public class C
            {
                static C() { double d = 1; }
                ~C() { string s = 1; }
            }
            """]);

        Assert.Equal(
            [
                "(3,5): error TCS1001: unsupported syntax: StaticConstructor",
                "(3,18): error TCS1001: unsupported syntax: DoubleType (numbers are int and float)",
                "(4,5): error TCS1001: unsupported syntax: DestructorDeclaration",
                "(4,23): error CS0029: Cannot implicitly convert type 'int' to 'string'",
            ],
            result.Errors);
    }

    // The statement table of the binder refuses each statement it has no row for where it is written. What the statement declares is declared (the variable of
    // a using declaration in the rest of its block), and the statements and expressions inside it bind: their C# errors are those Roslyn reports, and a type the
    // subset leaves out (the exception a catch or a throw names) is refused where it is written
    [Fact]
    public void TheStatementTable_RefusesWhatItHasNoRowFor_AndBindsWhatIsInIt()
    {
        var result = Checker.Check(["""
            using System;
            using System.Collections.Generic;
            public class R { public void Dispose() { } }
            public static class P
            {
                static readonly string Gate = "";
                public static IEnumerable<int> Items(int n)
                {
                    yield return n;
                    yield break;
                }
                public static async void Wait(int n)
                {
                    await n;
                    await using (var r = new R()) { string f = 5; }
                    await foreach (var x in Items(n)) { string g = x; }
                }
                public static int Run(int n)
                {
                    try { string a = 1; } catch (Exception e) when (e != null) { int b = ""; } finally { n++; }
                    lock (Gate) { string c = 2; }
                    using (var r = new R()) { string d = 3; }
                    using var q = new R();
                    q.Missing();
                    checked { n = n + 1; }
                    unchecked { n = n * 2; }
                    unsafe { n--; }
                    int Twice(int x) => x * 2;
                    if (n > 3) goto done;
                    n = Twice(n);
                done:
                    if (n < 0) throw new Exception("negative");
                    return n;
                }
            }
            """]);

        Assert.Equal(
            [
                "(9,9): error TCS1001: unsupported syntax: YieldReturnStatement",
                "(10,9): error TCS1001: unsupported syntax: YieldBreakStatement",
                "(14,9): error TCS1001: unsupported syntax: AwaitExpression",
                "(15,9): error TCS1001: unsupported syntax: AwaitExpression",
                "(15,52): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(16,9): error TCS1001: unsupported syntax: AwaitExpression",
                "(20,9): error TCS1001: unsupported syntax: TryStatement",
                "(20,26): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(20,38): error TCS1002: unsupported API: System.Exception",
                "(20,78): error CS0029: Cannot implicitly convert type 'string' to 'int'",
                "(21,9): error TCS1001: unsupported syntax: LockStatement",
                "(21,34): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(22,9): error TCS1001: unsupported syntax: UsingStatement",
                "(22,46): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(23,9): error TCS1001: unsupported syntax: UsingDeclaration",
                "(24,9): error CS1061: 'R' does not contain a definition for 'Missing'",
                "(25,9): error TCS1001: unsupported syntax: CheckedStatement",
                "(26,9): error TCS1001: unsupported syntax: UncheckedStatement",
                "(27,9): error TCS1001: unsupported syntax: UnsafeStatement",
                "(28,13): error TCS1001: unsupported syntax: LocalFunctionStatement",
                "(29,20): error TCS1001: unsupported syntax: GotoStatement",
                "(31,5): error TCS1001: unsupported syntax: LabeledStatement",
                "(32,20): error TCS1001: unsupported syntax: ThrowStatement",
                "(32,30): error TCS1002: unsupported API: System.Exception",
            ],
            result.Errors);
    }

    // The expression table of the binder refuses each expression it has no row for where it is written (a range and an index from the end at their operators,
    // an anonymous type at its brace, a named argument at its name), and the expression is an error. What is inside binds: its C# errors are those Roslyn
    // reports, and a type the subset leaves out (the exception a throw makes) is refused. An attribute's arguments are not bound: typeof in them makes no Type
    [Fact]
    public void TheExpressionTable_RefusesWhatItHasNoRowFor_AndBindsWhatIsInIt()
    {
        var result = Checker.Check(["""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using G = System.Collections.Generic;
            public class B { public virtual int F() => 1; }
            [System.Diagnostics.DebuggerTypeProxy(typeof(B))]
            public class D : B
            {
                public override int F() => base.F() + 1;
                static int Use(int a, int b) => a - b;
                public static int Run(int[] xs, List<int> ys, int n)
                {
                    int last = xs[^1];
                    int hat = ^n;
                    var part = xs[1..n];
                    var all = 0..;
                    var name = typeof(D).Name;
                    int size = sizeof(int);
                    var p = &n;
                    var q = new { X = 1, ys.Count };
                    List<int> zs = [1, ..ys];
                    Func<int, int> f = delegate (int x) { string s = x; return x; };
                    int r = n > 0 ? n : throw new Exception("negative");
                    var odd = from y in ys where y % 2 == 1 select y * 2;
                    ref int first = ref xs[0];
                    first = ref xs[1];
                    G::List<int> g = null;
                    return Use(b: 1, a: n);
                }
            }
            """]);

        Assert.Equal(
            [
                "(5,18): error TCS1001: unsupported syntax: VirtualMember",
                "(7,18): error TCS1001: unsupported syntax: ClassInheritance(B)",
                "(9,5): error TCS1001: unsupported syntax: OverrideMember",
                "(9,32): error TCS1001: unsupported syntax: BaseMemberAccess",
                "(13,23): error TCS1001: unsupported syntax: IndexExpression",
                "(14,19): error TCS1001: unsupported syntax: unary '^'",
                "(15,24): error TCS1001: unsupported syntax: RangeExpression",
                "(16,20): error TCS1001: unsupported syntax: RangeExpression",
                "(17,20): error TCS1001: unsupported syntax: TypeOfExpression",
                "(18,20): error TCS1001: unsupported syntax: expression: SizeOfExpression",
                "(19,17): error TCS1001: unsupported syntax: unary '&'",
                "(20,21): error TCS1001: unsupported syntax: AnonymousObjectCreationExpression",
                "(21,28): error TCS1001: unsupported syntax: SpreadElement",
                "(22,28): error TCS1001: unsupported syntax: expression: AnonymousMethodExpression",
                "(22,58): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(23,29): error TCS1001: unsupported syntax: expression: ThrowExpression",
                "(23,39): error TCS1002: unsupported API: System.Exception",
                "(24,19): error TCS1001: unsupported syntax: QueryExpression",
                "(25,9): error TCS1001: unsupported syntax: RefType",
                "(26,17): error TCS1001: unsupported syntax: ref assignment",
                "(27,9): error TCS1001: unsupported syntax: AliasQualifiedName",
                "(28,20): error TCS1001: unsupported syntax: NamedArgument",
                "(28,26): error TCS1001: unsupported syntax: NamedArgument",
            ],
            result.Errors);
    }

    // The type table refuses `ref`, `ref readonly` and `scoped` where they are written, on a member, a parameter and a local (a `ref var` local is of the type
    // its initial value gives), and a name qualified with a using alias at the alias, wherever the type is written (in type arguments too)
    [Fact]
    public void TheTypeTable_RefusesRefScopedAndAliasQualifiedTypes_WhereTheyAreWritten()
    {
        var result = Checker.Check(["""
            using S = System.Collections.Generic;
            public static class P
            {
                static int[] Xs = new int[3];
                static ref int First() => ref Xs[0];
                static ref readonly int Last => ref Xs[2];
                static int Read(scoped in int x) => x;
                public static int Run(S::List<int> list)
                {
                    ref int a = ref Xs[1];
                    ref var b = ref Xs[2];
                    scoped ref int c = ref a;
                    ref int Pick() => ref Xs[0];
                    var made = new S::List<S::Queue<int>>();
                    return a + b + c + Pick() + list.Count;
                }
            }
            """]);

        Assert.Equal(
            [
                "(5,12): error TCS1001: unsupported syntax: RefType",
                "(6,12): error TCS1001: unsupported syntax: RefType",
                "(7,21): error TCS1001: unsupported syntax: InParameter",
                "(7,21): error TCS1001: unsupported syntax: ScopedType",
                "(8,27): error TCS1001: unsupported syntax: AliasQualifiedName",
                "(10,9): error TCS1001: unsupported syntax: RefType",
                "(11,9): error TCS1001: unsupported syntax: RefType",
                "(12,9): error TCS1001: unsupported syntax: ScopedType",
                "(12,16): error TCS1001: unsupported syntax: RefType",
                "(13,9): error TCS1001: unsupported syntax: RefType",
                "(13,17): error TCS1001: unsupported syntax: LocalFunctionStatement",
                "(14,24): error TCS1001: unsupported syntax: AliasQualifiedName",
                "(14,32): error TCS1001: unsupported syntax: AliasQualifiedName",
            ],
            result.Errors);
    }

    // The declaration table refuses the using directives and the type declarations it has no row for where they are written: a global using at its start,
    // a generic alias at its `<` (in a file and in a namespace), a ref struct at its `ref` and a delegate at its `delegate`, after the modifiers before them
    [Fact]
    public void TheDeclarationTable_RefusesUsingsAndTypeDeclarations_WhereTheyAreWritten()
    {
        var result = Checker.Check(["""
            global using System.Text;
            using L = System.Collections.Generic.List<int>;
            namespace N
            {
                using M = System.Collections.Generic.Dictionary<string, int>;
                public ref struct Span2 { public int X; }
                public readonly ref partial struct Span3 { }
                public delegate int Op(int a, int b);
                internal delegate T Make<T>() where T : class;
                public static class P
                {
                    public static int Run(Op op) => op(1, 2);
                }
            }
            """]);

        Assert.Equal(
            [
                "(1,1): error TCS1001: unsupported syntax: global using",
                "(2,42): error TCS1001: unsupported syntax: generic using alias",
                "(5,52): error TCS1001: unsupported syntax: generic using alias",
                "(6,12): error TCS1001: unsupported syntax: RefStructDeclaration",
                "(7,5): error TCS1001: unsupported syntax: PartialTypeDeclaration",
                "(7,21): error TCS1001: unsupported syntax: RefStructDeclaration",
                "(8,12): error TCS1001: unsupported syntax: DelegateDeclaration",
                "(9,14): error TCS1001: unsupported syntax: DelegateDeclaration",
            ],
            result.Errors);
    }

    // A namespace holds no statement, which C# rejects: the parser reads it, reports CS0116 where it starts (as Roslyn does), and it declares nothing
    [Fact]
    public void AStatementInANamespace_IsCS0116()
    {
        var result = Checker.Check(["""
            namespace N
            {
                Run();
                public class C { public static void Run() { } }
            }
            """]);

        Assert.Equal(["(3,5): error CS0116: A namespace cannot directly contain members such as fields, methods or statements"], result.Errors);
    }

    // A refused event declares its fields of the type it is written with, and a refused indexer its type and parameters: their initial values and accessors bind,
    // with the C# errors Roslyn reports there (the column of the lambda's parameter error is the lambda's). Adding a handler converts it to the event's type,
    // and is an error that is not reported; an event of an interface and an element through an indexer are errors that are not reported.
    // A type parameter of an explicit implementation has the constraint of the method it implements (`new()`)
    [Fact]
    public void ARefusedEventOrIndexer_DeclaresItsTypeAndBindsItsBodies()
    {
        var result = Checker.Check(["""
            using System;
            public interface INotify { event Action<int> Changed; int this[int i] { get; } }
            public interface IMake { T Make<T>() where T : new(); }
            public class Model : INotify, IMake
            {
                int _last;
                public event Action<int> Changed = x => { string s = x; };
                public event Action Done { add { _last = value; } remove { } }
                public int this[int i] { get => "x"; set { _last = value + i; } }
                public string this[string key] => key + _last;
                event Action<int> INotify.Changed { add { } remove { } }
                int INotify.this[int i] => i;
                T IMake.Make<T>() => new T();
                public void Touch() { Changed?.Invoke(1); }
            }
            public static class P
            {
                public static int Run(Model m, INotify n)
                {
                    m.Changed += (string x) => { };
                    n.Changed -= null;
                    return m[1] + n[2];
                }
            }
            public struct Pulse { public event Action Beat; public void Hook(Pulse p) { p.Beat += () => { }; } }
            """]);

        Assert.Equal(
            [
                "(2,28): error TCS1001: unsupported syntax: EventDeclaration",
                "(2,59): error TCS1001: unsupported syntax: member: IndexerDeclaration",
                "(7,5): error TCS1001: unsupported syntax: EventDeclaration",
                "(7,58): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(8,5): error TCS1001: unsupported syntax: EventDeclaration",
                "(8,46): error CS0029: Cannot implicitly convert type 'Action' to 'int'",
                "(9,16): error TCS1001: unsupported syntax: member: IndexerDeclaration",
                "(9,37): error CS0029: Cannot implicitly convert type 'string' to 'int'",
                "(10,19): error TCS1001: unsupported syntax: member: IndexerDeclaration",
                "(11,5): error TCS1001: unsupported syntax: EventDeclaration",
                "(12,9): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation",
                "(13,7): error TCS1001: unsupported syntax: ExplicitInterfaceImplementation",
                "(20,23): error CS1678: Parameter 1 is declared as type 'string' but should be 'int'",
                "(25,23): error TCS1001: unsupported syntax: EventDeclaration",
            ],
            result.Errors);
    }

    // A C# error does not hide a refusal elsewhere: `tcs check` reports the `as` the binder has no node for beside it
    [Fact]
    public void ACSharpError_DoesNotHideARefusalElsewhere()
    {
        var result = Checker.Check(["""
            public static class Q
            {
                public static int Bad() { string s = 1; return 0; }
                public static object Box() { object o = new Q2(); return o as Q2; }
            }
            public class Q2 { }
            """]);

        Assert.Equal(
            [
                "(3,42): error CS0029: Cannot implicitly convert type 'int' to 'string'",
                "(4,62): error TCS1001: unsupported syntax: as Q2",
            ],
            result.Errors);
    }

    // A C# error does not hide what assemble refuses elsewhere: a call of a Main that collects is reported beside it
    [Fact]
    public void ACSharpError_DoesNotHideWhatAssembleRefuses()
    {
        var result = Checker.Check(["""
            using System;
            public static class P
            {
                public static void Main() { GC.Collect(); }
                public static void Again() { Main(); }
                public static int Bad() { string s = 1; return 0; }
            }
            """]);

        Assert.Equal(
            [
                "(5,34): error TCS1001: unsupported syntax: CallToCollectingMain",
                "(6,42): error CS0029: Cannot implicitly convert type 'int' to 'string'",
            ],
            result.Errors);
    }
}
