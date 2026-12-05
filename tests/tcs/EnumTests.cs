namespace TinyCs.Tests;

// The first four tests write implicit conversions between enum and int. C# gives a compile error and tcs accepts them, so they are not compared with .NET (dotnet: false)
public class EnumTests
{
    [Fact]
    public void BasicEnum()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum Direction { Up, Down, Left, Right }

            public class Nav
            {
                public static int GetDir() { return Direction.Right; }
            }
            """,
            "Nav.GetDir()", dotnet: false);
        Assert.Equal("3", result);
    }

    [Fact]
    public void EnumWithExplicitValues()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum Status { Idle = 0, Walking = 10, Running = 20 }

            public class Game
            {
                public static int Speed(int status)
                {
                    if (status == Status.Idle) { return 0; }
                    else if (status == Status.Walking) { return 10; }
                    else { return 20; }
                }
            }
            """,
            "Game.Speed(10)", dotnet: false);
        Assert.Equal("10", result);
    }

    [Fact]
    public void EnumComparison()
    {
        var result = TestHelper.CompileAndRunVmMain("""
            public enum State { Idle, Active, Done }

            public class Machine
            {
                public int Current = 0;

                public void Activate()
                {
                    this.Current = State.Active;
                }

                public bool IsActive()
                {
                    return this.Current == State.Active;
                }
            }
            """, "var m = new Machine(); m.Activate(); System.Console.WriteLine(m.IsActive());", dotnet: false);
        Assert.Equal("True", result);
    }

    // E - E is the difference in the base type; two different enum types have no subtraction (CS0019)
    [Fact]
    public void EnumSubtraction_OfDifferentEnumTypes_IsCS0019()
    {
        var result = Checker.Check(["public enum E { A = 7 } public enum F { B = 2 } public class T { public static int Test() => E.A - F.B; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0019:"));
    }

    [Fact]
    public void EnumSubtraction_OfSameEnumType_IsDifference()
    {
        var result = TestHelper.CompileAndRunVm("public enum E { A = 7, B = 2 } public static class T { public static int Test() => E.A - E.B; }", "T.Test()");
        Assert.Equal("5", result);
    }

    // Enum + / - take the underlying type U (E + U, U + E, E - U) and E - E, also in += / -=: an integer operand must convert implicitly to U (a constant must fit in U), and any other operand is CS0019
    [Theory]
    [InlineData("byte", "int n = 1;", "return (int)(e + n);")]
    [InlineData("byte", "int n = 1;", "return (int)(n + e);")]
    [InlineData("byte", "int n = 1;", "return (int)(e - n);")]
    [InlineData("sbyte", "int n = 1;", "return (int)(e + n);")]
    [InlineData("short", "int n = 1;", "return (int)(n + e);")]
    [InlineData("ushort", "int n = 1;", "return (int)(e - n);")]
    [InlineData("uint", "int n = 1;", "return (int)(e + n);")]
    [InlineData("byte", "const int n = 256;", "return (int)(e + n);")]
    [InlineData("uint", "const int n = -1;", "return (int)(e - n);")]
    [InlineData("byte", "char n = 'a';", "return (int)(e + n);")]
    [InlineData("sbyte", "byte n = 1;", "return (int)(e + n);")]
    [InlineData("int", "uint n = 1;", "return (int)(e + n);")]
    [InlineData("byte", "int n = 1;", "e += n; return (int)e;")]
    [InlineData("uint", "int n = 1;", "e -= n; return (int)e;")]
    [InlineData("int", "E n = E.A;", "e += n; return (int)e;")]
    [InlineData("int", "F n = F.B;", "e -= n; return (int)e;")]
    [InlineData("byte", "int? n = 1;", "e += n; return (int)e;")]
    public void EnumAddSubtract_OperandNotConvertibleToBase_IsCS0019(string baseType, string declaration, string body)
    {
        var result = Checker.Check(["public enum E : " + baseType + " { A = 3, B = 5 } public enum F { B } public static class T { public static int Test(E e) { " + declaration + " " + body + " } }"]);
        Assert.Contains("error CS0019: Operator '", Assert.Single(result.Errors));
    }

    // With a T? operand += / -= picks the lifted operator, and the T? operand does not convert implicitly back to E (CS0266)
    [Theory]
    [InlineData("int", "int? n = 1;", "e += n; return (int)e;", "int?")]
    [InlineData("byte", "E? n = E.B;", "e -= n; return (int)e;", "E?")]
    public void EnumCompoundAssignment_NullableOperand_IsCS0266(string baseType, string declaration, string body, string operandType)
    {
        var result = Checker.Check(["public enum E : " + baseType + " { A = 3, B = 5 } public static class T { public static int Test(E e) { " + declaration + " " + body + " } }"]);
        Assert.Contains("error CS0266: Cannot implicitly convert type '" + operandType + "' to 'E'", Assert.Single(result.Errors));
    }

    [Theory]
    [InlineData("byte", "const int n = 1;", "return (int)(e + n);", "4")]
    [InlineData("byte", "const int n = 1;", "return (int)(n + e);", "4")]
    [InlineData("byte", "byte n = 254;", "return (int)(e + n);", "1")]
    [InlineData("sbyte", "const int n = -4;", "return (int)(e + n);", "-1")]
    [InlineData("short", "byte n = 1;", "return (int)(e - n);", "2")]
    [InlineData("ushort", "char n = 'a';", "return (int)(e + n);", "100")]
    [InlineData("ushort", "const int n = 4;", "return (int)(e - n);", "65535")]
    [InlineData("uint", "byte n = 1;", "return (int)(n + e);", "4")]
    [InlineData("uint", "ushort n = 1;", "return (int)(e + n);", "4")]
    [InlineData("int", "int n = 1;", "return (int)(e - n);", "2")]
    [InlineData("int", "char n = 'a';", "return (int)(e + n);", "100")]
    [InlineData("byte", "byte n = 254;", "e += n; return (int)e;", "1")]
    [InlineData("ushort", "char n = 'a';", "e += n; return (int)e;", "100")]
    [InlineData("byte", "E n = E.B;", "e -= n; return (int)e;", "254")]
    public void EnumAddSubtract_OperandConvertibleToBase_WrapsIntoBase(string baseType, string declaration, string body, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public enum E : " + baseType + " { A = 3, B = 5 } public static class T { public static int Test(E e) { " + declaration + " " + body + " } }", "T.Test(E.A)");
        Assert.Equal(expected, result);
    }

    [Fact]
    public void IntegerToEnum_AndNotEquals_AreAllowed()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum State { Idle, Active, Done }

            public class T
            {
                public static bool Test()
                {
                    State state = 1;
                    return state != 0;
                }
            }
            """, "T.Test()", dotnet: false);

        Assert.Equal("True", result);
    }

    // A member without a value is the previous one plus 1, which must fit in the base of the enum (CS0543)
    [Theory]
    [InlineData("byte", "A = 255, B")]
    [InlineData("sbyte", "A = 127, B")]
    [InlineData("short", "A = 32767, B")]
    [InlineData("ushort", "A = 65535, B")]
    [InlineData("int", "A = 2147483647, B")]
    [InlineData("uint", "A = 4294967295, B")]
    [InlineData("byte", "A = 254, B, C")]
    public void EnumMember_NextValueOutOfRange_IsCS0543(string baseType, string members)
    {
        var result = Checker.Check(["public enum E : " + baseType + " { " + members + " } public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0543:"));
    }

    [Theory]
    [InlineData("byte", "A = 254, B", "255")]
    [InlineData("sbyte", "A = -3, B, C", "-2")]
    [InlineData("short", "A = 32766, B", "32767")]
    [InlineData("int", "A = -1, B", "0")]
    public void EnumMember_NextValueInRange_IsPreviousPlusOne(string baseType, string members, string expected)
    {
        var result = TestHelper.CompileAndRunVm("public enum E : " + baseType + " { " + members + " } public static class T { public static string Test() => $\"{(" + baseType + ")E.B}\"; }", "T.Test()");
        Assert.Equal(expected, result);
    }

    // #14: the default value of an enum-typed field / property without an initializer is 0 (default(E))
    [Fact]
    public void EnumField_DefaultIsZero()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum State { Idle, Run }
            public class Actor
            {
                public State S;
                public static State Global;
                public State P { get; set; }
            }
            public static class T
            {
                public static bool Test()
                {
                    var a = new Actor();
                    return a.S == State.Idle && Actor.Global == State.Idle
                        && a.P == State.Idle && default(State) == State.Idle;
                }
            }
            """, "T.Test()");

        Assert.Equal("True", result);
    }

    // The base of an enum is an integral type other than char (CS1008)
    [Theory]
    [InlineData("bool")]
    [InlineData("float")]
    [InlineData("double")]
    [InlineData("char")]
    [InlineData("string")]
    [InlineData("C")]
    [InlineData("int?")]
    [InlineData("int[]")]
    public void Enum_WithNonIntegralBase_IsCS1008(string baseType)
    {
        var result = Checker.Check(["public class C { } public enum E : " + baseType + " { A } public class T { public static int Test() => (int)E.A; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1008:"));
    }

    [Theory]
    [InlineData("byte")]
    [InlineData("sbyte")]
    [InlineData("short")]
    [InlineData("ushort")]
    [InlineData("int")]
    [InlineData("uint")]
    public void Enum_WithIntegralBase_IsAccepted(string baseType)
    {
        var result = Checker.Check(["public enum E : " + baseType + " { A, B = 2 } public class T { public static int Test() => (int)E.B; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // The default of an enum is 0 regardless of the member values (C# semantics)
    [Fact]
    public void EnumField_DefaultIsZero_EvenWithoutZeroMember()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum Level { Low = 1, High = 2 }
            public class Holder { public Level L; }
            public static class T
            {
                public static int Test() { return (int)new Holder().L; }
            }
            """, "T.Test()");

        Assert.Equal("0", result);
    }

    [Fact]
    public void StructEnumMember_ZeroInitialized()
    {
        var result = TestHelper.CompileAndRunVm("""
            public enum Dir { Up, Down }
            public struct Cell { public Dir D; public int N; }
            public class Grid { public Cell C; }
            public static class T
            {
                public static bool Test()
                {
                    var g = new Grid();
                    Cell c = default;
                    return g.C.D == Dir.Up && c.D == Dir.Up;
                }
            }
            """, "T.Test()");

        Assert.Equal("True", result);
    }

    // Two enum members with the same name are CS0102, as two fields are, whether or not they have values
    [Theory]
    [InlineData("public enum E { A, A }")]
    [InlineData("public enum E { A = 1, A = 2 }")]
    [InlineData("public enum E { A, B, A = 5 }")]
    public void EnumMember_DeclaredTwice_IsCS0102(string source)
    {
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0102:"));
    }
}
