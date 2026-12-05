namespace TinyCs.Backends.Tests;

// Explicit creation of a nullable value type: `new T?()` is the T? without a value, and `new T?(v)` holds v converted to T.
// A target-typed `new()` whose target is T? still creates T (a value)
public class NullableCreationDifferentialTests
{
    [CFact]
    public void NewNullable_WithoutArgument_IsNull_WithArgument_HasValue()
    {
        var output = Backends.AssertParity("""
            using System;
            public enum E { A, B }
            public struct S { public int X; }
            public class Holder { public S? F; }
            public static class P
            {
                static int calls;
                static int Next() { calls++; return calls; }
                static int? Opt(int? x = new int?()) => x;
                static T? None<T>() where T : struct => new T?();
                static T? Some<T>(T v) where T : struct => new T?(v);
                public static void Main()
                {
                    int? i = new int?();
                    float? f = new float?();
                    bool? b = new bool?();
                    E? e = new E?();
                    S? s = new S?();
                    int? init = new int? { };
                    int? parenInit = new int?() { };
                    Console.WriteLine(i.HasValue + " " + f.HasValue + " " + b.HasValue + " " + e.HasValue + " " + s.HasValue + " " + init.HasValue + " " + parenInit.HasValue);
                    Console.WriteLine(Opt().HasValue + " " + None<int>().HasValue);
                    int? seven = new int?(7);
                    float? three = new float?(3);
                    E? eb = new E?(E.B);
                    S? sx = new S?(new S { X = 7 });
                    Console.WriteLine(seven.HasValue + " " + seven.Value + " " + three.Value / 2 + " " + eb.Value + " " + sx.Value.X + " " + Some(4).Value + " " + (new int?(5) + 1));
                    var local = new S { X = 1 };
                    var copied = new S?(local);
                    local.X = 2;
                    var h = new Holder();
                    h.F = new S?(local);
                    local.X = 3;
                    Console.WriteLine(copied.Value.X + " " + h.F.Value.X);
                    int? target = new();
                    Console.WriteLine(target.HasValue + " " + target.Value);
                    new int?(Next());
                    Console.WriteLine(calls);
                }
            }
            """, "P");
        Assert.Equal("False False False False False False False\nFalse False\nTrue 7 1.5 B 7 4 6\n1 2\nTrue 0\n1", output);
    }
}
