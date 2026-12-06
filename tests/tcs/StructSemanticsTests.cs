namespace TinyCs.Tests;

// Value semantics of data structs (copy points of il-spec §10)
public class StructSemanticsTests
{
    private const string Vec = """
        public struct Vec2
        {
            public float X;
            public float Y;
        }
        """;

    [Fact]
    public void Assignment_Copies()
    {
        var result = TestHelper.CompileAndRunVm(Vec + """
            public class T
            {
                public static string Test()
                {
                    var a = new Vec2();
                    a.X = 1.0f;
                    var b = a;
                    b.X = 99.0f;
                    return $"{a.X}|{b.X}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|99", result);
    }

    [Fact]
    public void ArgumentAndReturn_Copy()
    {
        var result = TestHelper.CompileAndRunVm(Vec + """
            public class T
            {
                static Vec2 Bump(Vec2 v)
                {
                    v.X = v.X + 10.0f;
                    return v;
                }
                public static string Test()
                {
                    var a = new Vec2();
                    a.X = 1.0f;
                    var b = Bump(a);
                    return $"{a.X}|{b.X}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|11", result);
    }

    // In C#, the default of a struct-typed field is a zero-initialized struct value
    // (making it nil turns member access into a runtime error)
    [Fact]
    public void ClassField_DefaultsToZeroedStruct()
    {
        var result = TestHelper.CompileAndRunVm(Vec + """
            public class Holder
            {
                public Vec2 Pos;
                public static string Test()
                {
                    var h = new Holder();
                    return $"{h.Pos.X}|{h.Pos.Y}";
                }
            }
            """, "Holder.Test()");
        Assert.Equal("0|0", result);
    }

    [Fact]
    public void ArrayElement_InPlaceWrite_AndReadCopies()
    {
        var result = TestHelper.CompileAndRunVm(Vec + """
            public class T
            {
                public static string Test()
                {
                    var arr = new Vec2[2];
                    arr[0] = new Vec2();
                    arr[0].X = 5.0f;
                    var p = arr[0];
                    p.X = 42.0f;
                    return $"{arr[0].X}|{p.X}";
                }
            }
            """, "T.Test()");
        Assert.Equal("5|42", result);
    }

    // ---- struct member (instance method / property / ctor) ----

    private const string Counter = """
        public struct Counter
        {
            public int N;
            public void Inc() { N = N + 1; }
            public int Twice() { return N * 2; }
        }
        """;

    // A method call on a variable receiver mutates the variable itself (matching C#)
    [Fact]
    public void StructMethod_MutatesReceiverVariable()
    {
        var result = TestHelper.CompileAndRunVm(Counter + """
            public class T
            {
                public static string Test()
                {
                    var c = new Counter();
                    c.Inc();
                    c.Inc();
                    return $"{c.N}|{c.Twice()}";
                }
            }
            """, "T.Test()");
        Assert.Equal("2|4", result);
    }

    // A List indexer is a property (rvalue) — mutations of the copy are discarded
    [Fact]
    public void StructMethod_OnListIndexer_MutatesCopyOnly()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            """ + Counter + """
            public class T
            {
                public static int Test()
                {
                    var list = new List<Counter>();
                    list.Add(new Counter());
                    list[0].Inc();
                    return list[0].N;
                }
            }
            """, "T.Test()");
        Assert.Equal("0", result);
    }

    // An array element is a variable — mutations persist
    [Fact]
    public void StructMethod_OnArrayElement_MutatesInPlace()
    {
        var result = TestHelper.CompileAndRunVm(Counter + """
            public class T
            {
                public static int Test()
                {
                    var arr = new Counter[1];
                    arr[0] = new Counter();
                    arr[0].Inc();
                    return arr[0].N;
                }
            }
            """, "T.Test()");
        Assert.Equal("1", result);
    }

    // An explicit ctor runs its body after zero initialization. `new S()` does not go through the ctor and is zero
    [Fact]
    public void StructCtor_InitializesFields_AndNewStaysZero()
    {
        var result = TestHelper.CompileAndRunVm("""
            public struct V
            {
                public int X;
                public int Y;
                public V(int x) { X = x * 2; Y = 1; }
            }
            public class T
            {
                public static string Test()
                {
                    var a = new V(21);
                    var b = new V();
                    return $"{a.X}|{a.Y}|{b.X}";
                }
            }
            """, "T.Test()");
        Assert.Equal("42|1|0", result);
    }

    [Fact]
    public void StructAutoProperty_ReadWriteAndCompound()
    {
        var result = TestHelper.CompileAndRunVm("""
            public struct P
            {
                public int V { get; set; }
            }
            public class T
            {
                public static int Test()
                {
                    var p = new P();
                    p.V = 5;
                    p.V += 2;
                    return p.V;
                }
            }
            """, "T.Test()");
        Assert.Equal("7", result);
    }

    [Fact]
    public void StructCustomProperty_UsesAccessors()
    {
        var result = TestHelper.CompileAndRunVm("""
            public struct B
            {
                public int Raw;
                public int Doubled
                {
                    get { return Raw * 2; }
                    set { Raw = value; }
                }
            }
            public class T
            {
                public static string Test()
                {
                    var b = new B();
                    b.Doubled = 21;
                    return $"{b.Raw}|{b.Doubled}";
                }
            }
            """, "T.Test()");
        Assert.Equal("21|42", result);
    }

    // Indexers are outside the subset
    [Fact]
    public void StructIndexer_ReportsDiagnostic()
    {
        var result = Checker.Check([Vec.Replace(
            "public float Y;",
            "public float Y; public int this[int i] { get { return 1; } }")]);
        Assert.Contains(result.Errors,
            e => e.Contains("StructMember"));
    }

    // Copying a struct-in-struct must be recursive (with a shallow copy,
    // partial writes through the copy alias)
    [Fact]
    public void NestedStruct_CopyIsDeep()
    {
        var result = TestHelper.CompileAndRunVm("""
            public struct Inner
            {
                public int V;
            }
            public struct Outer
            {
                public Inner I;
            }
            public class T
            {
                public static string Test()
                {
                    var a = new Outer();
                    a.I.V = 1;
                    var b = a;
                    b.I.V = 99;
                    return $"{a.I.V}|{b.I.V}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|99", result);
    }

    // ---- record struct ----

    [Fact]
    public void RecordStruct_PositionalCreate_AndNewIsZero()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record struct Pair(int A, string B);
            public class T
            {
                public static string Test()
                {
                    var p = new Pair(3, "sx");
                    var z = new Pair();
                    return $"{p.A}|{p.B}|{z.A}";
                }
            }
            """, "T.Test()");
        Assert.Equal("3|sx|0", result);
    }

    [Fact]
    public void RecordStruct_ValueEquality()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record struct Pair(int A, string B);
            public class T
            {
                public static string Test()
                {
                    var a = new Pair(1, "s");
                    var b = new Pair(1, "s");
                    var c = new Pair(2, "s");
                    return $"{a == b}|{a == c}|{a != c}";
                }
            }
            """, "T.Test()");
        Assert.Equal("True|False|True", result);
    }

