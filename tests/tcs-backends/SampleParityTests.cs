namespace TinyCs.Backends.Tests;

// Runs the samples on C (normal and GC stress), the VM (normal and GC stress) and real .NET, and requires stdout to match the expected strings.
// The expected strings and the digests of the kernels are here and nowhere else.
// The entry is given by a wrapper class
public class SampleParityTests
{
    private static string Entry(string expr) =>
        "public static class TcsEntry { public static void Main() { " +
        $"System.Console.WriteLine({expr}); }} }}";

    [CTheory]
    [InlineData("tests/tcs/samples/hello.cs",
        "Hello.Greet(\"TinyC#\") + \",\" + Hello.Add(2, 3).ToString()", "Hello, TinyC#!,5")]
    [InlineData("tests/tcs/samples/game.cs", "Battle.Run()", "Dragon: HP=145 [attacking] | alive=2")]
    [InlineData("tests/tcs/samples/inventory.cs", "Game.Test()", "Items=4 Total=330 Best=Sword Shield=1")]
    [InlineData("tests/tcs/samples/entity.cs", "EntitySample.Run()", "Slime:enemy@6,2 HP=13")]
    [InlineData("tests/tcs/samples/statemachine.cs", "StateMachineSample.Run()", "open,open,locked,closed")]
    [InlineData("tests/tcs/samples/collision.cs", "CollisionSample.Run()", "hit,miss,hit")]
    public void Sample_MatchesExpected(string sample, string expr, string expected)
    {
        var output = Backends.AssertParity(
            [Backends.Sample(sample), Entry(expr)], "TcsEntry");
        Assert.Equal(expected, output);
    }

    // The digest kernels print one float per line. The digest of the f32 bits (FNV-1a) is a fixed value on every path:
    // C computes it itself (tcs c --digest-f32), and for the VM it is computed here from stdout.
    // particles_struct does the same operations as particles, so its digest is the same
    [CTheory]
    [InlineData("sprite_update", "SpriteUpdate", "e8814b32")]
    [InlineData("spawn_churn", "SpawnChurn", "9274159d")]
    [InlineData("particles", "Particles", "8bf97e09")]
    [InlineData("particles_struct", "ParticlesStruct", "8bf97e09")]
    public void DigestKernel_MatchesFixedDigest(string kernel, string entry, string digest)
    {
        var source = Backends.Sample($"tests/tcs/DigestKernels/{kernel}.cs");
        Assert.Equal(digest, Backends.CompileAndRunC(Backends.EmitC([source], entry, digestF32: true)));
        if (Backends.VmEnabled) Assert.Equal(digest, Fnv(Backends.RunVm([source], entry)));
    }

    private static string Fnv(string stdout)
    {
        uint h = 2166136261;
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            uint bits = BitConverter.SingleToUInt32Bits(float.Parse(line, System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < 4; i++) h = unchecked((h ^ ((bits >> (8 * i)) & 0xFF)) * 16777619);
        }
        return h.ToString("x8");
    }
}
