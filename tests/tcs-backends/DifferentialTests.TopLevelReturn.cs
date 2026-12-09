namespace TinyCs.Backends.Tests;

// Top-level statements that return a value make an entry point that returns int (C# §7.1)
public class TopLevelReturnDifferentialTests
{
    [CFact]
    public void TopLevelStatementsThatReturnAValue_Run()
    {
        // The .NET run of the tests compiles a library, which cannot have top-level statements: the expected output is here
        var output = Backends.AssertBackendParity(["""
            using System;
            int n = 7;
            Console.WriteLine(n);
            if (n > 8) return 1;
            return 0;
            """], "TopLevel");
        Assert.Equal("7", output);
    }
}
