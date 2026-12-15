using Tcs;

namespace TinyCs.Tests;

// A type of IL names the entry of its declaration in the export, for a type of the program and of a --ref stub alike: no backend looks a type up by its display name
public class IlRefTypeTests
{
    private const string Stub = """
        namespace Eng
        {
            public class Tex { public int W; }
            public struct Vec { public float X; public float Y; }
            public enum Mode { Off, On }
            public interface ITool { int Use(int n); }
            public static class Gfx
            {
                public static Tex Load() => null;
                public static Vec Origin() => default;
            }
        }
        """;

    private const string Program = """
        using System;
        using Eng;
        namespace App
        {
            public interface IRun { void Run(); }
            public record Point(int X, int Y);
            public class Hammer : ITool, IRun
            {
                public int Use(int n) => n;
                public void Run() { }
            }
            public static class P
            {
                public static void Main()
                {
                    Tex tex = Gfx.Load();
                    Vec vec = Gfx.Origin();
                    Mode mode = Mode.On;
                    ITool tool = new Hammer();
                    Console.WriteLine(tex == null);
                    Console.WriteLine(vec.X + (int)mode + tool.Use(1));
                }
            }
        }
        """;

    private static ExportResult Exported()
    {
        var result = IlExport.Export([Program], referenceSources: [Stub]);
        // The only error is one the VM does not stop on, so the IL is made
        Assert.Equal(["(7,27): error TCS1001: unsupported syntax: RefInterfaceImplementation(Eng.ITool)"], result.Diagnostics);
        return result;
    }

    private static IlType LocalType(ExportResult result, string name)
    {
        var main = result.Classes.Single(c => result.Labels.Name(c.Id) == "App.P").Methods.Single(m => result.Labels.ShortName(m.Id) == "Main");
        return main.Body!.Stats.OfType<IlLocal>().Single(l => l.Name == name).Type!;
    }

    [Fact]
    public void ARefType_NamesItsEntry()
    {
        var result = Exported();

        var tex = LocalType(result, "tex");
        Assert.Equal(IlTypeKind.Class, tex.Kind);
        Assert.Contains(result.Classes, c => c.Id == tex.Def && c.IsExternal);

        var vec = LocalType(result, "vec");
        Assert.Equal(IlTypeKind.Struct, vec.Kind);
        Assert.Contains(result.Structs, s => s.Id == vec.Def);

        var mode = LocalType(result, "mode");
        Assert.Equal(IlTypeKind.Enum, mode.Kind);
        Assert.Contains(result.EnumTypes, e => e.Id == mode.Def);
    }

    [Fact]
    public void ARefInterface_IsAHostInterface()
    {
        var result = Exported();
        var tool = LocalType(result, "tool");

        Assert.Equal(IlTypeKind.HostInterface, tool.Kind);
        Assert.Equal("Eng.ITool", result.Labels.Name(tool.Def!));
    }

    // The interfaces of a class are those of the program by the name of their entry, and those of the host apart. A record has none of its own
    [Fact]
    public void TheInterfacesOfAClass_NameTheirEntries()
    {
        var result = Exported();

        var hammer = result.Classes.Single(c => result.Labels.Name(c.Id) == "App.Hammer");
        Assert.Equal(["App.IRun"], hammer.Interfaces.Select(i => result.Labels.Name(i)));
        Assert.Equal(["Eng.ITool"], hammer.HostInterfaces.Select(i => result.Labels.Name(i)));
        Assert.Contains(result.Classes, c => result.Labels.Name(c.Id) == "App.IRun" && c.IsInterface);

        var point = result.Classes.Single(c => result.Labels.Name(c.Id) == "App.Point");
        Assert.Empty(point.Interfaces);
        Assert.Empty(point.HostInterfaces);
    }

    // Only a class that implements an interface of the host has its methods built when nothing in the VM reaches them (the C module calls them).
    // A record implements none, so a method of it that nothing calls is not in the module
    [Fact]
    public void ARecord_IsNotBuiltAsAnImplementationOfTheHost()
    {
        static string Source(string member) => $$"""
            using System;
            public record Point(int X, int Y)
            {
                {{member}}
            }
            public static class P
            {
                public static void Main()
                {
                    var p = new Point(1, 2);
                    Console.WriteLine(p.X + p.Y);
                }
            }
            """;

        var without = TinyCs.Vm.SelfHostVm.Emit([Source("")], "P");
        var with = TinyCs.Vm.SelfHostVm.Emit([Source("public int Unused() => X * 1000 + Y * 77;")], "P");

        Assert.Equal(without.Length, with.Length);
    }
}
