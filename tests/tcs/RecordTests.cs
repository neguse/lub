namespace TinyCs.Tests;

public class RecordTests
{
    // The members of a record class body are those of C#: an initializer reads the positional parameters and no instance member, and a body constructor
    // calls the positional one. Each is accepted or rejected where Roslyn accepts or rejects it
    [Theory]
    [InlineData("public record R(int X) { public int Y = X * 2; public int Z { get; init; } = X; public int S => X + Y; }")]
    [InlineData("public record R(int X) { public int Y = this.X; }")]
    [InlineData("public record R(int X) { public int Z; public int Y = Z; }")]
    [InlineData("public record R(int X) { public int Z => 1; public int Y = Z; }")]
    [InlineData("public record R(int X) { public R() { } }")]
    [InlineData("public record struct S(int X) { public S(int a, int b) { X = a + b; } }")]
    [InlineData("public record R { public int X; public R(int x) { X = x; } }")]
    [InlineData("public record struct S(int X) { public int Y = X; public int Z; public int W = Z; }")]
    public void RecordBodyMembers_AreAcceptedAndRejectedLikeRoslyn(string source)
    {
        Assert.Equal(InterfaceTests.RoslynErrorLines(source), InterfaceTests.TcsErrorLines(source));
    }

    [Fact]
    public void Record_Positional_Create()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record Point(int X, int Y);
            public class T
            {
                public static int Test()
                {
                    var p = new Point(3, 4);
                    return p.X + p.Y;
                }
            }
            """, "T.Test()");
        Assert.Equal("7", result);
    }

    [Fact]
    public void Record_Positional_MultipleInstances()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record Vec2(int X, int Y);
            public class T
            {
                public static int Test()
                {
                    var a = new Vec2(1, 2);
                    var b = new Vec2(10, 20);
                    return a.X + b.Y;
                }
            }
            """, "T.Test()");
        Assert.Equal("21", result);
    }
}
