//---- kinds of types that C# has
struct A { } //! a struct is a record struct
readonly record struct B(int C); //! a type has no readonly
record class D(int E); //! a record is a record struct
record F(int G); //! a record is a record struct
delegate int H(int a); //! there is no delegate
class I { }
//---- words in front of a type
public class A { } //! a type has no public
private class B { } //! there is no private
protected class C { } //! there is no protected
internal class D { } //! internal stands only in the files of a library
sealed class E { } //! there is no sealed
abstract class F { } //! there is no abstract
partial class G { } //! partial stands only in the files of a library
file class H { } //! there is no file
unsafe class I { } //! there is no unsafe
static record struct J(); //! only a class can be static
static enum K { L } //! only a class can be static
const class M { } //! a type has no const
//---- attributes
[Serializable] //! there are no attributes
class A
{
    [Header("a")] public int B = 1; //! there are no attributes
    [Test] //! there are no attributes
    static int C([In] int d) => d; //! there are no attributes
}
//---- a class with constructors
class A(int b) //! there are no constructors
{
}
class B
{
    public int C = 1;
    public B(int c) //! there are no constructors
    {
        C = c;
    }
    B() : this(1) { } //! there are no constructors
    static B() { C = 1; } //! there are no constructors
    ~B() { } //! there are no destructors
    D(int c) { } //! the type of its result
}
//---- properties, indexers, events
class A
{
    public int B { get; set; } //! there are no properties
    public int C { get; } = 3; //! there are no properties
    public int D => 3; //! there are no properties
    public int E //! there are no properties
    {
        get => 1;
        set { }
    }
    public int this[int f] => f; //! there are no indexers
    public event Changed G; //! there are no events
}
//---- a type in a type
class A
{
    enum B { C } //! a type does not stand in another one
    class D //! a type does not stand in another one
    {
        int e = 1;
    }
    public record struct F(int G); //! a type does not stand in another one
    static int h = 1;
}
//---- fields
class A
{
    int b; //! a field has an initial value
    public int C, D; //! one field
    public int E = 1, F = 2; //! one field
    required int G; //! a required field is public
    public required int H = 1; //! has no initial value
    readonly int I = 1; //! readonly stands only behind static
    var j = 1; //! a field says its type
    void k = 1; //! void is no type
    static public int L = 1; //! in the order
    readonly static int M = 1; //! in the order
    public public int N = 1; //! in the order
    const static int O = 1; //! in the order
    volatile int P = 1; //! there is no volatile
}
//---- methods
class A
{
    void B(); //! a method has a body
    int C(ref int a) => a; //! there is no ref
    void D(int a, //
        out int b) { } //! there is no out
    void E(in int a) { } //! there is no in
    void F(params List<int> a) { } //! there is no params
    void G(int a = 1, int b) { }
    virtual void H() { } //! there is no virtual
    override void I() { } //! there is no override
    abstract void J(); //! there is no abstract
    async void K() { } //! there is no async
    extern void L(); //! there is no extern
    const void M() { } //! only public and static
    partial void N(); //! partial stands only in the files of a library
    void O() { }; //! there is no ; behind a method
    int IThing.P() => 1; //! a name of one word
    void Q(this A a) { } //! static and stands in a static class
    void R(int a, this A b) { } //! only in front of the first parameter
    ref int S() => 1; //! there is no ref
    private void T() { } //! there is no private
    int U(int) => 1; //! the name
    int V(a) => 1; //! the name
    void W(int[] a) { } //! there are no arrays
}
//---- the values of a method
class A
{
    static int B(int c = ) => c; //! expected a value
    static int D<>(int c) => c; //! the name of a type parameter
    static int E<in F>(int c) => c; //! a type parameter has nothing in front
    static int G(int c) => ; //! expected a value
    static int H int c) => c; //! expected ;
}
//---- operators
record struct A(int B)
{
    public static A operator +(A a, A b) => a;
    static A operator -(A a, A b) => a; //! public static
    public static bool operator ==(A a, A b) => true; //! only + - * / and %
    public static bool operator !=(A a, A b) => true; //! only + - * / and %
    public static bool operator <(A a, A b) => true; //! only + - * / and %
    public static A operator ++(A a) => a; //! only + - * / and %
    public static A operator !(A a) => a; //! only + - * / and %
    public static implicit operator int(A a) => 1; //! a type converts to no other by itself
    public static explicit operator A(int a) => new A(a); //! a type converts to no other by a cast
}
class C
{
    public static C operator +(C a, C b) => a; //! operators stand only in a record struct
}
//---- operators with a wrong head
record struct A(int B)
{
    public static void operator +(A a, A b) { } //! an operator has a result
    public static A operator +(A a) => a; //! an operator has two parameters
    public static A operator -(A a, A b, A c) => a; //! an operator has two parameters
}
//---- extensions
static class A
{
    static int B(this int c = 1) => c; //! it has no default
    extension(int d) { int E() => d; } //! there is no extension block
    static int F(int g) => g;
}
//---- what a record struct holds
record struct A(int B)
{
    int c = 1; //! the parts of a record struct
    static int d = 1; //! the parts of a record struct
    public required int E; //! the parts of a record struct
    const int F = 1;
}
record struct G; //! expected (
record struct H { } //! expected (
record struct I(int J) : IK; //! only a class implements an interface
record struct L(int J) : IK { } //! only a class implements an interface
//---- what a union holds
union A(B, C)
{
    int d = 1; //! a union has no fields
}
union D(B); //! two cases or more
union E(); //! expected a type
union F(B b, C c); //! types without names
union G { B, C } //! expected (
record struct B();
record struct C();
//---- what an enum holds
enum A { B = 1, C } //! have no numbers
enum D : byte { E } //! no type behind its name
enum F { } //! expected a name
enum G<T> { H } //! no type parameters
enum I { J K } //! expected }
enum L { M; N } //! expected }
class O { }
//---- what an interface holds
interface A : B //! takes no other one in
{
}
interface C
{
    public void D(); //! has no word in front
    static void E(); //! has no word in front
    void F() { } //! has no body
    int G() => 1; //! has no body
    int H { get; } //! there are no properties
    int i = 1; //! holds only methods
    void J(int k);
}
//---- a static class
static class A<T> { } //! a static class has no type parameters
static class B : IC { } //! a static class implements nothing
//---- where
class A<T> where T : IB { } //! there is no where
class C
{
    static T D<T>(T a) where T : IB, new() => a; //! there is no where
    static T E<T>(T a) where T : class => a; //! there is no where
}
//---- types as they are written
class A
{
    int[] b = []; //! there are no arrays
    int[,] c = 1; //! there are no arrays
    List<int[]> d = []; //! there are no arrays
    Cave.World e = 1; //! a name of one word
    int?? f = null; //! one ? is enough
    (int, int) g = 1; //! each part of a tuple has a name
    (int A) h = 1; //! two parts or more
    Func<int, int>? i = null; //! a Func is always there
    global::A j = 1; //! there is no global
    List<> k = []; //! expected a type
    int* l = null; //! a name
    (int a, int b) m = 1;
    (int c, int 1) n = 1; //! expected a name for this part
}
//---- types that C# has
class A
{
    sbyte b = 1; //! there is no sbyte
    short c = 1; //! there is no short
    ushort d = 1; //! there is no ushort
    uint e = 1; //! there is no uint
    ulong f = 1; //! there is no ulong
    decimal g = 1; //! there is no decimal
    char h = 'a'; //! there is no char
    object i = 1; //! there is no object
    dynamic j = 1; //! there is no dynamic
    static List<char> K(int l) => []; //! there is no char
}
//---- names that no type can have
class add { } //! means something else in C#
class alias { } //! means something else in C#
class allows { } //! means something else in C#
class ascending { } //! means something else in C#
class assembly { } //! means something else in C#
class by { } //! means something else in C#
class closed { } //! means something else in C#
class descending { } //! means something else in C#
class equals { } //! means something else in C#
class field { } //! means something else in C#
class file { } //! means something else in C#
class from { } //! means something else in C#
class get { } //! means something else in C#
class group { } //! means something else in C#
class init { } //! means something else in C#
class into { } //! means something else in C#
class join { } //! means something else in C#
class let { } //! means something else in C#
class managed { } //! means something else in C#
class method { } //! means something else in C#
class module { } //! means something else in C#
class nint { } //! means something else in C#
class notnull { } //! means something else in C#
class nuint { } //! means something else in C#
class on { } //! means something else in C#
class orderby { } //! means something else in C#
class param { } //! means something else in C#
class property { } //! means something else in C#
class remove { } //! means something else in C#
class safe { } //! means something else in C#
class select { } //! means something else in C#
class set { } //! means something else in C#
class type { } //! means something else in C#
class typevar { } //! means something else in C#
class unmanaged { } //! means something else in C#
class value { } //! means something else in C#
enum Enum { A } //! means something else in C#
record struct Exception(); //! means something else in C#
interface Func { } //! means something else in C#
//---- words of C# as names
class A
{
    static int B(int and) => 1; //! and is a word of C#
    static int C(int when) => 1; //! when is a word of C#
    static int D(int with) => 1; //! with is a word of C#
    static int E(int where) => 1; //! where is a word of C#
    static int F(int var) => 1; //! var is a word of C#
    static int G(int record) => 1; //! record is a word of C#
    static int H(int union) => 1; //! union is a word of C#
    static int I(int required) => 1; //! required is a word of C#
    static int J(int partial) => 1; //! partial is a word of C#
    static int K(int or) => 1; //! or is a word of C#
    static int L(int not) => 1; //! not is a word of C#
    static int M(int yield) => 1; //! yield is a word of C#
    static int N(int await) => 1; //! await is a word of C#
    static int O(int async) => 1; //! async is a word of C#
    static int P(int dynamic) => 1; //! dynamic is a word of C#
    static int Q(int nameof) => 1; //! nameof is a word of C#
    static int R(int extension) => 1; //! extension is a word of C#
    static int S(int scoped) => 1; //! scoped is a word of C#
    static int T(int global) => 1; //! global is a word of C#
    static int U(int event) => 1; //! event is a word of C#
    static int V(int class) => 1; //! class is a word of C#
    static int W(int _) => 1; //! _ is no name
    static int X(int __arglist) => 1; //! __arglist is a word of C#
}
