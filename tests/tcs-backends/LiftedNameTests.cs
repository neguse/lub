using System.Text;
using System.Text.RegularExpressions;
using Tcs;

namespace TinyCs.Backends.Tests;

/// <summary>
/// A function lifted out of a body is named by its identity: the function it is made in and its number there (Identity.Lambda). The IL, the VM module and
/// the C output give it the same name, and the name does not change when the code of the function value changes (that is its version, not its identity).
/// A comparator the C output makes for a sort is named by what it compares, so no name depends on the other bodies.
/// </summary>
public class LiftedNameTests
{
    private const string Head = "using System;\nusing System.Collections.Generic;\npublic static class P\n{\n";

    private static string Program(string lambda) => Head + "    public static void Main() { Func<int, int> f = " + lambda + "; Console.WriteLine(f(1)); }\n}\n";

    // The label of each function lifted out of the bodies of the program, in the order the export makes them
    private static List<string> IlNames(string source)
    {
        var export = IlExport.Export([source]);
        return export.Lambdas.Select(f => export.Labels.Owner(f.Id) + "." + export.Labels.Name(f.Id)).ToList();
    }

    private static bool InVmModule(string source, string name) =>
        Encoding.UTF8.GetString(Backends.EmitVm([source], "P")).Contains(name);

    private static string[] CLifted(string source) =>
        Regex.Matches(Backends.EmitC([source], "P"), @"^static \S+ \*?(tcs_\w+)\((?:void \*\*|void \*, const void \*).*\);$", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToArray();

    [Fact]
    public void ALambda_KeepsItsNamesInTheIlTheVmAndC_WhenItsCodeChanges()
    {
        var before = Program("x => x + 1");
        var after = Program("x => x + 2");
        Assert.Equal(["P.Main()<lambda0>"], IlNames(before));
        Assert.Equal(IlNames(before), IlNames(after));
        Assert.True(InVmModule(before, "P.Main()<lambda0>"));
        Assert.True(InVmModule(after, "P.Main()<lambda0>"));
        var c = Names.CMethod("P", "Main()<lambda0>");
        Assert.Equal([c], CLifted(before));
        Assert.Equal([c], CLifted(after));
    }

    private const string Keep = """
            public static int Keep(List<int> xs)
            {
                Func<int, int> twice = x => x * 2;
                xs.Sort((a, b) => b - a);
                return twice(xs[0]);
            }
            public static void Main() { Console.WriteLine(Keep(new List<int> { 1, 3, 2 })); }
        }
        """;

    // A function value written in another body, before or after, renames none of them: each is numbered in its own body
    [Fact]
    public void ALambdaInAnotherBody_DoesNotRenameThem()
    {
        var before = CLifted(Head + Keep);
        var after = CLifted(Head + "    public static Func<int, int> Extra = x => x + 1;\n    public static int Other() { Func<int> f = () => 1; return f(); }\n" + Keep);
        Assert.Contains(Names.CMethod("P", "Keep(List<int>)<lambda0>"), before);
        Assert.Contains(Names.CMethod("P", "Keep(List<int>)<lambda1>"), before);
        Assert.All(before, n => Assert.Contains(n, after));
        Assert.True(after.Length > before.Length);
    }

    // A comparator is a function of the element type and the way it compares: two sorts of one element type share it
    [Fact]
    public void AComparator_IsNamedByWhatItCompares()
    {
        var names = CLifted(Head + "    public static void Main() { var a = new List<int> { 2, 1 }; var b = new List<int> { 4, 3 }; a.Sort(); b.Sort(); a.Sort((x, y) => y - x); Console.WriteLine(a[0] + b[0]); }\n}\n");
        Assert.Single(names, n => n == Names.CComparator("natural", TcsC.CType.I32.Key));
        Assert.Single(names, n => n == Names.CComparator("comparison", TcsC.CType.I32.Key));
    }
}
