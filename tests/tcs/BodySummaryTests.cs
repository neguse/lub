using Tcs;

namespace TinyCs.Tests;

// What a bound body says of itself without its tree (BoundBody.Summary: the generic entities and the type parameters it uses, whether it names the entry
// and calls GC.Collect), and the hash of its tree (BoundBody.Bound), which covers the declarations it names (Signatures)
public class BodySummaryTests
{
    private const string Program = """
        using System;
        using System.Collections.Generic;
        public interface IName { string Name { get; } }
        public class Box<T> { public T Value; public Box(T v) { Value = v; } public static Box<T> Of(T v) => new Box<T>(v); }
        public class Tag : IName { public string Name => "t"; }
        public static class P
        {
            public static T Zero<T>() => default!;
            public static T Made<T>() where T : new() => new T();
            public static string Text<T>(T x) => x.ToString() ?? "";
            public static string Named<T>(T x) where T : IName => x.Name;
            public static bool Same<T>(T a, T b) where T : class => a == b;
            public static bool Test<T>(T x) => x is string;
            public static int Plain(int a) => a + 1;
            public static int UsesBox() { var b = Box<int>.Of(3); return b.Value + Zero<int>(); }
            public static void Entry() { Main(); }
            public static void Main() { }
        }
        """;

    private static Compilation Bound(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session.Declarations!;
    }

    private static BoundBody Body(Compilation c, string name) => c.Bodies.Body(c.Types.Single(t => t.Name == "P").Members.Single(m => m.Name == name))!;

    private static List<Type> Kinds(BoundBody body) => body.Summary()!.Uses.Select(u => u.GetType()).Distinct().ToList();

    [Theory]
    [InlineData("Zero", typeof(DefaultUse))]
    [InlineData("Made", typeof(NewUse))]
    [InlineData("Text", typeof(TextUse))]
    [InlineData("Named", typeof(ConstrainedCallUse))]
    [InlineData("Same", typeof(EqualityUse))]
    [InlineData("Test", typeof(PatternUse))]
    public void AnOperationThatDependsOnTheTypeArgument_IsAUse(string method, Type kind)
    {
        Assert.Contains(kind, Kinds(Body(Bound(Program), method)));
    }

    [Fact]
    public void AMemberOfAGenericType_AndAGenericMethod_AreUsesWithTheirTypeArguments()
    {
        var summary = Body(Bound(Program), "UsesBox").Summary()!;
        var entities = summary.Uses.OfType<EntityUse>().ToList();
        // A static member named on the closed type, and a generic method with its type arguments
        Assert.Contains(entities, u => u.Member.Name == "Of" && u.On == null && u.OwnerArgs!.Single() == TypeSym.IntType && u.MethodArgs == null);
        Assert.Contains(entities, u => u.Member.Name == "Zero" && u.OwnerArgs == null && u.MethodArgs!.Single() == TypeSym.IntType);
        // A field read on a value is of the closed type of the value, which is a use of its own
        Assert.Contains(summary.Uses.OfType<TypeUse>(), u => u.Type.Name == "Box" && u.Type.Args!.Single() == TypeSym.IntType);
        Assert.DoesNotContain(entities, u => u.Member.Name == "Value");
        // Each use is at the statement it is in
        Assert.All(summary.Uses, u => Assert.True(u.Pos >= 0));
    }

    [Fact]
    public void ABodyThatNamesNothingGeneric_HasNoUse()
    {
        var summary = Body(Bound(Program), "Plain").Summary()!;
        Assert.Empty(summary.Uses);
        Assert.Empty(summary.EntryReferences);
        Assert.False(summary.Collects);
    }

    [Fact]
    public void ABodyThatCallsMainOrGcCollect_SaysSo()
    {
        Assert.Single(Body(Bound(Program), "Entry").Summary()!.EntryReferences);
        var collects = Body(Bound("using System;\npublic static class P { public static void Main() { GC.Collect(); } }"), "Main").Summary()!;
        Assert.True(collects.Collects);
        Assert.Empty(collects.EntryReferences);
    }

    [Fact]
    public void TheUsesHash_IsTheSameForTheSameUses_AndDiffersForOthers()
    {
        var c = Bound(Program);
        var again = Bound(Program.Replace("public static int Plain(int a) => a + 1;", "public static int Plain(int a) => a + 2;"));
        Assert.Equal(Body(c, "UsesBox").Summary()!.UsesHash, Body(again, "UsesBox").Summary()!.UsesHash);
        var other = Bound(Program.Replace("Box<int>.Of(3)", "Box<int>.Of(3) ?? Box<int>.Of(4)"));
        Assert.NotEqual(Body(c, "UsesBox").Summary()!.UsesHash, Body(other, "UsesBox").Summary()!.UsesHash);
    }

    [Fact]
    public void TheHashOfABody_CoversTheDeclarationsItNames_AndNoOther()
    {
        var c = Bound(Program);
        // An unrelated declaration is added: the body names nothing of it
        var added = Bound(Program.Replace("public static class P", "public class Other { public int X; }\npublic static class P"));
        Assert.Equal(Body(c, "UsesBox").Bound(), Body(added, "UsesBox").Bound());
        // The field the body reads becomes readonly: the tree is the same, the declaration it names is not
        var changed = Bound(Program.Replace("public T Value;", "public readonly T Value;"));
        Assert.NotEqual(Body(c, "UsesBox").Bound(), Body(changed, "UsesBox").Bound());
    }

    // tcs itself, bound
    private static Compilation BoundTcs()
    {
        var inputs = new TcsInputs();
        inputs.ReferenceFile(Path.Combine(TestRepo.Root, "src/tcs/Api/TcsFiles.cs"));
        inputs.ReferenceFile(Path.Combine(TestRepo.Root, "src/tcs/Cli/CliProcess.cs"));
        foreach (var dir in new[] { "Compiler", "CBackend", "VmBackend", "Api", "Cli" })
        {
            foreach (var f in Directory.GetFiles(Path.Combine(TestRepo.Root, "src/tcs", dir), "*.cs").Order(StringComparer.Ordinal))
            {
                if (f.EndsWith("TcsFiles.cs") || f.EndsWith("CliProcess.cs")) continue;
                inputs.SourceFile(f);
            }
        }
        var session = TcsCompile.IlSession(inputs);
        session.KeepDeclarations = true;
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics.Take(5)));
        return session.Declarations!;
    }

    // The hash of the tree and of the summary of each body, by the identity of the method it is the body of
    private static Dictionary<string, string> Hashes(Compilation c)
    {
        var r = new Dictionary<string, string>();
        foreach (var kv in c.Bodies.Of)
        {
            if (kv.Key.Id == null || kv.Value.Block == null) continue;
            r[kv.Key.Id.Hash.Key()] = kv.Value.Bound().Key() + " " + kv.Value.Summary()!.UsesHash.Key();
        }
        return r;
    }

    [Fact]
    public void EveryBodyOfTcs_HasTheSameHashAndSummary_WhenItIsBoundAgain()
    {
        var first = Hashes(BoundTcs());
        var second = Hashes(BoundTcs());
        Assert.True(first.Count > 1000, "bodies: " + first.Count);
        Assert.Equal(first.Count, second.Count);
        foreach (var kv in first) Assert.Equal(kv.Value, second[kv.Key]);
    }
}
