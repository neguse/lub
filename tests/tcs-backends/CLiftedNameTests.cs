using System.Text.RegularExpressions;

namespace TinyCs.Backends.Tests;

/// <summary>
/// The C functions lifted out of a body (closures, sort comparators) are named from that body, so a body's C text does not depend on the other bodies.
/// </summary>
public class CLiftedNameTests
{
    private static string[] Lifted(string source) =>
        Regex.Matches(Backends.EmitC([source], "P"), @"^static \S+ (tcs_(?:closure|cmp)\w+)\(.*\);$", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToArray();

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

    private const string Head = "using System;\nusing System.Collections.Generic;\npublic static class P\n{\n";

    [Fact]
    public void LiftedFunctions_AreNamedFromTheirBody()
    {
        var names = Lifted(Head + Keep);
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.EndsWith("_of_tcs_m_P_Keep__ListZlintZg", n));
    }

    [Fact]
    public void ALambdaInAnotherBody_DoesNotRenameThem()
    {
        var before = Lifted(Head + Keep);
        var after = Lifted(Head + "    public static Func<int, int> Extra = x => x + 1;\n    public static int Other() { Func<int> f = () => 1; return f(); }\n" + Keep);
        Assert.All(before, n => Assert.Contains(n, after));
        Assert.True(after.Length > before.Length);
    }
}
