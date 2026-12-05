namespace TinyCs.Backends.Tests;

// TinySystem.Random gives the same sequence for the same seed on .NET (the TinySystem facade), C and the tcs VM (il-spec §13).
// The expected values are the stdout of the same program on the three
public class RandomDifferentialTests
{
    [CFact]
    public void Random_SeededSequenceIsTheSameOnDotnetCAndVm()
    {
        var output = Backends.AssertParity("""
            using System;
            using Random = TinySystem.Random;
            public static class P
            {
                public static void Main()
                {
                    var r = new Random(12345);
                    Console.WriteLine(r.Next() + " " + r.Next(100) + " " + r.Next(-50, 50) + " " + r.Range(1, 6) + " " + r.Range(-7, -7));
                    Console.WriteLine(r.NextFloat() + " " + r.NextSingle() + " " + r.Next(5, 5) + " " + r.Next(0) + " " + r.Next(3));
                    Console.WriteLine(r.Range(int.MinValue, int.MaxValue) + " " + r.Next(int.MinValue, int.MaxValue) + " " + r.Range(int.MaxValue - 1, int.MaxValue));
                    int sum = 0;
                    float total = 0f;
                    for (int i = 0; i < 1000; i++)
                    {
                        sum += r.Next(1000) ^ r.Range(0, 2);
                        total += r.NextFloat();
                    }
                    Console.WriteLine(sum + " " + total);
                    var n = new Random(-1);
                    var z = new Random(0);
                    Console.WriteLine(n.Next() + " " + z.Next() + " " + new Random(int.MinValue).Range(0, 9));
                    Random.Seed(777);
                    var same = new Random(777);
                    Console.WriteLine(Random.Shared.Next(1000) + " " + same.Next(1000) + " " + Random.Shared.NextFloat() + " " + same.NextFloat());
                }
            }
            """, "P");
        var lines = output.Split('\n');
        Assert.Equal(6, lines.Length);
        // Shared after Seed(n) is the same sequence as new Random(n)
        var last = lines[5].Split(' ');
        Assert.Equal(last[0], last[1]);
        Assert.Equal(last[2], last[3]);
    }

    // An empty Range (max < min) stops on the three; .NET throws ArgumentOutOfRangeException
    [CTheory]
    [InlineData("r.Range(5, 4)")]
    [InlineData("r.Range(5, 3)")]
    [InlineData("r.Range(int.MinValue + 1, int.MinValue)")]
    [InlineData("Random.Shared.Range(0, -1)")]
    public void Random_EmptyRange_FaultsAfterPrecedingOutput(string expr)
    {
        Assert.Equal("before", Backends.AssertFaultParity($$"""
            using System;
            using Random = TinySystem.Random;
            public static class P
            {
                public static void Main()
                {
                    Random r = new Random(1);
                    Console.WriteLine("before");
                    Console.WriteLine({{expr}});
                    Console.WriteLine("after");
                }
            }
            """, "P"));
    }
}
