using Tcs;

namespace TinyCs.Tests;

// The hashes of the syntax of a file (SyntaxFile): the signature of each declaration and each body hash the kinds and the texts of their tokens,
// so an edit of trivia changes none of them, and an edit of a token changes the hash of the signature or the body it is in and nothing else.
public class SyntaxHashTests
{
    // Forms whose tokens are not one token each: interpolated strings (verbatim, raw, nested, with alignment and format), the operators the parser
    // joins from adjacent tokens, generics, attributes, accessors, initializers, a constructor initializer, top-level statements
    private const string Forms = """"
        using System;
        using System.Collections.Generic;
        using L = System.Collections.Generic.List<int>;
        Console.WriteLine($"top {1 + 2,3:D2}");
        namespace N.M
        {
            [Flags] public enum E { A = 1, B = A << 1, C = 1 >> 0 }
            public record struct P(int X, int Y = 3);
            public sealed class Box<T> where T : class
            {
                public const int K = 10 >> 1;
                public static int S = K * 2, U;
                public int Q { get; private set; } = 4;
                public int R => Q + $"{Q}".Length;
                private List<List<int>> _xs = new List<List<int>>();
                public Box(int q) : this(q, 1) { }
                public Box(int q, int r) { Q = q; }
                public static Box<T> operator +(Box<T> a, Box<T> b) => a;
                public string F(int? x, int[] ys, Box<T>? other)
                {
                    int a = x ?? 0;
                    a >>= 1;
                    var s = $"[{a,-4:X2}] {ys?[0]} {other?.Q} {(a > 1 ? "y" : "n")} {$"in{a}"}";
                    var v = @$"""{a}""";
                    var r = $$"""
                        {{{a}}} and {{a}}
                        """;
                    switch (a) { case > 2 and < 9: return s; default: break; }
                    return a is int b && b >> 2 > 0 ? s + v + r : $"{a:D}";
                }
            }
        }
        """";

    // Forms the parser reads into nodes and the tables after it refuse: each is kept with its parts
    private const string RefusedForms = """
        global using System.Text;
        using L = System.Collections.Generic.List<int>;
        public ref struct S { public int X; }
        public delegate int D<T>(T x) where T : class;
        public class F { ~F() { } static F() { } }
        public static class R
        {
            public static System.Collections.Generic.IEnumerable<int> Items(int n)
            {
                try { n++; } catch (System.Exception e) when (e != null) { n--; } catch { } finally { n = 0; }
                lock (Gate) { n++; }
                using (var r = Open()) { n++; }
                using var q = Open();
                await using (Open()) { }
                await foreach (var (a, b) in Pairs) { }
                fixed (int* p = &n, z = null) { *p = 1; }
                unsafe { n--; }
                checked { n++; }
                unchecked { n--; }
                static int Twice<T>(int x) where T : class => x * 2;
                await Twice<string>(n);
            done:
                if (n > 0) goto done;
                switch (n) { case 1: goto case 2; case 2: goto default; default: break; }
                yield return n;
                yield break;
                throw;
            }
            static ref int Ref(scoped ref int x) => ref x;
            public event System.Action<int> Changed = x => { }, Other;
            public event System.Action Done { add { Gate = value; } remove { } }
            public int this[int i, string s] { get => i; set { Gate = value; } }
            public string this[string key] => key;
            event System.Action<int> INotify.Changed { add { } remove { } }
            int A.INotify<int>.this[int i] => i;
            T IMake.Make<T>() where T : class => null;
            int I<string>.P { get; }
            public static int Values(int[] xs, System.Collections.Generic.List<int> ys, int n)
            {
                var a = xs[^1] + ^n + xs[1..^2].Length + (0..).Start + (..n).End + (..).End;
                var b = typeof(int).Name + sizeof(int) + *&n + new { X = 1, ys.Count }.X + base.F();
                int[] c = [1, ..ys];
                System.Func<int, int> d = delegate (int x) { return x; };
                System.Action e = delegate { };
                var f = n > 0 ? n : throw new System.Exception("negative");
                var g = from y in ys join z in ys on y equals z into zs let w = y * 2 where w > 1 orderby w descending, y select w into v group v by v % 2;
                ref int h = ref xs[0];
                h = ref xs[1];
                var i = stackalloc int[3] { 1, 2, 3 };
                var j = stackalloc[] { 1 };
                if (a is (1, Sum: var s) or [1, .., var last] || (a, b) is (_, _)) return s + last;
                ref int k = ref xs[0];
                ref readonly int l = ref xs[1];
                scoped ref int m = ref k;
                S::List<S::Queue<int>> o = null;
                return Use(b: 1, a: S::X.Y);
            }
        }
        """;

