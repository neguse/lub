using Tcs;
namespace TinyCs.Tests;

/// <summary>closure conversion (Compiler/ClosureConversion.cs): 関数値は持ち上げた関数になり、IL の closure はそれを指して、捕捉する cell を渡す。
/// 捕捉される local は cell で、宣言が cell を作り、読み書きは cell を通る。</summary>
public class ClosureConversionTests
{
    private static IlBlock Body(string members, string method) => Body(members, method, out _);

    // The body of P.method, and the labels of its export, by which the text of the IL writes the entities it names
    private static IlBlock Body(string members, string method, out Labels labels)
    {
        var program = IlExport.Export(["using System; using System.Collections.Generic; public class P { " + members + " }"]);
        Assert.Empty(program.Diagnostics);
        labels = program.Labels;
        return program.Classes.Single(c => program.Labels.Name(c.Id) == "P").Methods.Single(m => program.Labels.ShortName(m.Id) == method).Body!;
    }

    private static List<IlMakeClosure> Closures(object node)
    {
        var found = new List<IlMakeClosure>();
        if (node is IlMakeClosure closure) found.Add(closure);
        foreach (var child in IlNodes.Children(node)) found.AddRange(Closures(child));
        return found;
    }

    // A local a function value uses is a cell: its declaration makes the cell, the function value captures the cells in the order it first uses them,
    // and its body reads them through the cells
    [Fact]
    public void ACapturedLocal_IsACellThatTheFunctionValueCaptures()
    {
        var body = Body("public static int F() { int a = 1; int b = 2; int c = 3; Func<int> f = () => b + a; return f() + c; }", "F", out var labels);
        var cells = body.Stats.OfType<IlCellLocal>().Select(s => s.Name).ToList();
        Assert.Equal(["a", "b"], cells);
        Assert.Single(body.Stats.OfType<IlLocal>(), s => s.Name == "c");
        var closure = Closures(body).Single();
        Assert.Equal(["b", "a"], closure.Cells);
        Assert.Equal(closure.Cells, closure.Fn.Captures);
        Assert.Equal("{ IlReturn(IlBin(AddNum, IlCellVar(\"b\"), IlCellVar(\"a\"))) }", IlNodes.Dump(closure.Fn.Body, labels));
    }

    // A captured parameter is copied into a cell where the function starts, and every later use goes through the cell
    [Fact]
    public void ACapturedParameter_IsCopiedIntoACellWhereTheFunctionStarts()
    {
        var body = Body("public static Func<int> F(int by) { by = by + 1; return () => by; }", "F", out var labels);
        Assert.Equal("IlCellLocal(\"by\", IlVar(\"by\"), \"int\")", IlNodes.Dump(body.Stats[0], labels));
        Assert.Equal("IlAssign(IlCellVar(\"by\"), IlBin(AddNum, IlCellVar(\"by\"), IlLit(Int, 1)))", IlNodes.Dump(body.Stats[1], labels));
    }

    // `this` read inside a function value is read from a cell the body makes where it starts; the body itself reads its parameter
    [Fact]
    public void ThisInAFunctionValue_IsReadFromACellTheBodyMakes()
    {
        var body = Body("int n; public Func<int> F() { n = 1; return () => n; }", "F", out var labels);
        Assert.Equal("IlCellLocal(\"" + Names.ThisCell + "\", IlVar(\"" + Names.This + "\"), \"P\")", IlNodes.Dump(body.Stats[0], labels));
        Assert.Contains("IlVar(\"" + Names.This + "\")", IlNodes.Dump(body.Stats[1], labels));
        var closure = Closures(body).Single();
        Assert.Equal([Names.ThisCell], closure.Cells);
        Assert.Contains("IlField(IlCellVar(\"" + Names.ThisCell + "\"), \"n\")", IlNodes.Dump(closure.Fn.Body, labels));
    }

    // A function value inside another captures cells of the body around both: the outer one captures them too, and passes them on
    [Fact]
    public void ANestedFunctionValue_TakesTheCellsItCapturesFromTheOneAroundIt()
    {
        var body = Body("public static Func<int, Func<int>> F() { int k = 1; return a => () => a + k; }", "F", out var labels);
        var outer = Closures(body).First();
        Assert.Equal(["k"], outer.Cells);
        Assert.Equal(["a"], outer.Fn.Params);
        var inner = Closures(outer.Fn.Body).Single();
        Assert.Equal(["a", "k"], inner.Cells);
        Assert.StartsWith("{ IlCellLocal(\"a\", IlVar(\"a\"), \"int\")", IlNodes.Dump(outer.Fn.Body, labels));
    }

    // The function values the IL makes for a body (here the comparison of a sort of a uint enum) are numbered after those written in it
    [Fact]
    public void AFunctionValueTheIlMakes_IsNumberedAfterThoseWrittenInTheBody()
    {
        var body = Body("public enum E : uint { A, B } public static void F(List<E> l) { Func<int> f = () => 1; l.Sort(); f(); }", "F");
        Assert.Equal([0, 1], Closures(body).Select(c => c.Fn.Ordinal));
    }
}
