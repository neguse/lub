namespace TinyCs.Tests;

// An attribute list is `attribute (',' attribute)* ','?`: one comma may follow the last attribute, and nothing else may
public class AttributeListTests
{
    [Theory]
    [InlineData("[Flags,] enum E { A = 1, B = 2 }")]
    [InlineData("[Flags, Serializable,] enum E { A = 1, B = 2 }")]
    [InlineData("[type: Flags,] enum E { A = 1, B = 2 }")]
    [InlineData("class C { [Obsolete,] public static int F() => 1; }")]
    [InlineData("class C { public static int F([In,] int x) => x; }")]
    [InlineData("[Flags] enum E { A = 1, B = 2 }")]
    [InlineData("[Flags()] enum E { A = 1, B = 2 }")]
    [InlineData("[Flags, Serializable] enum E { A = 1, B = 2 }")]
    [InlineData("[Flags][Serializable] enum E { A = 1, B = 2 }")]
    public void TrailingComma_IsAccepted(string declaration)
    {
        var result = Checker.Check(["using System;\nusing System.Runtime.InteropServices;\n" + declaration]);

        Assert.Equal([], result.Errors);
    }

    // The comma that has no attribute before it is where an identifier is missing; the list still ends at `]`
    [Theory]
    [InlineData("[Flags,,] enum E { A = 1, B = 2 }", "(1,8)")]
    [InlineData("[,] enum E { A = 1, B = 2 }", "(1,2)")]
    public void EmptyAttribute_IsCS1001Once(string declaration, string position)
    {
        var result = Checker.Check([declaration]);

        Assert.Equal([position + ": error CS1001: Identifier expected"], result.Errors);
    }
}
