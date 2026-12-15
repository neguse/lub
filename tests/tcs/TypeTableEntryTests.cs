using Tcs;
using TcsC;
using TypeTable = TcsC.TypeTable;

namespace TinyCs.Tests;

// The entry of a class or a struct in the type table (the name, the hash of the layout, the flags) is made in one place, which the C and the VM backends both call
public class TypeTableEntryTests
{
    private const string Stub = """
        namespace Eng
        {
            public class Tex { public int W; }
        }
        """;

    private const string Program = """
        using System;
        public class Plain { public int A; }
        public record Rec(int X);
        public record struct RecS(int X);
        public struct Val { public int X; }
        public class Live { public void OnReload() { } }
        public class Fixed { public static void OnReload() { } }
        public static class P
        {
            public static void Main()
            {
                Eng.Tex tex = null;
                Console.WriteLine(new Plain().A + new Rec(1).X + new RecS(2).X + new Val().X + (tex == null ? 1 : 0));
                new Live().OnReload();
                Fixed.OnReload();
            }
        }
        """;

    private static readonly ExportResult Exported = IlExport.Export([Program], referenceSources: [Stub]);

    private static int ClassFlags(string name)
    {
        var fail = new CFail();
        var entry = TypeTable.ClassEntry(Exported.Classes.Single(c => Exported.Labels.Name(c.Id) == name), Exported.Labels, fail);
        Assert.Equal("", fail.Error);
        Assert.Equal(TypeTable.Class, entry.TKind);
        Assert.Equal(name, entry.Name);
        return entry.Flags;
    }

    private static int StructFlags(string name)
    {
        var fail = new CFail();
        var entry = TypeTable.StructEntry(Exported.Structs.Single(s => Exported.Labels.Name(s.Id) == name), Exported.Labels, fail);
        Assert.Equal("", fail.Error);
        Assert.Equal(TypeTable.Struct, entry.TKind);
        Assert.Equal(name, entry.Name);
        return entry.Flags;
    }

    [Fact]
    public void ARecord_HasTheRecordFlag_ClassAndStructAlike()
    {
        Assert.Equal(0, ClassFlags("Plain"));
        Assert.Equal(TypeTable.FlagRecord, ClassFlags("Rec"));
        Assert.Equal(0, StructFlags("Val"));
        Assert.Equal(TypeTable.FlagRecord, StructFlags("RecS"));
    }

    [Fact]
    public void AnInstanceOnReload_HasItsFlag()
    {
        Assert.Equal(TypeTable.FlagHasOnReload, ClassFlags("Live"));
        Assert.Equal(0, ClassFlags("Fixed"));
    }

    [Fact]
    public void ADataClassOfTheHost_HasTheHostValueFlag()
    {
        Assert.Equal(TypeTable.FlagHostValue, ClassFlags("Eng.Tex"));
    }

    [Fact]
    public void TheHashOfTheLayout_IsTheOneOfTheExport()
    {
        var plain = Exported.Classes.Single(c => Exported.Labels.Name(c.Id) == "Plain");
        var fail = new CFail();

        Assert.Equal(TypeTable.ParseLayoutHash(plain.LayoutHash, fail), TypeTable.ClassEntry(plain, Exported.Labels, fail).LayoutHash);
        Assert.NotEqual(0, TypeTable.ClassEntry(plain, Exported.Labels, fail).LayoutHash);
    }
}
