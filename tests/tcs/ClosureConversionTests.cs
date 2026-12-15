using Tcs;
namespace TinyCs.Tests;

/// <summary>closure conversion (Compiler/ClosureConversion.cs): 関数値は持ち上げた関数になり、IL の closure はそれを指して、捕捉する cell を渡す。
/// 捕捉される local は cell で、宣言が cell を作り、読み書きは cell を通る。</summary>
public class ClosureConversionTests
{
    private static IlBlock Body(string members, string method) => Body(members, method, out _);

    // The body of P.method, and its export, whose labels the text of the IL writes the entities it names by
    private static IlBlock Body(string members, string method, out ExportResult program)
    {
        var exported = IlExport.Export(["using System; using System.Collections.Generic; public class P { " + members + " }"]);
        Assert.Empty(exported.Diagnostics);
        program = exported;
        return exported.Classes.Single(c => exported.Labels.Name(c.Id) == "P").Methods.Single(m => exported.Labels.ShortName(m.Id) == method).Body!;
    }

    // The function a closure makes: a function of its own in the export
    private static IlLifted Fn(ExportResult program, IlMakeClosure closure) => program.Lambdas.Single(f => f.Id == closure.Fn);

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
        var body = Body("public static int F() { int a = 1; int b = 2; int c = 3; Func<int> f = () => b + a; return f() + c; }", "F", out var program);
        var cells = body.Stats.OfType<IlCellLocal>().Select(s => s.Name).ToList();
        Assert.Equal(["a", "b"], cells);
        Assert.Single(body.Stats.OfType<IlLocal>(), s => s.Name == "c");
        var closure = Closures(body).Single();
        Assert.Equal(["b", "a"], closure.Cells);
        Assert.Equal(closure.Cells, Fn(program, closure).Captures.Select(c => c.Name));
        // The function knows what is in each cell it captures
        Assert.All(Fn(program, closure).Captures, c => Assert.Equal(IlType.Int, c.Type));
        Assert.Equal("{ IlReturn(IlBin(AddNum, IlCellVar(\"b\"), IlCellVar(\"a\"))) }", IlNodes.Dump(Fn(program, closure).Body, program.Labels));
    }

    // A captured parameter is copied into a cell where the function starts, and every later use goes through the cell
    [Fact]
    public void ACapturedParameter_IsCopiedIntoACellWhereTheFunctionStarts()
    {
        var body = Body("public static Func<int> F(int by) { by = by + 1; return () => by; }", "F", out var program);
        Assert.Equal("IlCellLocal(\"by\", IlVar(\"by\"), \"int\")", IlNodes.Dump(body.Stats[0], program.Labels));
        Assert.Equal("IlAssign(IlCellVar(\"by\"), IlBin(AddNum, IlCellVar(\"by\"), IlLit(Int, 1)))", IlNodes.Dump(body.Stats[1], program.Labels));
    }

    // `this` read inside a function value is read from a cell the body makes where it starts; the body itself reads its parameter
    [Fact]
    public void ThisInAFunctionValue_IsReadFromACellTheBodyMakes()
    {
        var body = Body("int n; public Func<int> F() { n = 1; return () => n; }", "F", out var program);
        Assert.Equal("IlCellLocal(\"" + Names.ThisCell + "\", IlVar(\"" + Names.This + "\"), \"P\")", IlNodes.Dump(body.Stats[0], program.Labels));
        Assert.Contains("IlVar(\"" + Names.This + "\")", IlNodes.Dump(body.Stats[1], program.Labels));
        var closure = Closures(body).Single();
        Assert.Equal([Names.ThisCell], closure.Cells);
        Assert.Contains("IlField(IlCellVar(\"" + Names.ThisCell + "\"), \"n\")", IlNodes.Dump(Fn(program, closure).Body, program.Labels));
    }

    // A function value inside another captures cells of the body around both: the outer one captures them too, and passes them on
    [Fact]
    public void ANestedFunctionValue_TakesTheCellsItCapturesFromTheOneAroundIt()
    {
        var body = Body("public static Func<int, Func<int>> F() { int k = 1; return a => () => a + k; }", "F", out var program);
        var outer = Closures(body).Single();
        Assert.Equal(["k"], outer.Cells);
        Assert.Equal(["a"], Fn(program, outer).Params);
        var inner = Closures(Fn(program, outer).Body).Single();
        Assert.Equal(["a", "k"], inner.Cells);
        Assert.StartsWith("{ IlCellLocal(\"a\", IlVar(\"a\"), \"int\")", IlNodes.Dump(Fn(program, outer).Body, program.Labels));
        // The inner one is a function value of the outer one
        Assert.Same(outer.Fn, inner.Fn.Owner);
    }

    // The function values the IL makes for a body (here the comparison of a sort of a uint enum) are numbered after those written in it
    [Fact]
    public void AFunctionValueTheIlMakes_IsNumberedAfterThoseWrittenInTheBody()
    {
        var body = Body("public enum E : uint { A, B } public static void F(List<E> l) { Func<int> f = () => 1; l.Sort(); f(); }", "F");
        Assert.Equal([0, 1], Closures(body).Select(c => c.Fn.Arity));
    }
}
