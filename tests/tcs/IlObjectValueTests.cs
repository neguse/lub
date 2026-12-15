using Tcs;
namespace TinyCs.Tests;

public class IlObjectValueTests
{
    [Fact]
    public void InterfaceContractsAndImplementedTypesAreExported()
    {
        var program = IlExport.Export(["""
            public interface Target { int Read(); }
            public class Body : Target { public int Read() => 7; }
            """]);
        Assert.Empty(program.Diagnostics);
        var iface = program.Classes.Single(c => c.IsInterface);
        Assert.Equal("Target", program.Labels.Name(iface.Id));
        Assert.True(iface.Methods.Single().IsAbstract);
        Assert.Contains("Target", program.Classes.Single(c => program.Labels.Name(c.Id) == "Body").Interfaces.Select(i => program.Labels.Name(i)));
    }

    [Fact]
    public void ReferenceCastKeepsDestinationType()
    {
        var program = IlExport.Export(["""
            public class Read { public static string Value(object value) => (string)value; }
            """]);
        var cast = Assert.IsType<IlRefCast>(Assert.IsType<IlReturn>(
            program.Classes.Single().Methods.Single().Body!.Stats.Single()).Value);
        Assert.Equal("string", IlType.Text(cast.TargetType, program.Labels));
        // Casts to arrays are TCS1001 UnverifiableCast (the backends accept the same language)
        var array = IlExport.Export(["""
            public class Read { public static float[] Values(object value) => (float[])value; }
            """]);
        Assert.Contains(array.Diagnostics, d => d.Contains("UnverifiableCast(float[])"));
    }
}
