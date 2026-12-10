namespace TinyCs.Tests;

// Files targeted by tcs vm --trace (TcsVm.VmTrace.Matches). Prefixes are compared by path segment (the file itself or its directory),
// '\' becomes '/', and the leading `./` and the trailing `/` of the prefix are removed (`./` matches every input).
public class VmTracePrefixTests
{
    private static string[] Traced(string prefix, params string[] paths)
    {
        return [.. paths.Where(path => TcsVm.VmTrace.Matches([prefix], path))];
    }

    [Theory]
    [InlineData("samples/game", "samples/game/Game.cs")]
    [InlineData("samples/game/", "samples/game/Game.cs")]
    [InlineData("./samples/game/", "samples/game/Game.cs")]
    [InlineData("samples/game/Game.cs", "samples/game/Game.cs")]
    [InlineData("samples/game/Game", "")]
    [InlineData("samples/gameover", "samples/gameover/Over.cs")]
    [InlineData("./", "samples/game/Game.cs,samples/gameover/Over.cs")]
    public void PrefixMatchesWholePathSegments(string prefix, string expected)
    {
        Assert.Equal(expected, string.Join(",", Traced(prefix, "samples/game/Game.cs", "samples/gameover/Over.cs")));
    }

    [Fact]
    public void PrefixIsMatchedAgainstNormalizedPath()
    {
        Assert.Equal([@"samples\game\Game.cs"], Traced("samples/game/", @"samples\game\Game.cs", @"samples\other\Other.cs"));
        Assert.Equal(["./samples/game/Game.cs"], Traced(@"samples\game", "./samples/game/Game.cs"));
    }

    [Fact]
    public void NoPrefix_TracesNothing()
    {
        Assert.False(TcsVm.VmTrace.Matches([], "samples/game/Game.cs"));
    }
}
