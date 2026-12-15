using Tcs;
namespace TinyCs.Tests;

public class IlForeignTests
{
    // Foreign function names passed to the C backend are the lowercase path
    // including the namespace
    [Fact]
    public void NamespacedReferenceStubs_ExportNamespaceQualifiedForeignNames()
    {
        var program = IlExport.Export(["""
            using Lub;
            public class Game { public static void Main() { App.Quit(); Gfx.Clear(1); } }
            """], referenceSources: ["""
            namespace Lub
            {
                public static class App { public static void Quit() { } }
                public static class Gfx { public static void Clear(int c) { } }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Equal(["lub.app.quit", "lub.gfx.clear"],
            program.ForeignMethods.Select(m => program.Labels.Full(m.Id)).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void ReferenceStubsSupplyTypesAndCallsWithoutCompilingStubBodies()
    {
        var program = IlExport.Export(["""
            public class Game {
                public static void Main() {
                    Engine.Poll(out string topic);
                    Engine.Send(new Options { Version = 2 });
                }
            }
            """], referenceSources: ["""
            public class Options { public int? Version; }
            public static class Engine {
                public static void Send(Options options) { throw new System.Exception(); }
                public static void Poll(out string topic) { throw new System.Exception(); }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.DoesNotContain(program.Classes, c => program.Labels.Name(c.Id) == "Engine");
        Assert.True(program.Classes.Single(c => program.Labels.Name(c.Id) == "Options").IsExternal);
        Assert.Equal(2, program.ForeignMethods.Count);
        Assert.True(program.ForeignMethods.Single(m => program.Labels.Full(m.Id) == "engine.poll").Parameters[0].IsOut);
        var local = Assert.IsType<IlLocal>(program.Classes.Single(c => program.Labels.Name(c.Id) == "Game").Methods[0].Body!.Stats[0]);
        Assert.Equal("string", IlType.Text(local.Type!, program.Labels));
    }

    [Fact]
    public void ReferenceStubInstanceMethodsExportWithReceiver()
    {
        var program = IlExport.Export(["""
            public class Game {
                public static int F() { Blob b = Host.Load(); return b.Get(0); }
            }
            """], referenceSources: ["""
            public class Blob { public int Length; public int Get(int index) { return 0; } }
            public static class Host { public static Blob Load() { return null!; } }
            """]);
        Assert.Empty(program.Diagnostics);
        var labels = program.Labels;
        var get = program.ForeignMethods.Single(m => m.Receiver != null && labels.Name(m.Receiver) == "Blob");
        Assert.EndsWith(".get", labels.Full(get.Id));
        Assert.Equal("int", IlType.Text(get.ReturnType, labels));
        Assert.Null(program.ForeignMethods.Single(m => labels.Full(m.Id).EndsWith(".load")).Receiver);
    }

    // Receiver is the name the C backend looks up in the class table, so even for types inside a namespace
    // it matches the IL name of the external class (the namespace-qualified name)
    [Fact]
    public void NamespacedReferenceStubInstanceMethods_ReceiverMatchesExternalClass()
    {
        var program = IlExport.Export(["""
            using Lub;
            public class Game {
                public static int F() { Blob b = Host.Load(); return b.Get(0); }
            }
            """], referenceSources: ["""
            namespace Lub
            {
                public class Blob { public int Get(int index) { return 0; } }
                public static class Host { public static Blob Load() { return null!; } }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var get = program.ForeignMethods.Single(m => program.Labels.Full(m.Id) == "lub.blob.get");
        Assert.Equal("Lub.Blob", program.Labels.Name(get.Receiver!));
        Assert.True(program.Classes.Single(c => program.Labels.Name(c.Id) == "Lub.Blob").IsExternal);
    }
}
