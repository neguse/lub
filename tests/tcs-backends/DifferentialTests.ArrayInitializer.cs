namespace TinyCs.Backends.Tests;

// An array initializer without `new` (`int[] a = { 1, 2 };`) where C# allows one: the initializer of a local, a field, a static field and an auto property.
// It creates the array as `new T[] { ... }` does, evaluating the elements left to right. The expected values are the stdout of running the same program on CoreCLR
public class ArrayInitializerDifferentialTests
{
    [CFact]
    public void ArrayInitializer_WithoutNew_IsTheArrayOfItsElements()
    {
        var output = Backends.AssertParity("""
            using System;
            public struct V { public int X; public V(int x) { X = x; } }
            public record R(int A);
            public class Holder
            {
                public int[] Items = { 4, 5 };
                public static string[] Names = { "a", "b", null };
                public static readonly float[] Weights = { 0.5f, 1.5f };
                public V[] Points { get; } = { new V(1), new V(2) };
                public R[] Records = { new R(7), null };
            }
            public static class P
            {
                static int Calls;
                static int Next() { Calls = Calls * 10 + 1; return Calls; }
                public static void Main()
                {
                    int[] a = { 1, 2, 3 };
                    int[] empty = { };
                    int[][] jagged = { new[] { 1 }, new int[] { 2, 3 }, null };
                    int[] order = { Next(), Next(), Next() };
                    object[] boxed = { 1, "s", null };
                    var h = new Holder();
                    Console.WriteLine(a.Length + " " + a[0] + a[1] + a[2] + " " + empty.Length);
                    Console.WriteLine(jagged[1][1] + " " + jagged.Length + " " + (jagged[2] == null));
                    Console.WriteLine(order[0] + " " + order[1] + " " + order[2]);
                    Console.WriteLine(boxed.Length + " " + boxed[1]);
                    Console.WriteLine(h.Items[0] + h.Items[1]);
                    Console.WriteLine(Holder.Names.Length + Holder.Names[1] + (Holder.Names[2] == null));
                    Console.WriteLine(Holder.Weights[0] + Holder.Weights[1]);
                    Console.WriteLine(h.Points[1].X + " " + h.Records[0].A + " " + (h.Records[1] == null));
                    a[0] = 9;
                    int[] b = { a[0], a.Length };
                    Console.WriteLine(b[0] + " " + b[1]);
                }
            }
            """, "P");
        Assert.Equal("3 123 0\n3 3 True\n1 11 111\n3 s\n9\n3bTrue\n2\n2 7 True\n9 3", output);
    }
}
