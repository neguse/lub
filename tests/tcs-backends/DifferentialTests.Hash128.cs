namespace TinyCs.Backends.Tests;

// The compiler's 128-bit hash (src/tcs/Compiler/Hash.cs) is MurmurHash3 x86_128 and gives the same values on .NET, in tcs2c (C) and on the tcs VM.
// The expected keys come from the mmh3 package (MurmurHash3_x86_128 of the same byte streams; ints are 4 bytes little endian).
// The last line is SMHasher's verification of MurmurHash3_x86_128: the hashes of the keys {}, {0}, {0, 1}, ..., {0, ..., 254}, each with
// seed 256 - length, hashed with seed 0. Its first word is the published value b3ece62a.
public class Hash128DifferentialTests
{
    private const string Program = """
        using System;
        using Tcs;
        using TinySystem.Text;
        public class P
        {
            static void Print(string name, Hasher h) => Console.WriteLine(name + " " + h.Finish().Key());

            public static void Main()
            {
                Print("empty", new Hasher(0));

                var hello = new Hasher(0);
                hello.Bytes(new Utf8Bytes("hel"));
                hello.Finish();
                hello.Bytes(new Utf8Bytes("lo"));
                Print("hello", hello);

                var fox = new Hasher(1);
                fox.Bytes(new Utf8Bytes("The quick brown fox jumps over the lazy dog"));
                Print("fox", fox);

                var ints = new Hasher(-1);
                ints.Int(0);
                ints.Int(1);
                ints.Int(-1);
                ints.Int(305419896);
                Print("ints", ints);

                var mixed = new Hasher(8);
                mixed.Byte(255);
                mixed.Int(-559038737);
                mixed.Bytes(new Utf8Bytes("日本語"));
                mixed.Int(42);
                Print("mixed", mixed);

                var chain = new Hasher(0);
                chain.Hash(fox.Finish());
                chain.Byte('x');
                Print("chain", chain);

                var all = new Hasher(0);
                for (int length = 0; length < 256; length++)
                {
                    var key = new Hasher(256 - length);
                    for (int i = 0; i < length; i++) key.Byte(i);
                    all.Hash(key.Finish());
                }
                Print("verification", all);
            }
        }
        """;

    [CFact]
    public void Hash128_GivesTheSameValuesOnDotnetCAndTheVm()
    {
        var hash = File.ReadAllText(Path.Combine(Backends.ProjectRoot, "src", "tcs", "Compiler", "Hash.cs"));
        var output = Backends.AssertParity([hash, Program], "P");
        Assert.Equal("""
            empty 00000000000000000000000000000000
            hello 2b2444a0db91def79adb31b69adb31b6
            fox d5a4c21d340673eb2baeff5d9f7eae99
            ints d74a0296048e96fc39772b8e124086aa
            mixed 6618b29d0d98a77f0fb405f86dad75cd
            chain a6cac1bc285358070a3855227892c121
            verification b3ece62ad61a233ac3944f3879c0ca32
            """.ReplaceLineEndings("\n"), output);
    }
}
