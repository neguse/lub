namespace TinyCs.Backends.Tests;

/// <summary>
/// What the code of a tcs VM function can name (docs/tcs/vm-design.md §7.1, §9.3): an operand holds the number of an import among the function's imports
/// of its kind, so a function names as many entries of one kind as that operand holds, however many of other kinds it names. A module the loader cannot
/// link is refused with what is wrong: which table, which identity, and whether an entry is missing or out of range.
/// </summary>
public class VmOperandRangeTests
{
    [Fact]
    public void AFunctionNamingMoreThan65536StringConstants_Runs()
    {
        if (!Backends.VmEnabled) return;
        var items = string.Join(", ", Enumerable.Range(0, 70000).Select(i => $"\"s{i}\""));
        var source = "using System;\npublic static class Game\n{\n    static string[] L = { " + items + " };\n"
            + "    public static void Main() { Console.WriteLine(L[69999] + \" \" + L.Length + \" \" + L[0]); }\n}\n";
        Assert.Equal("s69999 70000 s0", Backends.RunVm([source], "Game"));
    }

    private const string Program = """
        using System;
        public sealed class Box { public int N; }
        public static class Game
        {
            static int Twice(int x) => x * 2;
            public static void Main() { var b = new Box(); b.N = Twice(21); Console.WriteLine(b.N); }
        }
        """;

    private static void PutKey(byte[] module, int at, ulong key)
    {
        for (int i = 0; i < 8; i++) module[at + i] = (byte)(key >> (8 * i));
    }

    [Fact]
    public void AnImportOfAnIdentityTheModuleDoesNotHave_IsRefusedWithItsTableAndIdentity()
    {
        if (!Backends.VmEnabled) return;
        var module = Backends.EmitVm([Program], "Game");
        Assert.Equal((0, "42", ""), Backends.RunVmModule(module, []));
        var field = new TcsbLayout(module).Named("Game.Main()").Imports.First(i => i.Kind == 3);
        var other = field.Key ^ 0x55;
        PutKey(module, field.At, other);
        var (code, _, stderr) = Backends.RunVmModule(module, []);
        Assert.Equal(1, code);
        Assert.Contains($"names the field of identity {other:x16}, which the module does not have", stderr);
    }

    [Fact]
    public void TwoEntriesOfOneIdentity_AreRefusedWithTheirTableAndIdentity()
    {
        if (!Backends.VmEnabled) return;
        var module = Backends.EmitVm([Program], "Game");
        var functions = new TcsbLayout(module).Functions;
        PutKey(module, functions[1].KeyAt, functions[0].Key);
        var (code, _, stderr) = Backends.RunVmModule(module, []);
        Assert.Equal(1, code);
        Assert.Contains($"two entries of the function table have the identity {functions[0].Key:x16}", stderr);
    }

    [Fact]
    public void AnOperandPastTheImportsOfItsKind_IsRefusedAsOutOfRange()
    {
        if (!Backends.VmEnabled) return;
        var module = Backends.EmitVm([Program], "Game");
        var main = new TcsbLayout(module).Named("Game.Main()");
        int functions = main.Imports.Count(i => i.Kind == 0);
        // The call of Twice: its c (bits 40..55) is the number of a function import
        int call = Enumerable.Range(0, main.CodeCount).First(k => module[main.CodeAt + 8 * k] == (byte)TcsVm.Op.CALL);
        module[main.CodeAt + 8 * call + 5] = 0x77;
        module[main.CodeAt + 8 * call + 6] = 0x77;
        var (code, _, stderr) = Backends.RunVmModule(module, []);
        Assert.Equal(1, code);
        Assert.Contains($"Game.Main(): instruction {call} (CALL) names function import 30583, but the function has {functions}", stderr);
    }
}
