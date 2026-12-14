namespace TinyCs.Tests;

// Handling of identifiers:
// - Names that are not C# reserved words (end, local, nil, repeat, etc.) can be used for members, types, and locals
// - Verbatim identifiers (@float, etc.) behave with their C# meaning
// - self, and types with the same name as runtime globals, are TCS1001
public class IdentifierTests
{
    // tcs VM and C names are built from C# identifiers, so names that match reserved words of other languages get no special treatment
    [Fact]
    public void MembersAndTypesNamedLikeOtherLanguageKeywords_HaveNoDiagnostic()
    {
        var result = Checker.Check(["""
            public record Span(int until);
            public enum Token { nil, then }
            public class local
            {
                public int function;
                public int repeat { get; set; }
                public int end() => function + repeat;
                public int @elseif() => 1;
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void MembersAndTypesNamedLikeOtherLanguageKeywords_Run()
    {
        var output = TestHelper.CompileAndRunVmTopLevel("""
            var value = new local();
            value.function = 3;
            value.repeat = 4;
            var span = new Span(5);
            var token = Token.then;
            var total = value.end() + value.elseif() + span.until + (int)token + value.end_;

            public record Span(int until);
            public enum Token { nil, then }
            public class local
            {
                public int end_ = 100;
                public int function;
                public int repeat { get; set; }
                public int end() => function + repeat;
                public int @elseif() => 1;
            }
            """, "total");

        Assert.Equal("114", output);
    }

    private static void AssertNoDiagnostic(CheckResult result)
    {
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void LocalNamedLikeOtherLanguageKeyword_HasNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Runner
            {
                public int Run()
                {
                    var repeat = 3;
                    return repeat;
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void ParameterNamedLikeOtherLanguageKeyword_HasNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Timer
            {
                public int Wait(int then) => then;
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void ForEachVariableNamedLikeOtherLanguageKeyword_HasNoDiagnostic()
    {
        var result = Checker.Check(["""
            using System.Collections.Generic;

            public class Walker
            {
                public int Sum(List<int> values)
                {
                    var total = 0;
                    foreach (var elseif in values) total += elseif;
                    return total;
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void PatternDesignationNamedLikeOtherLanguageKeyword_HasNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Matcher
            {
                public int Read(int? value)
                {
                    if (value is int function) return function;
                    return 0;
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void VerbatimParameter_HasNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Turn
            {
                public int Wait(int @end) => @end;
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void IdentifiersContainingKeywords_HaveNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Game
            {
                public int endFrame;

                public int Render(int index)
                {
                    var localTotal = this.endFrame + index;
                    return localTotal;
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void VerbatimIdentifiers_HaveNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class Calc
            {
                public int @float = 2;

                public int Add(int @out)
                {
                    var @value = @out + this.@float;
                    return @value;
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void VerbatimIdentifiers_RunWithCsharpSemantics()
    {
        var output = TestHelper.CompileAndRunVmTopLevel("""
            var calc = new Calc();
            var result = calc.Add(5);
            var direct = calc.@float;
            var total = result + direct;

            public class Calc
            {
                public int @float = 2;

                public int Add(int @out)
                {
                    var @value = @out + this.@float;
                    return @value;
                }
            }
            """, "total");

        Assert.Equal("9", output);
    }

    // After `@`, the first character may be a Unicode escape, as in a plain identifier
    [Fact]
    public void VerbatimIdentifiersStartingWithUnicodeEscape_HaveNoDiagnostic()
    {
        var result = Checker.Check(["""
            public class @\u0041
            {
                public static int @\u0046(int @\u0062) => @\u0062;

                public static int Run()
                {
                    int @\u0061 = 7;
                    int @\U00000063 = 1;
                    int @\u0069nt = 2;
                    return @\u0061 + c + @int + F(3);
                }
            }
            """]);

        AssertNoDiagnostic(result);
    }

    [Fact]
    public void VerbatimIdentifiersStartingWithUnicodeEscape_NameTheUnescapedIdentifier()
    {
        var output = TestHelper.CompileAndRunVmTopLevel("""
            int @\u0061 = 1;
            int b = 2;
            int @\U00000063 = 3;
            int @\u0069nt = 4;
            int @d\u0065 = 5;
            int \u0066 = 6;
            var total = a + @\u0062 + c + @int + de + f + A.F(@\u0061);

            public class @\u0041
            {
                public static int @\u0046(int @\u0078) => x * 100;
            }
            """, "total");

        Assert.Equal("121", output);
    }

    // nameof is not a reserved word: a member named nameof is found by ordinary name lookup
    [Fact]
    public void MembersNamedNameof_AreReadAndWrittenByOrdinaryLookup()
    {
        var output = TestHelper.CompileAndRunVm("""
            public class StaticField
            {
                static int nameof = 7;
                public static int Read() => nameof;
                public static int Add(int v) { nameof += v; return nameof; }
            }

            public class InstanceProperty
            {
                int nameof => 8;
                public int Read() => nameof;
            }

            public class Outer
            {
                static int nameof = 4;
                public class Inner { public int Read() => nameof; }
            }
            """, "StaticField.Read() + \"|\" + StaticField.Add(5) + \"|\" + new InstanceProperty().Read() + \"|\" + new Outer.Inner().Read()");

        Assert.Equal("7|12|8|4", output);
    }

    // nameof(x) is an ordinary call when the invoked name nameof finds a local or an invocable member (a method, or a field or property of delegate type)
    [Fact]
    public void NameofCall_WithInvocableNameofInScope_IsAnOrdinaryCall()
    {
        var output = TestHelper.CompileAndRunVm("""
            using System;
            using static Shared;

            public static class Shared
            {
                public static Func<int, string> nameof = v => "u" + v;
            }

            public class DelegateField
            {
                static Func<int> nameof = () => 9;
                public static int Call() => nameof();
            }

            public class InstanceDelegateField
            {
                Func<int, string> nameof = v => "f" + v;
                public string Call(int x) => nameof(x);
            }

            public class UsingStaticField
            {
                public static string Call(int x) => nameof(x);
            }

            public class Local
            {
                public static string Call(int x)
                {
                    Func<int, string> nameof = v => "l" + v;
                    return nameof(x);
                }
            }
            """, "DelegateField.Call() + \"|\" + new InstanceDelegateField().Call(3) + \"|\" + UsingStaticField.Call(3) + \"|\" + Local.Call(3)");

        Assert.Equal("9|f3|u3|l3", output);
    }

    // A member named nameof that cannot be invoked leaves nameof(x) the nameof operator
    [Fact]
    public void NameofCall_WithOnlyNonInvocableMembersNamedNameof_IsTheOperator()
    {
        var output = TestHelper.CompileAndRunVm("""
            using static Counter;

            public static class Counter
            {
                public static int nameof = 4;
            }

            public class StaticField
            {
                static int nameof = 7;
                public static string Name(int x) => nameof(x) + nameof(nameof) + nameof;
            }

            public class InstanceField
            {
                int nameof = 7;
                public static string Name(int x) => nameof(x);
                public int Read() => nameof;
            }

            public class UsingStaticField
            {
                public static string Name(int x) => nameof(x) + nameof;
            }
            """, "StaticField.Name(1) + \"|\" + InstanceField.Name(1) + \"|\" + UsingStaticField.Name(1)");

        Assert.Equal("xnameof7|x|x4", output);
    }

    // Without a local or an invocable member named nameof, only a call with one plain argument is the nameof operator.
    // Anything else binds nameof as an ordinary name (the expected errors are those of .NET)
    [Theory]
    [InlineData("static string Run() => nameof;", "(1,45): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string Run() => nameof();", "(1,45): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string Run(int x) => nameof(x, x);", "(1,50): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string Run(int x) => nameof(ref x);", "(1,50): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string Run(int x) { int nameof = 1; return nameof(x); }", "(1,72): error CS0149: Method name expected")]
    [InlineData("static System.Func<int> nameof = () => 1; static int Run(int x) => nameof(x);", "(1,89): error CS1593: Delegate 'Func<int>' does not take 1 arguments")]
    public void NameofThatIsNotTheOperator_IsBoundAsAnOrdinaryName(string members, string error)
    {
        var result = Checker.Check(["public class Probe { " + members + " }"]);

        Assert.Equal([error], result.Errors);
    }

    // A verbatim @nameof is always an ordinary name, never the nameof operator (the expected errors are those of .NET)
    [Theory]
    [InlineData("static string Run(int x) => @nameof(x);", "(1,50): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string S = @nameof(Run); static void Run() { }", "(1,40): error CS0103: The name 'nameof' does not exist in the current context")]
    [InlineData("static string Run<T>(T x) => @nameof(x); static string Use() => Run(1);", "(1,51): error CS0103: The name 'nameof' does not exist in the current context")]
    public void VerbatimNameof_IsNotTheOperator(string members, string error)
    {
        var result = Checker.Check(["public class Probe { " + members + " }"]);

        Assert.Equal([error], result.Errors);
    }

    // @nameof calls a member named nameof or a local named nameof as nameof does
    [Fact]
    public void VerbatimNameof_CallsAMemberNamedNameof()
    {
        var output = TestHelper.CompileAndRunVm("""
            using System;

            public class WithMethod
            {
                static string nameof(int v) => "m" + v;
                public static string Call(int x) => @nameof(x) + nameof(x);
            }

            public class WithLocal
            {
                public static string Call(int x)
                {
                    Func<int, string> @nameof = v => "l" + v;
                    return @nameof(x);
                }
            }

            public class WithParameter
            {
                public static string Call(Func<int, string> @nameof, int x) => @nameof(x);
            }
            """, "WithMethod.Call(3) + \"|\" + WithLocal.Call(3) + \"|\" + WithParameter.Call(v => \"p\" + v, 3)");

        Assert.Equal("m3m3|l3|p3", output);
    }

    // The argument of nameof replaces ARG at (13,16)
    private const string NameofArgumentProbe = """
        using System.Collections.Generic;
        public class C
        {
            public int X;
            public C Next = null!;
            public int Get<T>() => 1;
        }
        public class Probe
        {
            static C Make() => new C();
            static int F<T>() => 1;
            string Run(object o, C c, string s, C[] arr) =>
                nameof(ARG);
        }
        """;

    // The argument of nameof has the form of a name: a simple name, or a member access whose receiver has that form or is this or a predefined type.
    // Otherwise it is CS8081 for the whole argument or CS8082 for a receiver, and a method group with type arguments is CS8084 (the expected errors are those of .NET)
    [Theory]
    [InlineData("new C().X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("Make().X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("((C)o).X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("(true ? c : c).X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("(c = new C()).X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("(c).X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("c!.X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("c.Next!.X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("arr[0].X", "CS8082: Sub-expression cannot be used in an argument to nameof.")]
    [InlineData("F<int>", "CS8084: Type parameters are not allowed on a method group as an argument to 'nameof'.")]
    [InlineData("Probe.F<int>", "CS8084: Type parameters are not allowed on a method group as an argument to 'nameof'.")]
    [InlineData("c.Get<int>", "CS8084: Type parameters are not allowed on a method group as an argument to 'nameof'.")]
    [InlineData("s!", "CS8081: Expression does not have a name.")]
    [InlineData("c.X!", "CS8081: Expression does not have a name.")]
    [InlineData("c?.X", "CS8081: Expression does not have a name.")]
    [InlineData("c?.Next.X", "CS8081: Expression does not have a name.")]
    [InlineData("(s)", "CS8081: Expression does not have a name.")]
    [InlineData("this", "CS8081: Expression does not have a name.")]
    [InlineData("arr[0]", "CS8081: Expression does not have a name.")]
    [InlineData("s + s", "CS8081: Expression does not have a name.")]
    [InlineData("default", "CS8081: Expression does not have a name.")]
    [InlineData("() => 1", "CS8081: Expression does not have a name.")]
    public void NameofArgument_WithoutTheFormOfAName_IsAnError(string argument, string error)
    {
        var result = Checker.Check([NameofArgumentProbe.Replace("ARG", argument)]);

        Assert.Equal(["(13,16): error " + error], result.Errors);
    }

    // An error in the argument itself is reported instead of the errors on its form, as .NET does
    [Theory]
    [InlineData("undefined + 1", "(13,16): error CS0103: The name 'undefined' does not exist in the current context")]
    [InlineData("(undefined)", "(13,17): error CS0103: The name 'undefined' does not exist in the current context")]
    [InlineData("undefined!", "(13,16): error CS0103: The name 'undefined' does not exist in the current context")]
    [InlineData("new Undefined().X", "(13,20): error CS0246: The type or namespace name 'Undefined' could not be found (are you missing a using directive or an assembly reference?)")]
    public void NameofArgument_WithAnErrorInside_ReportsThatError(string argument, string error)
    {
        var result = Checker.Check([NameofArgumentProbe.Replace("ARG", argument)]);

        Assert.Equal([error], result.Errors);
    }

    [Fact]
    public void NameofArgument_WithTheFormOfAName_IsTheLastName()
    {
        var output = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            public class C
            {
                public int X;
                public C Next = null!;
                public int Get<T>() => 1;
            }
            public class Probe
            {
                static int F<T>() => 1;
                public string Run(C c, string s) =>
                    nameof(c.X) + nameof(c.Next.X) + nameof(F) + nameof(c.Get) + nameof(s) + nameof(List<int>)
                    + nameof(this.Run) + nameof(int.MaxValue) + nameof(List<int>.Count) + nameof(Probe.F);
            }
            """, "new Probe().Run(new C(), \"\")");

        Assert.Equal("XXFGetsListRunMaxValueCountF", output);
    }

    // The argument of nameof replaces ARG at (8,16)
    private const string NameofExtensionProbe = """
        public class C
        {
            public int Get() => 1;
        }
        public class Probe
        {
            public string Run(C c) =>
                nameof(ARG);
        }
        public static class Ext
        {
            public static int Twice(this C c) => 2;
            public static int Get(this C c, int n) => n;
            public static int OnProbe(this Probe p) => 3;
            public static int OnAny<T>(this T value) => 4;
            public static int OnString(this string s) => 5;
        }
        """;

    // A name that the receiver finds only as an extension method names no member, so it is not an argument of nameof (the expected errors are those of .NET)
    [Theory]
    [InlineData("c.Twice")]
    [InlineData("this.OnProbe")]
    [InlineData("c.OnAny")]
    public void NameofArgument_ThatIsAnExtensionMethodGroup_IsAnError(string argument)
    {
        var result = Checker.Check([NameofExtensionProbe.Replace("ARG", argument)]);

        Assert.Equal(["(8,16): error CS8093: Extension method groups are not allowed as an argument to 'nameof'."], result.Errors);
    }

    // An extension method that does not accept the receiver is not found at all
    [Fact]
    public void NameofArgument_ThatIsAnExtensionMethodOfAnotherType_IsNotFound()
    {
        var result = Checker.Check([NameofExtensionProbe.Replace("ARG", "c.OnString")]);

        Assert.Equal(["(8,16): error CS1061: 'C' does not contain a definition for 'OnString'"], result.Errors);
    }

    // An extension method is a name as a method of its static class, and an instance member of the same name is found before the extension method
    [Fact]
    public void NameofArgument_ThatNamesAMethodBesideAnExtensionMethod_IsTheLastName()
    {
        var output = TestHelper.CompileAndRunVm(
            NameofExtensionProbe.Replace("nameof(ARG)", "nameof(Ext.Twice) + nameof(c.Get) + nameof(Ext.Get) + c.Twice()"),
            "new Probe().Run(new C())");

        Assert.Equal("TwiceGetGet2", output);
    }

    // `self` is a name like any other: IL names a method's receiver `<this>`, which no identifier spells
    [Fact]
    public void Self_IsAnOrdinaryName()
    {
        var output = TestHelper.CompileAndRunVm("""
            public class self { public int X = 1; }
            public class Counter
            {
                public int Value = 5;
                public int Get()
                {
                    var self = 1;
                    return Value + self;
                }
                public int Blend(int self) => self + Value;
            }
            public static class P
            {
                public static int Test() => new Counter().Get() + new Counter().Blend(10) + new self().X;
            }
            """, "P.Test()");

        Assert.Equal("22", output);
    }

    [Fact]
    public void ContinueLabel_DoesNotCollideWithUserVariable()
    {
        var output = TestHelper.CompileAndRunVmTopLevel("""
            var _continue_1 = 10;
            var sum = 0;
            for (var i = 0; i < 3; i++)
            {
                if (i == 1) continue;
                sum += i + _continue_1;
            }
            """, "sum");

        Assert.Equal("22", output);
    }

    [Fact]
    public void VerbatimTypeName_EmitsValueTextInPatterns()
    {
        var output = TestHelper.CompileAndRunVmTopLevel("""
            object s = new @float();
            var isFloat = s is @float f;
            var viaSwitch = s switch
            {
                @float => 1,
                _ => 0,
            };
            var total = (isFloat ? 1 : 0) + viaSwitch;

            public class @float { }
            """, "total");

        Assert.Equal("2", output);
    }

    // Types named like the runtime's types and the library's (TinySystem / List / Dict / Math / String / TcsQueue / TcsHashSet) are the program's own:
    // a type is named by its path, built-in operations by their row, and a generic type is looked up by its name and its type parameter count
    [Fact]
    public void TypesNamedLikeRuntimeTypes_AreTheProgramsOwn()
    {
        var output = TestHelper.CompileAndRunVm("""
            using System.Collections.Generic;
            public class List { public int N = 3; }
            namespace Game
            {
                public class Math { public static int Max(int a, int b) => a + b; }
                public class Dict { public int N = 4; }
                public struct String { public int X; }
                public class TinySystem { public int T = 5; }
            }
            public class TcsQueue { public int Q = 6; }
            public class TcsHashSet { public int H = 7; }
            public static class P
            {
                public static int Test()
                {
                    var l = new List<int> { 1, 2 };
                    return Game.Math.Max(1, 2) * 100 + System.Math.Max(1, 2) + l.Count + new List().N + new Game.Dict().N + new Game.String().X
                        + new Game.TinySystem().T + new TcsQueue().Q + new TcsHashSet().H;
                }
            }
            """, "P.Test()");

        Assert.Equal("329", output);
    }
}
