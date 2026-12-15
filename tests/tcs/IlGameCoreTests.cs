using Tcs;
namespace TinyCs.Tests;

public class IlGameCoreTests
{
    [Fact]
    public void IntegralLookingFloatLiteralsKeepTheirNumericType()
    {
        var program = IlExport.Export(["""
            public class Number {
                public static float Read() => 4294967295f;
            }
            """]);
        var value = Assert.IsType<IlLit>(Assert.IsType<IlReturn>(
            program.Classes.Single().Methods.Single().Body!.Stats.Single()).Value);
        Assert.Equal(IlLitKind.Float, value.Kind);
        Assert.Equal(4294967295f, value.F);
    }

    // An array initializer is a new array of its length and a store of each element; a List initializer a new List and an Add of each element
    [Fact]
    public void ArrayInitializersRetainFixedLengthStorageKind()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Store {
                public static float[] A() => new float[] { 1, 2 };
                public static List<float> L() => new List<float> { 1, 2 };
            }
            """]);
        var methods = program.Classes.Single().Methods;
        var array = IlNodes.Dump(methods[0].Body!, program.Labels);
        var list = IlNodes.Dump(methods[1].Body!, program.Labels);
        Assert.Contains("IlNewArray(\"float\", IlLit(Int, 2))", array);
        Assert.Contains("IlAssign(IlIndex(IlVar(\"<p0>\"), IlLit(Int, 1)), IlLit(Float, 2.0))", array);
        Assert.Contains("IlNewList(\"float\")", list);
        Assert.Equal(2, list.Split("ListAdd").Length - 1);
    }

    [Fact]
    public void OptionalArgumentsAreExportedForConstructorsAndMethods()
    {
        var program = IlExport.Export(["""
            public class Point {
                public Point(float x = 2) {}
                public static int Read(int value = 3) => value;
            }
            """]);
        var cls = program.Classes.Single();
        var x = Assert.IsType<IlLit>(cls.Ctors[0].ParameterDefaults[0]);
        Assert.Equal(IlLitKind.Float, x.Kind);
        Assert.Equal(2f, x.F);
        var value = Assert.IsType<IlLit>(cls.Methods[0].ParameterDefaults[0]);
        Assert.Equal(IlLitKind.Int, value.Kind);
        Assert.Equal(3, value.I);
    }
}
