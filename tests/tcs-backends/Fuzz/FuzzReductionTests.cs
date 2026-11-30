namespace TinyCs.Backends.Tests;

public class FuzzReductionTests
{
    [Fact]
    public void Reduction_RemovesDependentNoiseTogetherAndKeepsTheWitness()
    {
        const string source = "public class Program { static int Unused() => 1; public static void Main() { int noise = 1; System.Console.WriteLine(noise); System.Console.WriteLine(42); } }";
        var reduced = FuzzReducer.Reduce(source,
            candidate => !candidate.Contains("noise") && candidate.Contains("WriteLine(42)"), 80);
        Assert.DoesNotContain("noise", reduced);
        Assert.DoesNotContain("Unused", reduced);
        Assert.Contains("WriteLine(42)", reduced);
    }

    [Fact]
    public void Reduction_RespectsBudgetAndRejectedCandidatesDoNotReplaceInput()
    {
        const string source = "public class Program { public static void Main() { int x = 1; System.Console.WriteLine(x); } }";
        int calls = 0;
        var reduced = FuzzReducer.Reduce(source, _ => { calls++; return false; }, 1);
        Assert.Equal(source, reduced);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void FailureSignature_PreservesWhichPathsDisagreeAndRejectsInvalidOracleInput()
    {
        var original = new FuzzObservation([
            new(".NET", "1", null), new("C", "2", null), new("VM", "1", null)]);
        var same = new FuzzObservation([
            new(".NET", "3", null), new("C", "4", null), new("VM", "3", null)]);
        var different = new FuzzObservation([
            new(".NET", "1", null), new("C", "1", null), new("VM", "2", null)]);
        var invalid = new FuzzObservation([
            new(".NET", "", "compile failed"), new("C", "", "compile failed"), new("VM", "", "compile failed")]);
        Assert.True(original.CanReduceTo(same));
        Assert.False(original.CanReduceTo(different));
        Assert.False(original.CanReduceTo(invalid));
        Assert.False(invalid.CanReduceTo(invalid));
        Assert.True(original.Failed);
        Assert.False(new FuzzObservation([new(".NET", "1", null), new("C", "1", null)]).Failed);
    }

    [Fact]
    public void FailureSignature_DoesNotSubstituteADifferentCompilerDiagnostic()
    {
        FuzzObservation Failure(string diagnostic) => new([
            new(".NET", "1", null), new("C", "", "InvalidOperationException: TinyC# diagnostics:\n" + diagnostic)]);
        var original = Failure("(10,2): error TCS1001: unsupported syntax: original");
        Assert.True(original.CanReduceTo(Failure("(2,2): error TCS1001: unsupported syntax: original")));
        Assert.False(original.CanReduceTo(Failure("(2,2): error TCS1001: unsupported syntax: different")));
    }
}
