using Tcs;
namespace TinyCs.Tests;

/// <summary>program の entry (static void Main() を持つ class) を 1 か所で決めること (Compiler/IlEntry.cs) を確かめる。</summary>
public class IlEntryTests
{
    private static (string Entry, string Error) Find(string requested, params string[] sources)
    {
        var program = IlExport.Export(sources);
        Assert.Empty(program.Diagnostics);
        var entry = IlEntry.Find(program, requested, out string error);
        return (entry, error);
    }

    private const string Game = "public static class Game { public static void Main() { } }";
    private const string Tool = "public static class Tool { public static void Main() { } }";

    [Fact]
    public void TheOnlyMainIsTheEntry()
    {
        Assert.Equal(("Game", ""), Find("", Game, "public class Other { public void Main() { } }"));
    }

    [Fact]
    public void RequestedClassChoosesAmongSeveral()
    {
        Assert.Equal(("Tool", ""), Find("Tool", Game, Tool));
        Assert.Equal(("", "multiple Main entry points; pass --entry CLASS"), Find("", Game, Tool));
    }

    [Fact]
    public void ProgramWithoutMainHasNoEntry()
    {
        Assert.Equal(("", ""), Find("", "public static class Lib { public static int F() => 1; }"));
    }

    // Only `static void Main()` starts a program: neither an argument nor a return value is passed
    [Theory]
    [InlineData("public static void Main(string[] args) { }")]
    [InlineData("public static int Main() => 0;")]
    [InlineData("public void Main() { }")]
    public void MainOfAnotherShapeIsNotAnEntry(string main)
    {
        var source = "public class Game { " + main + " }";
        Assert.Equal(("", "no static void Main() entry point in Game"), Find("Game", source));
        Assert.Equal(("", ""), Find("", source));
    }

    [Fact]
    public void RequestedClassWithoutMainIsAnError()
    {
        Assert.Equal(("", "no static void Main() entry point in Lib"), Find("Lib", Game, "public static class Lib { }"));
    }

    // Top-level statements are the Main of the class the export makes for them, and they start the program also when a class has a Main
    [Fact]
    public void TopLevelStatementsAreTheEntry()
    {
        var program = IlExport.Export(["System.Console.WriteLine(1);\n" + Game]);
        Assert.Empty(program.Diagnostics);
        Assert.Equal("TopLevel", program.Labels.Name(program.TopLevel!));
        var top = program.Classes.Single(c => program.Labels.Name(c.Id) == "TopLevel");
        var main = top.Methods.Single();
        Assert.True(main.IsStatic);
        Assert.Equal("Main()", program.Labels.Name(main.Id));
        Assert.Equal("Main", program.Labels.ShortName(main.Id));
        Assert.Single(main.Body!.Stats);
        Assert.Equal("TopLevel", IlEntry.Find(program, "", out string error));
        Assert.Equal("", error);
        Assert.Equal("Game", IlEntry.Find(program, "Game", out error));
    }
}
