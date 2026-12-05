namespace TinyCs.Backends.Tests;

// C# folds the constant int.MinValue % -1 to 0 in every constant expression (checked or not), while the same remainder of non-constant operands
// throws OverflowException on .NET and faults in C and the VM (il-spec §5).
// The expected values are the stdout of running the same program on CoreCLR
public class ConstantRemainderDifferentialTests
{
    [CFact]
    public void ConstantRemainder_MinValueByMinusOne_IsZero()
    {
        var output = Backends.AssertParity("""
            using System;
            public enum E { Zero = int.MinValue % -1 }
            public class C { public const int Zero = int.MinValue % -1; }
            public record R { public const int Zero = int.MinValue % -1; }
            public struct S { public const int Zero = int.MinValue % -1; }
            public class P
            {
                const int Zero = int.MinValue % -1;

                static int Default(int x = int.MinValue % -1) { return x; }

                static string Case(int x)
                {
                    switch (x)
                    {
                        case int.MinValue % -1: return "zero";
                        default: return "other";
                    }
                }

                static string Arm(int x) => x switch { int.MinValue % -1 => "zero", _ => "other" };

                public static void Main()
                {
                    const int unread = int.MinValue % -1;
                    const int local = int.MinValue % -1;
                    Console.WriteLine(local);
                    Console.WriteLine(Zero);
                    Console.WriteLine(C.Zero);
                    Console.WriteLine(R.Zero);
                    Console.WriteLine(S.Zero);
                    Console.WriteLine((int)E.Zero);
                    Console.WriteLine(Default());
                    Console.WriteLine(Case(0) + " " + Case(1));
                    Console.WriteLine(Arm(0) + " " + Arm(1));
                    int z = 0;
                    Console.WriteLine(z is (int.MinValue % -1));
                    Console.WriteLine(new int[int.MinValue % -1].Length);
                    Console.WriteLine(int.MinValue % -1);
                    Console.WriteLine(checked(int.MinValue % -1));
                    Console.WriteLine(unchecked(int.MinValue % -1));
                    Console.WriteLine((int.MinValue % -1) + 1);
                    float f = int.MinValue % -1;
                    Console.WriteLine(f);
                    int? n = int.MinValue % -1;
                    Console.WriteLine(n);
                    Console.WriteLine(int.MaxValue % -1);
                    Console.WriteLine(int.MinValue % 3);
                    Console.WriteLine(int.MinValue % int.MinValue);
                    Console.WriteLine(-7 % 2);
                    Console.WriteLine(7 % -2);
                }
            }
            """, "P");
        Assert.Equal(string.Join("\n",
            "0", "0", "0", "0", "0", "0", "0", "zero other", "zero other", "True", "0", "0", "0", "0", "1", "0", "0",
            "0", "-2", "0", "-1", "1"), output);
    }

    [CTheory]
    [InlineData("a % b")]
    [InlineData("a % -1")]
    [InlineData("int.MinValue % b")]
    [InlineData("checked(a % b)")]
    [InlineData("unchecked(a % b)")]
    public void NonConstantRemainder_MinValueByMinusOne_FaultsAfterPrecedingOutput(string expr)
    {
        var source = $$"""
            using System;
            public class P
            {
                static int Eval(int a, int b) { return {{expr}}; }
                public static void Main()
                {
                    Console.WriteLine("before");
                    Console.WriteLine(Eval(Pick(0), Pick(1)));
                }
                static int Pick(int i) { return Args[i]; }
                static int[] Args = new int[] { int.MinValue, -1 };
            }
            """;
        Assert.Equal("before", Backends.AssertFaultParity(source, "P"));
    }
}
