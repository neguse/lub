using Tcs;

namespace TinyCs.Backends.Tests;

/// <summary>
/// A function lifted out of a body is emitted from its own entry (ExportResult.Lambdas) like any other function: its code depends on its own IL, function
/// type, captures and position. The function that makes its closure only names it, so code added in front of the closure there changes nothing of it.
/// </summary>
public class LiftedFunctionTests
{
    private static string Program(string before) => "using System;\npublic static class P\n{\n    public static void Main()\n    {\n" + before
        + "        int k = 3;\n        Func<int, int> f = x => { int y = x + k; for (int i = 0; i < 2; i++) y += i; return y; };\n        Console.WriteLine(f(1));\n    }\n}\n";

    // Locals, temporaries and a loop in front of the closure
    private const string InFront = "        int a = 1, b = 2;\n        for (int j = 0; j < a; j++) b += j;\n        Console.WriteLine(\"n\" + a + b);\n";

    [Fact]
    public void TheCOfALiftedFunction_IsTheSame_WhenCodeIsAddedInFrontOfItsClosure()
    {
        var lambda = Names.CMethod("P", "Main()<lambda0>");
        var alone = UnrelatedDeclarationTests.CFunctions(Backends.EmitC([Program("")], "P"));
        var withMore = UnrelatedDeclarationTests.CFunctions(Backends.EmitC([Program(InFront)], "P"));
        Assert.Contains(lambda, alone.Keys);
        Assert.Equal(alone[lambda], withMore[lambda]);
        Assert.Equal("n12\n5", Backends.RunC([Program(InFront)], "P"));
    }

    [Fact]
    public void AVmLiftedFunction_HasThePathItIsWrittenIn()
    {
        var module = new TcsbLayout(TinyCs.Vm.SelfHostVm.Emit([Program("")], "P", paths: ["game/P.cs"]));
        Assert.Equal("game/P.cs", module.Named("P.Main()").Path);
        Assert.Equal("game/P.cs", module.Named("P.Main()<lambda0>").Path);
    }
}
