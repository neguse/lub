//---- the words of a library
public class A { } //! a type has no public
static partial class B
{
    public static partial int C() => 1; //! a partial method has its body in C
    static partial int D(); //! public or internal
    static partial void E(); //! public or internal
    partial public static int F(); //! in the order
    public static partial int G = 1; //! a field is not partial
    public static int H(); //! a method has a body
}
partial enum I { J } //! an enum is not partial
private class K { } //! there is no private
//---- a partial method in a type that is none
static class A
{
    public static partial int B(); //! in a partial type
    public static partial int C();
}
//---- attributes
[A, B] //! each attribute has its own [ ]
class C { }
[assembly: D] //! expected ]
class E { }
[] //! expected the name of an attribute
class I { }
[F(G = 1)] //! an assignment is a statement
class H { }
//---- where
static class A
{
    public static void B<T>(T a) where T : IC { } //! stands struct or class
    public static void D<T>(T a) where E : struct { } //! there is no type parameter E
}
//---- what a library has not either
class A
{
    int b; //! a field has an initial value
    int C { get; set; } //! there are no properties
    uint d = 1; //! there is no uint
}
