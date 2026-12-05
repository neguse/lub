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
