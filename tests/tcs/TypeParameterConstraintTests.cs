namespace TinyCs.Tests;

// A type parameter's constraints must not lead back to it through the type parameters of the same declaration (CS0454)
public class TypeParameterConstraintTests
{
    // Like C#, the type parameters are walked in declaration order, whatever the order of the where clauses.
    // Each constraint that closes a cycle is reported once, at the type parameter it names, together with the type parameter it constrains.
    // Using the type or calling the method adds no other error
    [Theory]
    [InlineData("public class Box<T> where T : T { }",
        "(1,18): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public struct Box<T> where T : T { }",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public interface IBox<T> where T : T { }",
        "(1,23): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public record Box<T>(int X) where T : T;",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public class Pair<T, U> where T : U where U : T { }",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'U'")]
    [InlineData("public class Pair<T, U> where U : T where T : U { }",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'U'")]
    [InlineData("public class Triple<T, U, V> where T : U where U : V where V : T { }",
        "(1,21): error CS0454: Circular constraint dependency involving 'T' and 'V'")]
    [InlineData("public class Tail<A, T, U> where A : T where T : U where U : T { }",
        "(1,22): error CS0454: Circular constraint dependency involving 'T' and 'U'")]
    [InlineData("public class Fork<T, U, V> where T : U, V where U : T where V : T { }",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'U'",
        "(1,19): error CS0454: Circular constraint dependency involving 'T' and 'V'")]
    [InlineData("public static class P { static void F<T>() where T : T { } }",
        "(1,39): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public static class P { static void F<T, U>() where T : U where U : T { } }",
        "(1,39): error CS0454: Circular constraint dependency involving 'T' and 'U'")]
    [InlineData("public class Box<T> where T : T { } public static class P { public static int Test() { new Box<int>(); return 1; } }",
        "(1,18): error CS0454: Circular constraint dependency involving 'T' and 'T'")]
    [InlineData("public static class P { static void F<T, U>() where T : U where U : T { } public static int Test() { F<int, int>(); return 1; } }",
        "(1,39): error CS0454: Circular constraint dependency involving 'T' and 'U'")]
    public void CircularConstraint_IsCS0454(string source, params string[] errors)
    {
        var result = Checker.Check([source]);
        Assert.Equal(errors, result.Errors);
    }

    // The constraint that closes the cycle is dropped as in C#, so a conversion that looks through the constraints ends and finds II through U
    [Fact]
    public void CircularConstraint_ConversionThroughConstraints_Ends()
    {
        var result = Checker.Check(["public interface II { } public static class P { static II H<T, U>(T t) where T : U where U : T, II => t; }"]);
        Assert.Equal(["(1,61): error CS0454: Circular constraint dependency involving 'T' and 'U'"], result.Errors);
    }

    // A constraint naming the type parameter itself through another type (I<T>), a type parameter of the containing type,
    // or a type parameter that two others reach without a cycle is not circular
    [Theory]
    [InlineData("public interface IS<T> { } public class B : IS<B> { } public class Box<T> where T : IS<T> { } public static class P { public static int Test() { new Box<B>(); return 1; } }")]
    [InlineData("public class Pair<T, U> where T : U where U : class { }")]
    [InlineData("public static class P { static void F<T, U>() where T : U where U : class { } public static int Test() { F<string, object>(); return 1; } }")]
    [InlineData("public class Owner<T> { public void M<U>() where U : T { } }")]
    [InlineData("public class Diamond<T, U, V> where T : U, V where U : V { }")]
    public void NonCircularConstraint_IsAccepted(string source)
    {
        var result = Checker.Check([source]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }
}
