namespace TinyCs.Tests;

public class TopLevelStatementTests
{
    [Fact]
    public void TopLevelStatement_ConsoleWriteLine()
    {
        var result = TestHelper.CompileAndRunVmProgram(["""
            using System;

            var answer = 40 + 2;
            Console.WriteLine(answer);
            """]);

        Assert.Equal("42", result);
    }

    [Fact]
    public void TopLevelStatement_CanUseClassDeclaredLater()
    {
        var result = TestHelper.CompileAndRunVmProgram(["""
            using System;

            var player = new Player("Rex");
            Console.WriteLine(player.Name);

            public class Player
            {
                public string Name;

                public Player(string name)
                {
                    Name = name;
                }
            }
            """]);

        Assert.Equal("Rex", result);
    }

    // The top-level statements are a body like any other: an instance only they name is made and has its members
    [Fact]
    public void TopLevelStatement_CanUseAGenericClassNoOtherCodeCloses()
    {
        var result = TestHelper.CompileAndRunVmProgram(["""
            using System;

            var box = new Box<int>(41);
            Console.WriteLine(box.Get() + 1);

            public class Box<T>
            {
                private T _value;

                public Box(T value)
                {
                    _value = value;
                }

                public T Get()
                {
                    return _value;
                }
            }
            """]);

        Assert.Equal("42", result);
    }

    [Fact]
    public void TopLevelStatement_CanUseClassFromAnotherFile()
    {
        var result = TestHelper.CompileAndRunVmProgram([
            """
            using System;

            var player = new Player("Mina");
            Console.WriteLine(player.Name);
            """,
            """
            public class Player
            {
                public string Name;

                public Player(string name)
                {
                    Name = name;
                }
            }
            """
        ]);

        Assert.Equal("Mina", result);
    }

    private const string CS8803 = "error CS8803: Top-level statements must precede namespace and type declarations.";

    [Theory]
    [InlineData("class X {}")]
    [InlineData("struct X {}")]
    [InlineData("interface X {}")]
    [InlineData("enum X { A }")]
    [InlineData("record X;")]
    [InlineData("[System.Obsolete] class X {}")]
    [InlineData("namespace N { class X {} }")]
    public void TopLevelStatement_AfterNamespaceOrTypeDeclaration_IsCS8803(string declaration)
    {
        var result = Checker.Check([declaration + "\nSystem.Console.WriteLine(1);"]);

        Assert.Equal(["(2,1): " + CS8803], result.Errors);
    }

    // A delegate declaration is refused, and the statement after it is still C#'s error
    [Fact]
    public void TopLevelStatement_AfterDelegateDeclaration_IsCS8803()
    {
        var result = Checker.Check(["delegate void X();\nSystem.Console.WriteLine(1);"]);

        Assert.Equal(["(1,1): error TCS1001: unsupported syntax: DelegateDeclaration", "(2,1): " + CS8803], result.Errors);
    }

    // C# reports only the first statement that follows a declaration, even when a later declaration is followed by more statements
    [Fact]
    public void TopLevelStatement_AfterDeclaration_IsReportedOncePerFile()
    {
        var result = Checker.Check(["""
            System.Console.WriteLine(0);
            class X {}
            System.Console.WriteLine(1);
            System.Console.WriteLine(2);
            class Y {}
            System.Console.WriteLine(3);
            """]);

        Assert.Equal(["(3,1): " + CS8803], result.Errors);
    }

    // The ';' that may end a namespace or type declaration belongs to the declaration and is not a statement
    [Fact]
    public void TopLevelStatement_BeforeDeclarationsEndingWithSemicolon_IsAccepted()
    {
        var result = Checker.Check(["""
            System.Console.WriteLine(1);
            namespace N { class X {} };
            namespace A { namespace B { class X {} }; }
            class Y {};
            enum E { A };
            """]);

        Assert.Empty(result.Errors);
    }

    [Fact]
    public void NamespaceEndingWithSemicolon_DoesNotBecomeTheEntry()
    {
        var result = TestHelper.CompileAndRunVmProgram(["""
            namespace N
            {
                public static class P
                {
                    public static void Main() { System.Console.WriteLine(1); }
                }
            };
            """]);

        Assert.Equal("1", result);
    }

    [Fact]
    public void NamespaceEndingWithSemicolon_DoesNotGiveItsFileTopLevelStatements()
    {
        var result = Checker.Check([
            """
            System.Console.WriteLine(1);
            """,
            """
            namespace N { class X {} };
            """
        ], ["a.cs", "b.cs"]);

        Assert.Empty(result.Errors);
    }

    // A token that cannot start a statement after a declaration is a syntax error, not a misplaced statement
    [Fact]
    public void StrayTokenAfterDeclaration_IsNotCS8803()
    {
        var result = Checker.Check(["class X {}\n}"]);

        Assert.False(result.Success);
        Assert.DoesNotContain(result.Errors, error => error.Contains("CS8803"));
    }

    // Top-level statements are the body of the one entry point, so C# reports every file that has them at its first statement (CS8802)
    [Fact]
    public void TopLevelStatementsInTwoFiles_AreCS8802InEachFile()
    {
        var result = Checker.Check([
            """
            System.Console.WriteLine(1);
            """,
            """
            // comment
            using System;

              Console.WriteLine(2);
            Console.WriteLine(3);
            """
        ], ["a.cs", "b.cs"]);

        Assert.Equal(
        [
            "a.cs(1,1): error CS8802: Only one compilation unit can have top-level statements.",
            "b.cs(4,3): error CS8802: Only one compilation unit can have top-level statements.",
        ], result.Errors);
    }

    // A file with only type declarations is not reported, and the locals of each file are not mixed up
    [Fact]
    public void TopLevelStatementsInTwoFiles_DoNotReportTypeOnlyFile()
    {
        var result = Checker.Check([
            """
            int n = 5;
            System.Console.WriteLine(n);
            """,
            """
            public class D { public static void M() { } }
            """,
            """
            int n = 7;
            System.Console.WriteLine(n);
            """
        ], ["a.cs", "d.cs", "g.cs"]);

        Assert.Equal(
        [
            "a.cs(1,1): error CS8802: Only one compilation unit can have top-level statements.",
            "g.cs(1,1): error CS8802: Only one compilation unit can have top-level statements.",
        ], result.Errors);
    }
}
