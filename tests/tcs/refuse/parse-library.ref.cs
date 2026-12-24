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
partial interface L { void M(); } //! an interface is not partial
private class K { } //! there is no private
//---- a partial method in a type that is none
static class A
{
    public static partial int B(); //! in a partial type
    public static partial int C();
}
//---- attributes
[Native("a")] //! Native can not stand here
class A
{
    [Initial(1)] int b = 1; //! Initial can not stand here
    [Initial] int c = 1; //! the only attribute is [Initial]
    [Initial, Other] static int D([Initial] int e) => e; //! can not stand here //! can not stand here
    [Initial] [Initial] static int F<[Initial] T>() => 1; //! can not stand here //! can not stand here
}
[] //! the only attribute is [Initial]
class C { }
[assembly: D] //! the only attribute is [Initial]
class E { }
[Initial] //
enum G { [Initial] H, I } //! the only attribute is [Initial] //! can not stand here
[Initial] union J(int, string); //! the only attribute is [Initial]
interface L { [Initial] void M(); } //! can not stand here
//---- where
static class A
{
    public static void B<T>(T a) where T : IC { } //! stands struct or class
    public static void D<T>(T a) where E : struct { } //! there is no type parameter E
    public static void F<T, U>(T a, U b) where T : struct where U : class where T : class { } //! T has a where already
}
//---- what a library has not either
class A
{
    int b; //! a field has an initial value
    int C { get; set; } //! there are no properties
    uint d = 1; //! there is no uint
}