    // The source files the corpus parses: tcs itself, the library it ships, the API and the sample programs
    private static List<string> Corpus()
    {
        var files = new List<string>();
        foreach (var dir in new[] { "src/tcs", "src/tcs-system", "cs-lib", "tests/tcs/samples", "samples" })
        {
            foreach (var f in Directory.GetFiles(Path.Combine(TestRepo.Root, dir), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                if (f.Contains("/obj/") || f.Contains("/bin/") || f.Contains("/out/")) continue;
                files.Add(f);
            }
        }
        return files;
    }

    private static SyntaxFile Parse(string text) => Parser.Parse(new SourceFile("a.cs", text, SourceRole.User));

    // Every hash of a file: the signature of each declaration, each of its bodies, the top-level statements, and the whole signature
    private static List<string> Hashes(SyntaxFile f)
    {
        var r = new List<string>();
        foreach (var d in f.Decls)
        {
            r.Add(SyntaxNodes.Name(d) + " " + f.SigHash(d).Key());
            foreach (var b in f.Bodies(d)) r.Add("  body " + f.BodyHash(b).Key());
        }
        r.Add("statements " + f.StatementsHash().Key());
        r.Add("signature " + f.SignatureHash().Key());
        return r;
    }

    // The tokens trivia can go before: not inside the text of an interpolated string, and not between two tokens the parser joins when they touch
    private static bool TriviaFitsBefore(TokenList t, int i)
    {
        var k = t.Kind[i];
        if (k == TokenKind.InterpText || k == TokenKind.InterpEnd || k == TokenKind.InterpHoleOpen) return false;
        if (i == 0 || t.SpaceBefore(i) || t.Kind[i - 1] != TokenKind.Punct) return true;
        if (t.Text[i - 1] == ">" && t.Kind[i] == TokenKind.Punct && (t.Text[i] == ">" || t.Text[i] == ">=")) return false;
        if (t.Text[i - 1] == "?" && t.Kind[i] == TokenKind.Punct && t.Text[i] == "[") return false;
        return true;
    }

    // The text with trivia inserted before the tokens at the given indices (each byte position once)
    private static string Insert(SyntaxFile f, string trivia, Func<int, bool> at)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(f.Source.Text);
        var t = f.Tokens;
        var o = new List<byte>();
        var add = System.Text.Encoding.UTF8.GetBytes(trivia);
        int p = 0;
        int last = -1;
        for (int i = 0; i < t.Count; i++)
        {
            if (!at(i) || !TriviaFitsBefore(t, i) || t.Start[i] == last) continue;
            for (; p < t.Start[i]; p++) o.Add(bytes[p]);
            o.AddRange(add);
            last = t.Start[i];
        }
        for (; p < bytes.Length; p++) o.Add(bytes[p]);
        return System.Text.Encoding.UTF8.GetString(o.ToArray());
    }

    private static List<string> Codes(SyntaxFile f)
    {
        var r = new List<string>();
        foreach (var d in f.Diagnostics) r.Add(d.Code);
        return r;
    }

    // The parser reads every form the tables after it refuse into a node within the tokens of its parent, and reports none of them: it reports only malformed text
    [Fact]
    public void TheParser_ReadsEveryFormTheTablesRefuse_AndReportsNothing()
    {
        var forms = Parse(RefusedForms);
        Assert.Equal(new List<string>(), Codes(forms));
        Assert.Equal("", SyntaxVerifier.Violation(forms.Root));
    }

    [Fact]
    public void TriviaEdit_KeepsEverySyntaxHash()
    {
        var texts = new List<string> { Forms, RefusedForms };
        foreach (var path in Corpus()) texts.Add(File.ReadAllText(path));
        int decls = 0;
        foreach (var text in texts)
        {
            var original = Parse(text);
            Assert.Equal("", SyntaxVerifier.Violation(original.Root));
            var hashes = Hashes(original);
            decls += original.Decls.Count;
            // Trivia before every token at once, of each kind: a space, a comment, a newline
            foreach (var trivia in new[] { " ", " /* t */ ", "\n" })
            {
                var edited = Parse(Insert(original, trivia, i => true));
                Assert.Equal(original.Tokens.Count, edited.Tokens.Count);
                Assert.Equal(Codes(original), Codes(edited));
                Assert.Equal(hashes, Hashes(edited));
            }
        }
        Assert.True(decls > 1000, "the corpus has " + decls + " declarations");
        // Trivia before each token alone, in the forms
        var forms = Parse(Forms);
        var formHashes = Hashes(forms);
        for (int i = 0; i < forms.Tokens.Count; i++)
        {
            if (!TriviaFitsBefore(forms.Tokens, i)) continue;
            int at = i;
            Assert.Equal(formHashes, Hashes(Parse(Insert(forms, " /**/\n", j => j == at))));
        }
    }

    // An edit of a token in a body changes the hash of that body only; an edit in a signature changes that declaration's signature and the file's
    [Fact]
    public void TokenEdit_ChangesOnlyTheHashItIsIn()
    {
        var before = Hashes(Parse(Forms));
        var inBody = Hashes(Parse(Forms.Replace("Q = q;", "Q = q + 1;")));
        Assert.Equal(new List<string> { "  body" }, Differences(before, inBody));
        var inSignature = Hashes(Parse(Forms.Replace("public Box(int q, int r)", "public Box(int q, long r)")));
        Assert.Equal(new List<string> { "CtorSyntax", "signature" }, Differences(before, inSignature));
        // `>>` and `> >` are two token sequences that differ only in the space between them
        var shift = Hashes(Parse(Forms.Replace("b >> 2 > 0", "b > > 2 > 0")));
        Assert.Equal(new List<string> { "  body" }, Differences(before, shift));
    }

    // The kinds of the hashes that differ, by position
    private static List<string> Differences(List<string> a, List<string> b)
    {
        Assert.Equal(a.Count, b.Count);
        var r = new List<string>();
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) r.Add(a[i].Substring(0, a[i].LastIndexOf(' ')));
        }
        return r;
    }
}