    [Fact]
    public void RecordStruct_With_CopiesAndOverrides()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record struct Pair(int A, string B);
            public class T
            {
                public static string Test()
                {
                    var a = new Pair(1, "x");
                    var c = a with { A = 9 };
                    return $"{a.A}|{c.A}|{c.B}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|9|x", result);
    }

    // A parameterless struct constructor is outside the subset, and an empty primary parameter list of a record struct is one
    // (new R() would run the field initializers, which tcs does not)
    [Theory]
    [InlineData("public record struct R() { public int X = 7; }")]
    [InlineData("public readonly record struct R() { public int X { get; init; } = 7; }")]
    [InlineData("public struct R { public int X = 7; public R() { } }")]
    public void ParameterlessStructConstructor_IsUnsupported(string declaration)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => new R().X; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("TCS1001") && error.Contains("StructMember(ConstructorDeclaration)"));
    }

    [Theory]
    [InlineData("public record struct R(int N) { public int X = 7; }", "new R(1).X")]
    [InlineData("public record struct R { public int X; }", "new R().X")]
    public void RecordStruct_WithParametersOrWithoutList_IsAccepted(string declaration, string read)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => " + read + "; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void RecordStruct_AssignmentCopies()
    {
        var result = TestHelper.CompileAndRunVm("""
            public record struct Pair(int A, string B);
            public class T
            {
                public static string Test()
                {
                    var a = new Pair(1, "x");
                    var b = a;
                    b.A = 5;
                    return $"{a.A}|{b.A}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|5", result);
    }

    // Nested struct values are compared by value via transitive field expansion
    [Fact]
    public void RecordStruct_NestedStructValueEquality()
    {
        var result = TestHelper.CompileAndRunVm("""
            public struct Inner
            {
                public int V;
            }
            public record struct Outer(Inner I, int K);
            public class T
            {
                public static string Test()
                {
                    var i = new Inner();
                    i.V = 7;
                    var a = new Outer(i, 1);
                    var b = new Outer(i, 1);
                    i.V = 8;
                    var c = new Outer(i, 1);
                    return $"{a == b}|{a == c}";
                }
            }
            """, "T.Test()");
        Assert.Equal("True|False", result);
    }

    // ---- Copy elision for readonly struct ----

    [Fact]
    public void ReadonlyStruct_ValueFlowStaysCorrect()
    {
        var result = TestHelper.CompileAndRunVm("""
            public readonly struct R
            {
                public readonly int X;
                public R(int x) { X = x; }
                public int Plus(int d) { return X + d; }
            }
            public class T
            {
                static R Bump(R r) { return new R(r.X + 10); }
                public static string Test()
                {
                    var a = new R(1);
                    var b = Bump(a);
                    return $"{a.X}|{b.X}|{b.Plus(5)}";
                }
            }
            """, "T.Test()");
        Assert.Equal("1|11|16", result);
    }

    // Every instance field of a readonly struct is readonly (CS8340), and every instance auto property has no set accessor (CS8341)
    [Theory]
    [InlineData("public int X;", "CS8340")]
    [InlineData("public int X, Y;", "CS8340")]
    [InlineData("public int X { get; set; }", "CS8341")]
    public void ReadonlyStruct_MutableInstanceMember_IsRejected(string member, string code)
    {
        var result = Checker.Check(["public readonly struct S { " + member + " } public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
    }

    [Theory]
    [InlineData("public readonly int X;")]
    [InlineData("public static int X;")]
    [InlineData("public const int X = 1;")]
    [InlineData("public int X { get; }")]
    [InlineData("public int X { get; init; }")]
    [InlineData("public static int X { get; set; }")]
    [InlineData("public int X { get => 1; set { } }")]
    public void ReadonlyStruct_ReadonlyOrStaticMember_IsAccepted(string member)
    {
        var result = Checker.Check(["public readonly struct S { " + member + " } public class T { public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    private const string ReadonlyFieldTypes = "public struct In { public int X; } public struct S { public int X; public int P { get; set; } public In In; } public class K { public int X; } ";

    // A member of a struct held in a readonly field is part of that field, so writing the member writes the field:
    // outside a constructor of the field's type it is CS1648 (CS1650 for a static field), at any depth of struct members
    [Theory]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { h.Value.X = 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { h.Value.X++; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { --h.Value.X; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { h.Value.X += 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { h.Value.P = 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { h.Value.In.X = 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { (h.Value).X = 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; } public class T { public static void Write(H h) { int y; (h.Value.X, y) = (1, 2); } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; public void Write() { Value.X = 7; } }", "CS1648")]
    [InlineData("public class H { public readonly S Value; public void Write() { this.Value.X = 7; } }", "CS1648")]
    [InlineData("public struct H { public readonly S Value; public void Write() { Value.X = 7; } }", "CS1648")]
    [InlineData("public struct O { public readonly S Value; } public class H { public O Outer; public void Write() { Outer.Value.X = 7; } }", "CS1648")]
    [InlineData("public struct O { public readonly S Value; public O(int x) { Value.X = x; } } public class H { public O Outer; public H() { Outer.Value.X = 7; } }", "CS1648")]
    [InlineData("public struct O { public S Value; } public class H { public readonly O Outer; public void Write() { Outer.Value.X = 7; } }", "CS1648")]
    [InlineData("public class H { public static readonly S Shared; } public class T { public static void Write() { H.Shared.X = 7; } }", "CS1650")]
    public void ReadonlyStructField_MemberWrite_IsRejected(string declarations, string code)
    {
        var result = Checker.Check([ReadonlyFieldTypes + declarations]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
    }

    // The constructor of the field's type may write the members, and a struct reached through a mutable field, a reference or an array element is not part of a readonly field
    [Theory]
    [InlineData("public class H { public readonly S Value; public H() { Value.X = 7; this.Value.In.X = 7; Value.X++; Value.P += 7; } }")]
    [InlineData("public struct H { public readonly S Value; public H(int x) { Value.X = x; this.Value.In.X = x; } }")]
    [InlineData("public class H { public readonly S Value; public int Q { get => Value.X; init { Value.X = value; } } }")]
    [InlineData("public class H { public S Value; } public class T { public static void Write(H h) { h.Value.X = 7; h.Value.In.X++; } }")]
    [InlineData("public class H { public readonly K Value = new K(); } public class T { public static void Write(H h) { h.Value.X = 7; } }")]
    [InlineData("public class H { public readonly S[] Values = new S[1]; } public class T { public static void Write(H h) { h.Values[0].X = 7; } }")]
    [InlineData("public class H { public readonly S Value; } public class T { public static int Write(H h) { var s = h.Value; s.X = 7; return s.X + h.Value.X + h.Value.In.X; } }")]
    public void ReadonlyStructField_MemberWriteInConstructorOrOtherStorage_IsAccepted(string declarations)
    {
        var result = Checker.Check([ReadonlyFieldTypes + declarations]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // When the member itself cannot be written either, C# reports the member (CS0191, CS0200) rather than the struct that holds it
    [Theory]
    [InlineData("public class H { public readonly G Value; public void Write() { Value.F = 7; } }", "CS0191")]
    [InlineData("public class H { public readonly G Value; public void Write() { Value.P = 7; } }", "CS0200")]
    [InlineData("public class H { static G Make() => default; public void Write() { Make().F = 7; } }", "CS0191")]
    [InlineData("public class H { static G Make() => default; public void Write() { Make().P = 7; } }", "CS0200")]
    public void StructMemberWrite_MemberError_IsReportedBeforeHolder(string declarations, string code)
    {
        var result = Checker.Check(["public struct G { public readonly int F; public int P => 1; } " + declarations]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
        Assert.Single(result.Errors);
    }

    private const string ReadonlySetterTypes = """
        public readonly struct R { public static int Count; public readonly int F; public int P { get => F; set { Count += value; } } }
        public struct U { public static int Count; public int F; public int P { get => F; readonly set { Count += value; } } }
        public struct V { public static int Count; public int F; public readonly int P { get => F; set { Count += value; } } }
        public struct W { public static int Count; public int F; public int P { readonly get => F; set { Count += value; } } }
        public struct O { public R R; }
        public class H { public readonly R Rv; public readonly U Uv; public readonly V Vv; public readonly W Wv; public readonly O Ov; public static readonly R Shared; }
        public class T
        {
            static R MakeR() => default;
            static U MakeU() => default;
            static V MakeV() => default;
            static W MakeW() => default;

        """;

    // A setter that cannot change `this` (of a readonly struct, a readonly property, or a readonly set accessor) does not write the struct,
    // so it can be called on a readonly field or on a value. A readonly get accessor alone does not make the setter readonly
    [Theory]
    [InlineData("h.Rv.P = 7;")]
    [InlineData("h.Rv.P += 7; h.Rv.P++;")]
    [InlineData("H.Shared.P = 7;")]
    [InlineData("h.Ov.R.P = 7;")]
    [InlineData("MakeR().P = 7; MakeR().P++;")]
    [InlineData("h.Uv.P = 7;")]
    [InlineData("MakeU().P = 7;")]
    [InlineData("h.Vv.P = 7;")]
    [InlineData("MakeV().P = 7;")]
    public void ReadonlySetter_OnReadonlyFieldOrValue_IsAccepted(string statements)
    {
        var result = Checker.Check([ReadonlySetterTypes + "public static void Write(H h) { " + statements + " } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Theory]
    [InlineData("h.Wv.P = 7;", "CS1648")]
    [InlineData("MakeW().P = 7;", "CS1612")]
    public void ReadonlyGetterOnly_OnReadonlyFieldOrValue_IsRejected(string statements, string code)
    {
        var result = Checker.Check([ReadonlySetterTypes + "public static void Write(H h) { " + statements + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
    }

    [Fact]
    public void ReadonlySetter_OnReadonlyFieldOrValue_CallsSetter()
    {
        var result = TestHelper.CompileAndRunVm(ReadonlySetterTypes + """
                public static string Test()
                {
                    var h = new H();
                    h.Rv.P = 1;
                    h.Rv.P += 2;
                    h.Rv.P++;
                    H.Shared.P = 4;
                    h.Ov.R.P = 8;
                    MakeR().P = 16;
                    h.Uv.P = 1;
                    MakeU().P = 2;
                    h.Vv.P = 1;
                    MakeV().P = 2;
                    return $"{R.Count}|{U.Count}|{V.Count}|{h.Uv.F}|{h.Vv.F}";
                }
            }
            """, "T.Test()");
        Assert.Equal("32|3|3|0|0", result);
    }

    private const string ReadonlyMemberTypes = """
        public class K { public int X; }
        public struct In { public int X; public int P { get => X; set { X = value; } } }
        public struct S
        {
            public int F; public In N; public K Kf; public int[] A; public static int St;
            public int Auto { get; set; }
            public int P { get => F; set { F = value; } }
            public int RP { get => F; readonly set { St = value; } }

        """;

    // `this` is a readonly variable in a readonly method, property or accessor of a struct,
    // so its instance fields (through nested struct fields too) and its properties with a setter that writes `this` cannot be written
    [Theory]
    [InlineData("public readonly void M(int v) { F = v; }", "F")]
    [InlineData("public readonly void M(int v) { this.F = v; }", "this.F")]
    [InlineData("public readonly void M(int v) { (F) = v; }", "F")]
    [InlineData("public readonly void M(int v) => F = v;", "F")]
    [InlineData("public readonly void M(int v) { F += v; }", "F")]
    [InlineData("public readonly void M() { F++; }", "F")]
    [InlineData("public readonly void M() { --this.F; }", "this.F")]
    [InlineData("public readonly void M(int v) { N.X = v; }", "N.X")]
    [InlineData("public readonly void M(int v) { this.N.X = v; }", "this.N.X")]
    [InlineData("public readonly void M(int v) { N.P = v; }", "N.P")]
    [InlineData("public readonly void M(int v) { P = v; }", "P")]
    [InlineData("public readonly void M(int v) { this.P = v; }", "this.P")]
    [InlineData("public readonly void M(int v) { P += v; }", "P")]
    [InlineData("public readonly void M(int v) { Auto = v; }", "Auto")]
    [InlineData("public readonly void M() { Auto++; }", "Auto")]
    [InlineData("public readonly void M() { int y; (F, y) = (1, 2); }", "F")]
    [InlineData("public readonly int Q => F++;", "F")]
    [InlineData("public readonly int Q { get { F = 1; return F; } }", "F")]
    [InlineData("public readonly int Q { get => F; set { F = value; } }", "F")]
    [InlineData("public int Q { readonly get { F++; return F; } set { F = value; } }", "F")]
    [InlineData("public int Q { get => F; readonly set { F = value; } }", "F")]
    [InlineData("public int Q { get => F; readonly set => F = value; }", "F")]
    public void ReadonlyMember_WritingThis_IsRejected(string member, string target)
    {
        var result = Checker.Check([ReadonlyMemberTypes + member + " } public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1604: Cannot assign to '" + target + "' because it is read-only"));
        Assert.Single(result.Errors);
    }

    // A readonly member can still write what is not part of `this`: a static, an object or array a field refers to, a copy of `this`,
    // and a property whose setter is readonly. Members and accessors without readonly write `this` as before
    [Theory]
    [InlineData("public readonly void M(int v) { St = v; S.St += v; St++; }")]
    [InlineData("public readonly void M(int v) { Kf.X = v; this.Kf.X++; A[0] = v; this.A[0] += v; }")]
    [InlineData("public readonly void M(int v) { RP = v; this.RP = v; }")]
    [InlineData("public readonly void M(int v) { var s = this; s.F = v; s.N.X = v; s.P = v; s.Auto++; int l = F; l++; }")]
    [InlineData("public readonly int M() { return F + N.X + RP; }")]
    [InlineData("public readonly In M(int v) { var n = new In { X = v }; return n; }")]
    [InlineData("public static void M(S s, int v) { s.F = v; s.N.X = v; }")]
    [InlineData("public void M(int v) { F = v; this.F += v; F++; N.X = v; N.P = v; P = v; Auto = v; }")]
    [InlineData("public int Q { get { F++; return F; } set { F = value; } }")]
    [InlineData("public int Q { readonly get => F; set { F = value; } }")]
    [InlineData("public int Q { get { F++; return F; } readonly set { St = value; } }")]
    [InlineData("public int Q { get => F; init { F = value; N.X = value; } }")]
    [InlineData("public S(int v) { F = v; N = default; N.X = v; Kf = null; A = null; Auto = v; }")]
    public void ReadonlyMember_WritingOutsideThis_AndOtherMembers_AreAccepted(string member)
    {
        var result = Checker.Check([ReadonlyMemberTypes + member + " } public class T { public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // `readonly` on a method, a property or an accessor is written once, on an instance member of a struct:
    // not on a static member (CS8657), not on both a property and its accessor (CS8660) or on both accessors (CS8661),
    // on an accessor only when the property has both (CS8664), not on an init accessor (CS8903),
    // and not where an auto property still has a set accessor to write `this` (CS8658 / CS8659)
    [Theory]
    [InlineData("public int P { readonly get => F; }", "CS8664: 'S.P': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor")]
    [InlineData("public int P { readonly get; }", "CS8664: 'S.P': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor")]
    [InlineData("public int P { readonly set { } }", "CS8664: 'S.P': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor")]
    [InlineData("public int P { readonly init { } }", "CS8664: 'S.P': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor", "CS8903: 'init' accessors cannot be marked 'readonly'. Mark 'S.P' readonly instead.")]
    [InlineData("public int P { get => F; readonly init { } }", "CS8903: 'init' accessors cannot be marked 'readonly'. Mark 'S.P' readonly instead.")]
    [InlineData("public readonly int P { readonly get => F; set { } }", "CS8660: Cannot specify 'readonly' modifiers on both property or indexer 'S.P' and its accessor. Remove one of them.")]
    [InlineData("public int P { readonly get => F; readonly set { } }", "CS8661: Cannot specify 'readonly' modifiers on both accessors of property or indexer 'S.P'. Instead, put a 'readonly' modifier on the property itself.")]
    [InlineData("public static int P { readonly get => G; set => G = value; }", "CS8657: Static member 'S.P.get' cannot be marked 'readonly'.")]
    [InlineData("public static int P { get; readonly set; }", "CS8657: Static member 'S.P.set' cannot be marked 'readonly'.")]
    [InlineData("public static int P { readonly get => G; }", "CS8664: 'S.P': 'readonly' can only be used on accessors if the property or indexer has both a get and a set accessor", "CS8657: Static member 'S.P.get' cannot be marked 'readonly'.")]
    [InlineData("public static int P { readonly get => G; readonly set { } }", "CS8661: Cannot specify 'readonly' modifiers on both accessors of property or indexer 'S.P'. Instead, put a 'readonly' modifier on the property itself.", "CS8657: Static member 'S.P.get' cannot be marked 'readonly'.", "CS8657: Static member 'S.P.set' cannot be marked 'readonly'.")]
    [InlineData("public static readonly int P => 1;", "CS8657: Static member 'S.P' cannot be marked 'readonly'.")]
    [InlineData("public static readonly int P { get; set; }", "CS8657: Static member 'S.P' cannot be marked 'readonly'.")]
    [InlineData("public static readonly int P { readonly get => G; set { } }", "CS8657: Static member 'S.P' cannot be marked 'readonly'.", "CS8660: Cannot specify 'readonly' modifiers on both property or indexer 'S.P' and its accessor. Remove one of them.")]
    [InlineData("public static readonly int M() => 1;", "CS8657: Static member 'S.M()' cannot be marked 'readonly'.")]
    [InlineData("public static readonly T M<T>(T a, int[] b, S? c) => a;", "CS8657: Static member 'S.M<T>(T, int[], S?)' cannot be marked 'readonly'.")]
    [InlineData("public int P { get; readonly set; }", "CS8658: Auto-implemented 'set' accessor 'S.P.set' cannot be marked 'readonly'.")]
    [InlineData("public readonly int P { get; set; }", "CS8659: Auto-implemented property 'S.P' cannot be marked 'readonly' because it has a 'set' accessor.")]
    [InlineData("public readonly int P { get; readonly set; }", "CS8659: Auto-implemented property 'S.P' cannot be marked 'readonly' because it has a 'set' accessor.", "CS8660: Cannot specify 'readonly' modifiers on both property or indexer 'S.P' and its accessor. Remove one of them.")]
    [InlineData("public readonly S(int x) { F = x; }", "CS0106: The modifier 'readonly' is not valid for this item")]
    [InlineData("public static readonly S operator +(S a, S b) => a;", "CS0106: The modifier 'readonly' is not valid for this item")]
    public void ReadonlyModifier_MisplacedInStruct_IsRejected(string member, params string[] expected)
    {
        var result = Checker.Check(["public struct S { public int F; public static int G; " + member + " } public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        foreach (var e in expected) Assert.Contains(result.Errors, error => error.Contains("error " + e));
        Assert.Equal(expected.Length, result.Errors.Count);
    }

    // Outside a struct `this` is not a variable a member could change, so `readonly` is not a modifier of a method, a property or an accessor there (CS0106, once per modifier)
    [Theory]
    [InlineData("public class K { public int F; public int P { readonly get => F; set => F = value; } }", 1)]
    [InlineData("public class K { public int F; public readonly int M() => F; }", 1)]
    [InlineData("public class K { public readonly int P => 1; }", 1)]
    [InlineData("public class K { public int P { readonly get => 1; } }", 1)]
    [InlineData("public class K { public int F; public readonly int P { readonly get => F; set { } } }", 2)]
    [InlineData("public class K { public static readonly int M() => 1; }", 1)]
    [InlineData("public static class K { public static readonly int M() => 1; }", 1)]
    [InlineData("public record K(int X) { public readonly int M() => X; }", 1)]
    [InlineData("public interface K { readonly int M(); readonly int P { get; } }", 2)]
    public void ReadonlyModifier_OnMemberOutsideStruct_IsRejected(string declaration, int count)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => 0; }"]);
        Assert.False(result.Success);
        Assert.All(result.Errors, error => Assert.Contains("error CS0106: The modifier 'readonly' is not valid for this item", error));
        Assert.Equal(count, result.Errors.Count);
    }

    [Theory]
    [InlineData("public struct S { public int F; public int P { readonly get => F; set => F = value; } }")]
    [InlineData("public struct S { public int F; public static int G; public int P { get => F; readonly set { G = value; } } }")]
    [InlineData("public struct S { public int P { readonly get; set; } }")]
    [InlineData("public struct S { public int F; public readonly int P { get => F; } }")]
    [InlineData("public struct S { public int F; public readonly int P => F; }")]
    [InlineData("public struct S { public static int G; public readonly int P { get => G; set { G = value; } } }")]
    [InlineData("public struct S { public readonly int P { get; } }")]
    [InlineData("public struct S { public readonly int P { get; init; } }")]
    [InlineData("public struct S { public int F; public readonly int M() => F; public readonly T Id<T>(T a) => a; }")]
    [InlineData("public readonly struct S { public readonly int M() => 1; public int P { readonly get => 1; set { } } }")]
    [InlineData("public record struct S(int X) { public readonly int M() => X; public int P { readonly get => X; set { } } }")]
    [InlineData("public struct S { public readonly int F; public static readonly int G = 1; public static int P { get; set; } public static int M() => G; }")]
    [InlineData("public class K { public readonly int F; public static readonly int G = 1; public int P { get; set; } public int Q { get; init; } }")]
    public void ReadonlyModifier_WellPlaced_IsAccepted(string declaration)
    {
        var result = Checker.Check([declaration + " public class T { public static int Test() => 0; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void ReadonlyRecordStruct_CreateReadEquality()
    {
        var result = TestHelper.CompileAndRunVm("""
            public readonly record struct Rp(int X, int Y);
            public class T
            {
                public static string Test()
                {
                    var a = new Rp(2, 3);
                    var b = new Rp(2, 3);
                    return $"{a.X + a.Y}|{a == b}";
                }
            }
            """, "T.Test()");
        Assert.Equal("5|True", result);
    }

    // Elements of `new S[n]` are zero-valued structs (not nil). Length is n too
    [Fact]
    public void NewStructArray_ElementsAreZeroValues()
    {
        var result = TestHelper.CompileAndRunVm(Vec + """
            public class T
            {
                public static string Test()
                {
                    var arr = new Vec2[3];
                    arr[1].X = 5.0f;
                    var ints = new int[2];
                    ints[1] = ints[0] + 7;
                    var flags = new bool[2];
                    return $"{arr[0].X}|{arr[1].X}|{arr.Length}|{ints[1]}|{ints.Length}|{flags[0]}";
                }
            }
            """, "T.Test()");
        Assert.Equal("0|5|3|7|2|False", result);
    }

    // Contains / IndexOf / Remove on struct elements use value equality (C#'s
    // EqualityComparer<T>.Default is memberwise)
    [Fact]
    public void ListOfStruct_ContainsIndexOfRemove_UseValueEquality()
    {
        var result = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            public struct Vec2 { public float X; public float Y; }
            public record struct Pt(int X, int Y);
            public class T
            {
                public static string Test()
                {
                    var vs = new List<Vec2>();
                    var v = new Vec2(); v.X = 1.0f;
                    vs.Add(v);
                    var probe = new Vec2(); probe.X = 1.0f;
                    var pts = new List<Pt> { new Pt(1, 2), new Pt(3, 4) };
                    var removed = pts.Remove(new Pt(1, 2));
                    return $"{vs.Contains(probe)}|{vs.IndexOf(probe)}|{pts.Contains(new Pt(3, 4))}|{pts.IndexOf(new Pt(3, 4))}|{removed}|{pts.Count}";
                }
            }
            """, "T.Test()");
        Assert.Equal("True|0|True|0|True|1", result);
    }
}
