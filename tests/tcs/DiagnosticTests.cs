namespace TinyCs.Tests;

public class DiagnosticTests
{
    private static void AssertUnsupportedError(CheckResult result, string kind)
    {
        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            e => e.Contains("unsupported") && e.Contains(kind));
    }

    [Fact]
    public void CompileError_ReportsWithLocation()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test()
                {
                    return UndefinedVariable;
                }
            }
            """]);
        Assert.False(result.Success);
        Assert.NotEmpty(result.Errors);
        Assert.Contains("error CS", result.Errors[0]);
    }

    // Members that differ only in case coexist as separate names (`flash` and `Flash`)
    [Fact]
    public void MembersDifferingOnlyInCase_Coexist()
    {
        const string source = """
            public class Repro
            {
                public int flash;
                public void Flash() { flash = flash + 1; }
                public static int Test()
                {
                    var r = new Repro();
                    r.Flash();
                    r.Flash();
                    return r.flash;
                }
            }
            """;
        Assert.Equal("2,0", TestHelper.CompileAndRunVm(source, "Repro.Test() + \",\" + new Repro().flash"));
    }

    [Fact]
    public void SameNameInstanceOverload_IsSupported()
    {
        var result = TestHelper.CompileAndRunVm("""
            public class Repro
            {
                public int Flash() { return 1; }
                public int Flash(int n) { return n; }
                public static int Test() { var r = new Repro(); return r.Flash() + r.Flash(5); }
            }
            """, "Repro.Test()");
        Assert.Equal("6", result);
    }

    [Fact]
    public void ValidCode_NoErrors()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test() { return 42; }
            }
            """]);
        Assert.True(result.Success);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void MultipleFiles_CompileError()
    {
        var result = Checker.Check([
            "public class A { public int X; }",
            """
            public class B
            {
                public static int Test()
                {
                    var a = new A();
                    return a.Y;
                }
            }
            """
        ]);
        Assert.False(result.Success);
        Assert.Contains("error CS", result.Errors[0]);
    }

    // A parameter default is a constant, default / default(T), or new S() of a value type; anything else would run at every call (CS1736)
    [Theory]
    [InlineData("static int Read(int value = Next()) => value;")]
    [InlineData("static string Read(string value = Name()) => value;")]
    [InlineData("static int Read(int value = count) => value;")]
    [InlineData("static int Read(C value = new C()) => 0;")]
    [InlineData("static int Read(int[] value = new int[0]) => 0;")]
    [InlineData("static int Read(int value = (Next())) => value;")]
    [InlineData("static int Read(C value = (new C())) => 0;")]
    [InlineData("static int? Read(int? value = new int?(5)) => value;")]
    [InlineData("static string Read(string value = $\"{Name()}\") => value;")]
    [InlineData("static int? Read(int? value = (int?)5) => value;")]
    [InlineData("static int? Read(int? value = ((int?)(5))) => value;")]
    [InlineData("static float? Read(float? value = (float?)1.5f) => value;")]
    [InlineData("static float? Read(float? value = (int?)5) => value;")]
    [InlineData("static bool? Read(bool? value = (bool?)true) => value;")]
    [InlineData("static E? Read(E? value = (E?)E.A) => value;")]
    public void ParameterDefault_NotConstant_IsCS1736(string method)
    {
        var result = Checker.Check(["public enum E { A } public class C { } public class T { static int count; static int Next() => ++count; static string Name() => \"n\"; " + method + " }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1736:"));
    }

    // A parenthesized default is the same value as without the parentheses
    [Fact]
    public void ParameterDefault_Parenthesized_Runs()
    {
        var result = TestHelper.CompileAndRunVm("public struct S { public int X; } public static class T { static int Read(S value = (new S()), (int, int) pair = (default((int, int)))) => value.X + pair.Item1 + 1; public static int Test() => Read(); }", "T.Test()");
        Assert.Equal("1", result);
    }

    [Fact]
    public void RecordParameterDefault_NotConstant_IsCS1736()
    {
        var result = Checker.Check(["public class T { public static int Next() => 1; } public record R(int X = T.Next());"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1736:"));
    }

    [Theory]
    [InlineData("int value = 7")]
    [InlineData("int value = -1")]
    [InlineData("float value = 1")]
    [InlineData("E value = E.A")]
    [InlineData("string value = null")]
    [InlineData("string value = \"a\" + \"b\"")]
    [InlineData("int? value = null")]
    [InlineData("int? value = 5")]
    [InlineData("S value = default")]
    [InlineData("S value = default(S)")]
    [InlineData("S value = new S()")]
    [InlineData("C value = null")]
    [InlineData("S value = (default)")]
    [InlineData("S value = ((default(S)))")]
    [InlineData("S value = (new S())")]
    [InlineData("S value = (new())")]
    [InlineData("(int, int) value = (default((int, int)))")]
    [InlineData("int? value = new int?()")]
    [InlineData("S? value = new S?()")]
    [InlineData("int? value = (int)5")]
    [InlineData("int? value = (int?)null")]
    [InlineData("int? value = default(int?)")]
    public void ParameterDefault_Constant_IsAccepted(string parameter)
    {
        var result = Checker.Check(["public enum E { A } public struct S { public int X; } public class C { } public class T { static int Read(" + parameter + ") => 0; public static int Test() => Read(); }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Theory]
    [InlineData("public class T { public static int Test() { int x = \"oops\"; return x; } }", "CS0029")]
    [InlineData("public class T { public static int Test() { int x = 1.5f; return x; } }", "CS0266")]
    [InlineData("public class T { public static bool Test() => true + false; }", "CS0019")]
    [InlineData("public interface IRun { void Run(); } public class T : IRun { }", "CS0535")]
    [InlineData("public interface IValue { int Value { get; } } public class T : IValue { public int Value; }", "CS0535")]
    public void OrdinaryErrors_WithTinyCsExceptionIds_AreRejected(
        string source, string diagnosticId)
    {
        var result = Checker.Check([source]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            error => error.Contains($"error {diagnosticId}:"));
    }

    // A const can only have a simple numeric type, char, bool, string, an enum, or a reference type (whose value is null).
    // Nullable value types, structs and tuples cannot be const, as a local or as a field.
    [Theory]
    [InlineData("const int? n = null;")]
    [InlineData("const int? n = 1;")]
    [InlineData("const float? n = null;")]
    [InlineData("const bool? n = null;")]
    [InlineData("const E? n = null;")]
    [InlineData("const S? n = null;")]
    [InlineData("const S n = default;")]
    [InlineData("const (int, int) n = default;")]
    public void Const_OfTypeThatCannotBeConst_IsCS0283(string declaration)
    {
        foreach (var source in new[]
        {
            "public enum E { A } public struct S { public int X; } public class T { public static void Test() { " + declaration + " } }",
            "public enum E { A } public struct S { public int X; } public class T { " + declaration + " }",
        })
        {
            var result = Checker.Check([source]);
            Assert.False(result.Success);
            Assert.Contains(result.Errors, error => error.Contains("error CS0283:"));
        }
    }

    [Theory]
    [InlineData("const int n = 1;")]
    [InlineData("const float n = 1.5f;")]
    [InlineData("const bool n = true;")]
    [InlineData("const char n = 'a';")]
    [InlineData("const string n = null;")]
    [InlineData("const E n = E.A;")]
    [InlineData("const object n = null;")]
    [InlineData("const C n = null;")]
    public void Const_OfTypeThatCanBeConst_IsAccepted(string declaration)
    {
        foreach (var source in new[]
        {
            "public enum E { A } public class C { } public class T { public static void Test() { " + declaration + " } }",
            "public enum E { A } public class C { } public class T { " + declaration + " }",
        })
        {
            var result = Checker.Check([source]);
            Assert.True(result.Success, string.Join("\n", result.Errors));
        }
    }

    // A const needs a value, as a local or as a field, also when it is the later declarator of a list
    [Theory]
    [InlineData("const int N;")]
    [InlineData("const string N;")]
    [InlineData("const bool N;")]
    [InlineData("const E N;")]
    [InlineData("const int A = 1, B;")]
    public void Const_WithoutValue_IsCS0145(string declaration)
    {
        foreach (var source in new[]
        {
            "public enum E { A } public class T { public static void Test() { " + declaration + " } }",
            "public enum E { A } public class T { " + declaration + " }",
        })
        {
            var result = Checker.Check([source]);
            Assert.False(result.Success);
            Assert.Contains(result.Errors, error => error.Contains("error CS0145:"));
        }
    }

    [Theory]
    [InlineData("const var N = 7;")]
    [InlineData("const var N = \"ok\";")]
    [InlineData("const var N = (int)7;")]
    public void Const_Var_IsCS0822(string declaration)
    {
        var result = Checker.Check(["public class T { public static void Test() { " + declaration + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0822:"));
    }

    // An interpolated string is a constant only when every hole is a non-null string constant with no alignment or format
    [Theory]
    [InlineData("$\"\"")]
    [InlineData("$\"abc\"")]
    [InlineData("$\"{A}c\"")]
    [InlineData("$\"{A}{(A + \"b\")}{nameof(T)}\"")]
    [InlineData("$\"{$\"{A}\"}\"")]
    [InlineData("$\"{Y}\"")]
    public void Const_InterpolationOfStringConstants_IsAccepted(string value)
    {
        var result = Checker.Check(["public class T { const string A = \"a\"; const string Y = $\"{A}\"; const string X = " + value + "; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Theory]
    [InlineData("$\"{3}\"")]
    [InlineData("$\"{I}\"")]
    [InlineData("$\"{C}\"")]
    [InlineData("$\"{N}\"")]
    [InlineData("$\"{null}\"")]
    [InlineData("$\"{s}\"")]
    [InlineData("$\"{A}{s}\"")]
    [InlineData("$\"{A,3}\"")]
    [InlineData("$\"{A,0}\"")]
    [InlineData("$\"{A:x}\"")]
    [InlineData("$\"{$\"{I}\"}\"")]
    public void Const_InterpolationThatIsNotConstant_IsCS0133(string value)
    {
        var result = Checker.Check(["public class T { const string A = \"a\"; const string N = null; const char C = 'c'; const int I = 3; static string s = \"x\"; const string X = " + value + "; }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS0133:"));
    }

    // A : with nothing after it in a hole is CS8089 at the :, in every kind of interpolated string and also where the string would be a constant (the only error, as in C#)
    [Theory]
    [InlineData("const string X = $\"{A:}\";")]
    [InlineData("static string X = $\"{s:}\";")]
    [InlineData("static string X = $\"a{n,3:}b\";")]
    [InlineData("static string X = $\"{s:} {n:}\";")]
    [InlineData("static string X = $@\"{s:}\";")]
    [InlineData("static string X = $\"\"\"{s:}\"\"\";")]
    [InlineData("static string X = $$\"\"\"{{s:}}\"\"\";")]
    public void Interpolation_EmptyFormatSpecifier_IsCS8089(string declaration)
    {
        var source = "public class T { const string A = \"a\"; static string s = \"x\"; static int n = 3; " + declaration + " }";
        var expected = new List<string>();
        for (int at = source.IndexOf(":}", StringComparison.Ordinal); at >= 0; at = source.IndexOf(":}", at + 1, StringComparison.Ordinal))
            expected.Add("A.cs(1," + (at + 1) + "): error CS8089: Empty format specifier.");
        var result = Checker.Check([source], ["A.cs"]);
        Assert.Equal(expected, result.Errors);
    }

    // A format that ends in a whitespace or newline character is CS8088 at the :, whatever the type of the hole and in every kind of interpolated string (the only error, as in C#)
    [Theory]
    [InlineData("static string X = $\"[{s: }]\";")]
    [InlineData("static string X = $\"[{s:abc }]\";")]
    [InlineData("static string X = $\"[{s:\t}]\";")]
    [InlineData("static string X = $\"[{b: }]\";")]
    [InlineData("static string X = $\"[{p: }]\";")]
    [InlineData("static string X = $\"[{n: }]\";")]
    [InlineData("static string X = $\"[{n,3: }]\";")]
    [InlineData("static string X = $\"[{n:D }]\";")]
    [InlineData("static string X = $\"[{f:F2 }]\";")]
    [InlineData("static string X = $\"[{e:G }]\";")]
    [InlineData("static string X = $\"{s: } {n:D\t}\";")]
    [InlineData("const string X = $\"{A: }\";")]
    [InlineData("static string X = $@\"[{n: }]\";")]
    [InlineData("static string X = $@\"[{s:a\n}]\";")]
    [InlineData("static string X = $@\"[{s:a\r\n}]\";")]
    [InlineData("static string X = $@\"[{s:a\u0085}]\";")]
    [InlineData("static string X = $@\"[{s:a\u2028}]\";")]
    [InlineData("static string X = $@\"[{s:a\u2029}]\";")]
    [InlineData("static string X = $\"\"\"[{n: }]\"\"\";")]
    [InlineData("static string X = $\"\"\"\n  [{s:a\n}]\n  \"\"\";")]
    [InlineData("static string X = $$\"\"\"[{{s:a }}]\"\"\";")]
    [InlineData("static string X = $\"[{s:a\u000B}]\";")]
    [InlineData("static string X = $\"[{s:a\u000C}]\";")]
    [InlineData("static string X = $\"[{s:a\u001A}]\";")]
    [InlineData("static string X = $\"[{s:a\u00A0}]\";")]
    [InlineData("static string X = $\"[{s:a\u1680}]\";")]
    [InlineData("static string X = $\"[{s:a\u2000}]\";")]
    [InlineData("static string X = $\"[{s:a\u200A}]\";")]
    [InlineData("static string X = $\"[{s:a\u202F}]\";")]
    [InlineData("static string X = $\"[{s:a\u205F}]\";")]
    [InlineData("static string X = $\"[{s:a\u3000}]\";")]
    [InlineData("static string X = $\"[{s:a\uFEFF}]\";")]
    public void Interpolation_FormatSpecifierEndingInWhitespace_IsCS8088(string declaration)
    {
        var source = "public enum E { M } public class P { } public class T { const string A = \"a\"; static string s = \"x\"; static int n = 3; static float f = 1; static E e; static bool b; static P p = new P(); " + declaration + " }";
        var file = new Tcs.SourceFile(0, "A.cs", source, false);
        var expected = new List<string>();
        for (int at = source.IndexOf(':'); at >= 0; at = source.IndexOf(':', at + 1))
            expected.Add("A.cs(" + file.LineOf(at) + "," + file.ColumnOf(at) + "): error CS8088: A format specifier may not contain trailing whitespace.");
        var result = Checker.Check([source], ["A.cs"]);
        Assert.Equal(expected, result.Errors);
    }

    // Whitespace before the end of a format, and a character that is not whitespace in C# (U+200B, U+001F), are not trailing whitespace
    [Theory]
    [InlineData("$\"[{s: a}]\"")]
    [InlineData("$\"[{s:a y}]\"")]
    [InlineData("$\"[{s:abc}]\"")]
    [InlineData("$\"[{s:a\u200B}]\"")]
    [InlineData("$\"[{s:a\u001F}]\"")]
    [InlineData("$\"[{n:D3}]\"")]
    [InlineData("$\"[{n,3:D3}]\"")]
    [InlineData("$@\"[{s:a\ny}]\"")]
    [InlineData("$\"\"\"[{s: a}]\"\"\"")]
    public void Interpolation_FormatSpecifierNotEndingInWhitespace_IsAccepted(string value)
    {
        var result = Checker.Check(["public class T { static string s = \"x\"; static int n = 3; static string X = " + value + "; }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Fact]
    public void NestedTypeError_IsNotHiddenByOuterEnumConversion()
    {
        var result = Checker.Check(["""
            using System;

            public enum State { Idle }
            public class T
            {
                public static int Test()
                {
                    int value = ((Func<State>)(() =>
                    {
                        int invalid = "oops";
                        return State.Idle;
                    }))();
                    return value;
                }
            }
            """]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            error => error.Contains("error CS0029:"));
    }

    [Fact]
    public void EnumInteger_NonEqualityOperator_IsRejected()
    {
        var result = Checker.Check(["""
            public enum State { Idle }
            public class T
            {
                public static bool Test() => State.Idle < 1;
            }
            """]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            error => error.Contains("error CS0019:"));
    }

    [Theory]
    [InlineData("public enum E { A = 65 } public class T { public static E Test() { E value = 'A'; return value; } }")]
    [InlineData("public enum E { A = 65 } public class T { public static char Test() { char value = E.A; return value; } }")]
    public void EnumCharConversion_IsRejected(string source)
    {
        var result = Checker.Check([source]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            error => error.Contains("error CS0266:"));
    }

    // sbyte, short and ushort share one kind in tcs, and the implicit conversions to and from them still follow C#
    [Theory]
    [InlineData("ushort", "uint")]
    [InlineData("char", "ushort")]
    [InlineData("byte", "ushort")]
    [InlineData("byte", "short")]
    public void SmallIntegerImplicitConversion_IsAccepted(string from, string to)
    {
        var result = Checker.Check(["public class T { public static " + to + " Test(" + from + " value) { " + to + " converted = value; return converted; } }"]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    [Theory]
    [InlineData("byte", "sbyte")]
    [InlineData("char", "short")]
    [InlineData("char", "sbyte")]
    public void SmallIntegerImplicitConversion_IsCS0266(string from, string to)
    {
        var result = Checker.Check(["public class T { public static " + to + " Test(" + from + " value) { " + to + " converted = value; return converted; } }"]);
        Assert.Contains("error CS0266: Cannot implicitly convert type '" + from + "' to '" + to + "'", Assert.Single(result.Errors));
    }

    [Fact]
    public void DataStruct_NoDiagnostic()
    {
        // Data structs with only fields are inside the subset
        var result = Checker.Check(["""
            public struct Vec2
            {
                public int X;
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            w => w.Contains("StructDeclaration"));
    }

    // record struct is supported. Static members stay outside the subset,
    // as with struct
    [Fact]
    public void RecordStruct_IsClean_IndexerReportsWarning()
    {
        var clean = Checker.Check(["""
            public readonly record struct Vec2(int X, int Y);
            """]);
        Assert.DoesNotContain(clean.Warnings,
            w => w.Contains("RecordStruct") || w.Contains("StructMember"));

        var withIndexer = Checker.Check(["""
            public record struct Vec2(int X, int Y)
            {
                public int this[int i] { get { return X; } }
            }
            """]);
        AssertUnsupportedError(withIndexer, "StructMember");
    }

    [Fact]
    public void UnsupportedThrowStatement_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static void Test()
                {
                    throw new System.Exception();
                }
            }
            """]);

        AssertUnsupportedError(result, "ThrowStatement");
    }

    [Fact]
    public void UnsupportedTryStatement_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test()
                {
                    try
                    {
                        return 1;
                    }
                    catch
                    {
                        return 2;
                    }
                }
            }
            """]);

        AssertUnsupportedError(result, "TryStatement");
    }

    [Fact]
    public void UnsupportedNestedSyntaxes_ReportWarnings()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test()
                {
                    try
                    {
                        throw new System.Exception();
                    }
                    catch
                    {
                        return 2;
                    }
                }
            }
            """]);

        AssertUnsupportedError(result, "TryStatement");
        AssertUnsupportedError(result, "ThrowStatement");
    }

    [Fact]
    public void UnsupportedUsingStatement_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class Disposable : System.IDisposable
            {
                public void Dispose() {}
            }

            public class T
            {
                public static void Test()
                {
                    using (var d = new Disposable())
                    {
                    }
                }
            }
            """]);

        AssertUnsupportedError(result, "UsingStatement");
    }

    [Fact]
    public void UnsupportedUsingDeclaration_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class Disposable : System.IDisposable
            {
                public void Dispose() {}
            }

            public class T
            {
                public static void Test()
                {
                    using var d = new Disposable();
                }
            }
            """]);

        AssertUnsupportedError(result, "UsingDeclaration");
    }

    [Fact]
    public void UnsupportedLocalFunction_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test()
                {
                    int Local() => 1;
                    return Local();
                }
            }
            """]);

        AssertUnsupportedError(result, "LocalFunctionStatement");
    }

    [Fact]
    public void UnsupportedPattern_ReportsWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static bool Test(int[] values)
                {
                    return values is [1, 2];
                }
            }
            """]);

        AssertUnsupportedError(result, "ListPattern");
    }

    [Fact]
    public void PartialTypesAndLock_AreErrors()
    {
        var result = Checker.Check(["""
            public partial class PartialClass
            {
                public static int First() => 1;
            }
            public partial class PartialClass
            {
                public static int Second() => 2;
            }

            public partial record PartialRecord;
            public partial interface IPartial { }

            public class Locker
            {
                public static int Test()
                {
                    lock (new object())
                    {
                        return 1;
                    }
                }
            }
            """]);

        Assert.False(result.Success);
        Assert.Equal(5, result.Errors.Count);
        Assert.Equal(4, result.Errors.Count(
            error => error.Contains("PartialTypeDeclaration")));
        Assert.Single(result.Errors,
            error => error.Contains("LockStatement"));
    }

    // nameof is a C# constant expression (identifier name), and both backends fold it into a string (T250)
    [Fact]
    public void NameOfExpressions_AreConstantStrings()
    {
        const string source = """
            public class NameDemo
            {
                public static string Simple(int value) => nameof(value);
                public static string MemberName() => nameof(System.Math.E);
                public static string TypeName() => nameof(System.DateTime);
            }
            """;
        var result = Checker.Check([source], ["nameof.cs"]);

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        Assert.Equal("value|E|DateTime", TestHelper.CompileAndRunVm(source,
            "NameDemo.Simple(1) + \"|\" + NameDemo.MemberName() + \"|\" + NameDemo.TypeName()"));
    }
    [Fact]
    public void UserMethodNamedNameof_IsNotNameOfExpression()
    {
        const string source = """
            public class NameDemo
            {
                public static string nameof(string value) => value;
                public static string Run() => nameof("ok");
            }
            """;
        var result = Checker.Check([source]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            warning => warning.Contains(TinyCsDiagnosticIds.UnsupportedSyntax));
        Assert.Equal("ok", TestHelper.CompileAndRunVm(source, "NameDemo.Run()"));
    }

    [Fact]
    public void UnsupportedBclApi_ReportsError()
    {
        var result = Checker.Check(["""
            using System.IO;

            public class T
            {
                public static string Test()
                {
                    return File.ReadAllText("save.dat");
                }
            }
            """]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors,
            e => e.Contains(TinyCsDiagnosticIds.UnsupportedApi)
                && e.Contains("System.IO.File.ReadAllText"));
    }

    [Fact]
    public void FullyQualifiedSupportedApi_HasNoUnsupportedApiWarning()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static int Test()
                {
                    return System.Math.Min(3, 7);
                }
            }
            """]);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings,
            warning => warning.Contains(TinyCsDiagnosticIds.UnsupportedApi));
    }

    [Fact]
    public void FullyQualifiedUnsupportedApi_ReportsSingleMemberError()
    {
        var result = Checker.Check(["""
            public class T
            {
                public static string Test()
                {
                    return System.IO.File.ReadAllText("save.dat");
                }
            }
            """]);

        Assert.False(result.Success);
        var error = Assert.Single(result.Errors,
            value => value.Contains(TinyCsDiagnosticIds.UnsupportedApi));
        Assert.Contains("System.IO.File.ReadAllText", error);
    }

    [Fact]
    public void UnsupportedCoreLibraryMembers_ReportErrors()
    {
        var result = Checker.Check(["""
            using System;
            using System.Collections.Generic;
            using System.Linq;

            public class T
            {
                public static float Test()
                {
                    var values = new List<int> { 1 };
                    values.Reverse();
                    var one = values.Single();
                    var capacity = values.Capacity;
                    var empty = string.Empty;
                    return (float)(Math.Cbrt(one) + Math.E + capacity + empty.Length);
                }
            }
            """]);

        var apiErrors = result.Errors
            .Where(e => e.Contains(TinyCsDiagnosticIds.UnsupportedApi))
            .ToArray();

        Assert.False(result.Success);
        Assert.Equal(7, apiErrors.Length);
        Assert.Contains(apiErrors, w => w.Contains("List<T>.Reverse"));
        Assert.Contains(apiErrors,
            w => w.Contains("System.Linq.Enumerable.Single"));
        Assert.Contains(apiErrors, w => w.Contains("System.Math.Cbrt"));
        Assert.Contains(apiErrors, w => w.Contains("List<T>.Capacity"));
        Assert.Contains(apiErrors, w => w.Contains("string.Empty"));
        Assert.Contains(apiErrors, w => w.Contains("System.Math.E"));
    }

    [Fact]
    public void UnsupportedCollectionNulls_ReportWarning()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;

            public class T
            {
                public static void Test()
                {
                    var list = new List<string> { null };
                    list.Add(default);
                    list[0] = null;

                    var dict = new Dictionary<string, string>
                    {
                        { "a", null }
                    };
                    dict["b"] = default;
                }
            }
            """]);

        var collectionNulls = result.Warnings
            .Where(w => w.Contains("unsupported collection null"))
            .ToArray();

        Assert.True(result.Success);
        Assert.Equal(2, collectionNulls.Length);
        Assert.All(collectionNulls, w => Assert.Contains("Dictionary<K,V>", w));
    }

    // #20: `new T[n]` whose element default can be null is TCS1003 (il-spec §11). Null elements
    // in initializers and `a[i] = null` are TCS1003 too. Value-type elements (struct / enum / char / bool) are filled with default,
    // so they are out of scope. `default(int)` is non-null even when converted to int? / object
    public const string ArrayNullSource = """
        using System.Collections.Generic;
        public class Foo { public int V; }
        public struct S { public int X; }
        public enum E { A = 3 }
        public class Pool<T> { public T[] Items = new T[2]; }
        public class Box<T> where T : struct { public T[] Make(int n) => new T[n]; }
        public class Bag<T>
        {
            public T[] Make(T x) => new T[] { x, default, x };
            public void Clear(T[] a) { a[0] = default; }
            public void Push(List<T> l) { l.Add(default); }
        }
        public class Demo
        {
            public static void Run()
            {
                var strings = new string[3];
                var foos = new Foo[2];
                var maybe = new int?[2];
                var jagged = new int[2][];
                var withNull = new string[] { "a", null };
                var implicitNull = new[] { "a", (string)null };
                strings[0] = null;

                var ints = new int[3];
                var structs = new S[2];
                var enums = new E[2];
                var chars = new char[2];
                var flags = new bool[2];
                var fine = new string[] { "a", "b" };
                fine[0] = "c";
                var inner = new int[][] { new int[2], new int[3] };
                var liftedZero = new int?[] { default(int) };
                var boxedZero = new object[] { default(int) };
                var list = new List<string>();
            }
        }
        """;

    [Fact]
    public void SizedArraysWithNilDefault_ReportCollectionNullWarning()
    {
        var result = Checker.Check([ArrayNullSource]);

        var collectionNulls = result.Warnings
            .Where(w => w.Contains("TCS1003"))
            .ToArray();

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => !w.Contains("TCS1003"));
        Assert.Equal(11, collectionNulls.Length);
        Assert.All(collectionNulls, w => Assert.Contains("null elements", w));
        Assert.Contains(collectionNulls, w => w.Contains("string[] created by size"));
        Assert.Contains(collectionNulls, w => w.Contains("Foo[] created by size"));
        Assert.Contains(collectionNulls, w => w.Contains("int?[] created by size"));
        Assert.Contains(collectionNulls, w => w.Contains("int[][] created by size"));
        Assert.Equal(3, collectionNulls.Count(
            w => w.Contains("string[] cannot store null elements")));
        Assert.Equal(2, collectionNulls.Count(
            w => w.Contains("T[] created by size")));
        Assert.Equal(2, collectionNulls.Count(
            w => w.Contains("T[] cannot store null elements")));
        Assert.DoesNotContain(collectionNulls, w => w.Contains("List<T>"));
    }

    // A modifier written twice on one declaration is CS1004, on types, methods, fields, properties and accessors
    [Theory]
    [InlineData("public class Program { public static static void Main() { } }")]
    [InlineData("public public class Extra { }")]
    [InlineData("public class Program { static readonly readonly int Value = 7; }")]
    [InlineData("public class Program { public static int Property { get; private private set; } = 7; }")]
    [InlineData("public class Program { private const const int N = 1; }")]
    [InlineData("public readonly readonly struct S { }")]
    public void Modifier_WrittenTwice_IsCS1004(string source)
    {
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1004:"));
    }

    // An argument list, a parameter list and a deconstruction take no trailing comma: an element must follow every comma.
    // The missing element is reported as C# reports it: an argument or a deconstruction target is an invalid expression term (CS1525), a method parameter is a missing type (CS1031), and a lambda parameter, whose type is optional, is a missing name (CS1001)
    [Theory]
    [InlineData("System.Console.WriteLine(7,);", "CS1525")]
    [InlineData("int r = Read(7,);", "CS1525")]
    [InlineData("System.Func<int, int> f = x => x; int r = f(7,);", "CS1525")]
    [InlineData("var c = new C(7,);", "CS1525")]
    [InlineData("int a, b; (a, b,) = (3, 4);", "CS1525")]
    [InlineData("(int a, int b,) = (3, 4);", "CS1525")]
    [InlineData("int a, b, c; (a, (b, c,)) = (3, (4, 5));", "CS1525")]
    [InlineData("System.Func<int, int> f = (int x,) => x;", "CS1001")]
    [InlineData("System.Func<int, int> f = (x,) => x;", "CS1001")]
    [InlineData("System.Func<int, int, int> f = (x, , y) => x;", "CS1001")]
    public void TrailingComma_InStatement_IsError(string statement, string code)
    {
        var result = Checker.Check(["public class C { public C(int v) { } } public static class T { static int Read(int x) => x; public static void Test() { " + statement + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error " + code + ":"));
    }

    [Theory]
    [InlineData("public static class T { static int Read(int x,) => x; }")]
    [InlineData("public class T { public T(int x,) { } }")]
    [InlineData("public interface I { int M(int x,); }")]
    public void TrailingComma_InParameters_IsCS1031(string source)
    {
        var result = Checker.Check([source]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1031:"));
    }

    // C# reads `var (a, b,)` as a call of `var` and reports the missing argument (CS1525).
    // tcs reads every `var (` as a deconstruction, so the missing element is a missing name
    [Fact]
    public void TrailingComma_InVarDeconstruction_IsCS1001()
    {
        var result = Checker.Check(["public static class T { public static void Test() { var (a, b,) = (3, 4); } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1001:"));
    }

    // The braces of one element of a collection initializer hold the arguments of one Add call, so they take no trailing comma either.
    // The comma after the braced element belongs to the initializer and stays valid
    [Theory]
    [InlineData("var d = new Dictionary<int, int> { { 1, 2, } };")]
    [InlineData("var d = new Dictionary<int, int> { { 1, 2, }, };")]
    [InlineData("var d = new Dictionary<int, int> { { 1, 2 }, { 3, 4, } };")]
    [InlineData("var d = new Dictionary<int, int> { { 1, , 2 } };")]
    public void TrailingComma_InElementInitializer_IsCS1525(string statement)
    {
        var result = Checker.Check(["using System.Collections.Generic; public static class T { public static void Test() { " + statement + " } }"]);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("error CS1525: Invalid expression term"));
    }

    // Initializers, enum members, switch expression arms and property patterns take a trailing comma; empty lists take none
    [Fact]
    public void TrailingComma_WhereCSharpAllowsIt_Runs()
    {
        var result = TestHelper.CompileAndRunVmMain("""
            using System.Collections.Generic;
            public enum E { A, B, }
            public class P { public int X; public int Y; }
            public static class T
            {
                public static int Zero() => 0;
                public static int Sum(int[] xs) { int s = 0; foreach (var x in xs) s += x; return s; }
            }
            """, """
            var a = new[] { 1, 2, };
            var p = new P { X = 3, Y = 4, };
            var l = new List<int> { 5, 6, };
            var d = new Dictionary<int, int> { { 7, 8 }, };
            var g = new Dictionary<int, int> { { 13, 14 }, { 15, 16 } };
            var e = new Dictionary<int, int> { [9] = 10, };
            int s = a[0] switch { 1 => 11, _ => 0, };
            bool m = p is { X: 3, Y: 4, };
            System.Func<int> f = () => 12;
            System.Console.WriteLine(T.Sum(a) + "," + p.Y + "," + l[1] + "," + d[7] + "," + e[9] + "," + s + "," + m + "," + E.B + "," + f() + "," + T.Zero() + "," + g[15]);
            """);
        Assert.Equal("3,4,6,8,10,11,True,B,12,0,16", result);
    }
}
