using Tcs;
namespace TinyCs.Tests;

/// <summary>組み込みの呼び出しの一覧 (Compiler/IlBuiltins.cs) が、呼び出しの形を判定することを確かめる。</summary>
public class IlBuiltinsTests
{
    private static readonly IlType ListOfInt = IlType.Of1(IlTypeKind.List, "List<int>", IlType.Int);
    private static IlExpr Float => new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float, null);
    private static IlExpr Var(string name, IlType type) => new IlVar(name, type, null);
    private static IlCall Call(string callee, params IlExpr[] args) => new IlCall(callee, args.ToList(), IlType.Void, null);

    [Fact]
    public void CalleeOutsideTheListIsReported()
    {
        Assert.Equal("callee List.Shuffle is not a built-in", IlBuiltins.Rule(Call("List.Shuffle", Var("l", ListOfInt))));
        Assert.False(IlBuiltins.Has("List.Shuffle"));
        Assert.True(IlBuiltins.Has("List.Add"));
    }

    [Fact]
    public void NumberOfArgumentsIsChecked()
    {
        Assert.Null(IlBuiltins.Rule(Call("List.Clear", Var("l", ListOfInt))));
        Assert.Equal("List.Clear takes (list), given 0 arguments", IlBuiltins.Rule(Call("List.Clear")));
        Assert.Equal("List.Clear takes (list), given 2 arguments", IlBuiltins.Rule(Call("List.Clear", Var("l", ListOfInt), IlLiterals.Int(1))));
    }

    [Fact]
    public void KindOfAnArgumentIsChecked()
    {
        Assert.Equal("argument 0 of List.Clear is int, not list", IlBuiltins.Rule(Call("List.Clear", IlLiterals.Int(1))));
        Assert.Equal("argument 0 of Math.Sin is int, not float", IlBuiltins.Rule(Call("Math.Sin", IlLiterals.Int(1))));
        Assert.Null(IlBuiltins.Rule(Call("Math.Sin", Float)));
        Assert.Null(IlBuiltins.Rule(Call("__tcs_str", IlLiterals.Int(1))));
        Assert.Null(IlBuiltins.Rule(Call("__tcs_str", IlLiterals.Str("a"))));
        Assert.Equal("argument 0 of __tcs_str is float, not int|string", IlBuiltins.Rule(Call("__tcs_str", Float)));
    }

    // An element, a key and a value are places of the types the first argument holds
    [Fact]
    public void ElementKeyAndValueArePlacesOfTheContainer()
    {
        Assert.Null(IlBuiltins.Rule(Call("List.Add", Var("l", ListOfInt), IlLiterals.Int(1))));
        Assert.Equal("argument 1 of List.Add is float, not elem", IlBuiltins.Rule(Call("List.Add", Var("l", ListOfInt), Float)));
        var dict = new IlType(IlTypeKind.Dict, "Dictionary<string, int>");
        dict.Args.Add(IlType.String);
        dict.Args.Add(IlType.Int);
        Assert.Null(IlBuiltins.Rule(Call("Dict.Add", Var("d", dict), IlLiterals.Str("k"), IlLiterals.Int(1))));
        Assert.Null(IlBuiltins.Rule(Call("Dict.Add", Var("d", dict), IlLiterals.Null(), IlLiterals.Int(1))));
        Assert.Equal("argument 1 of Dict.Add is int, not key", IlBuiltins.Rule(Call("Dict.Add", Var("d", dict), IlLiterals.Int(1), IlLiterals.Int(1))));
        Assert.Equal("argument 2 of Dict.Add is string, not value", IlBuiltins.Rule(Call("Dict.Add", Var("d", dict), IlLiterals.Str("k"), IlLiterals.Str("v"))));
    }

    [Fact]
    public void OptionalRepeatedAndSameArguments()
    {
        Assert.Null(IlBuiltins.Rule(Call("Math.Round", Float)));
        Assert.Null(IlBuiltins.Rule(Call("Math.Round", Float, IlLiterals.Int(2))));
        Assert.Equal("argument 1 of Math.Round is float, not int", IlBuiltins.Rule(Call("Math.Round", Float, Float)));
        Assert.Null(IlBuiltins.Rule(Call("String.JoinArgs", IlLiterals.Str(","))));
        Assert.Null(IlBuiltins.Rule(Call("String.JoinArgs", IlLiterals.Str(","), IlLiterals.Str("a"), IlLiterals.Str("b"))));
        Assert.Equal("argument 2 of String.JoinArgs is int, not string", IlBuiltins.Rule(Call("String.JoinArgs", IlLiterals.Str(","), IlLiterals.Str("a"), IlLiterals.Int(1))));
        Assert.Null(IlBuiltins.Rule(Call("Math.Min", Float, Float)));
        Assert.Equal("argument 1 of Math.Min is float, not same", IlBuiltins.Rule(Call("Math.Min", IlLiterals.Int(1), Float)));
    }

    // A call through the facade is the same built-in
    // The backend reads the argument when it compiles, so a value that is computed does not fit
    [Fact]
    public void LiteralArgumentIsChecked()
    {
        var text = Var("s", IlType.String);
        Assert.Null(IlBuiltins.Rule(Call("String.Align", text, IlLiterals.Int(4))));
        Assert.Equal("argument 1 of String.Align is int, not intlit", IlBuiltins.Rule(Call("String.Align", text, Var("w", IlType.Int))));
        var color = new IlType(IlTypeKind.Enum, "Color");
        Assert.Null(IlBuiltins.Rule(Call("String.FormatEnum", Var("c", color), IlLiterals.Str("Color"), IlLiterals.Str("G"))));
        Assert.Equal("argument 2 of String.FormatEnum is string, not stringlit", IlBuiltins.Rule(Call("String.FormatEnum", Var("c", color), IlLiterals.Str("Color"), text)));
    }

    [Fact]
    public void FacadeNameIsTheSameBuiltIn()
    {
        // A call through the facade is a call of the same runtime function: the IL has one name for it
        Assert.Equal("Math.Sin", IlBuiltins.Canonical("TinySystem.Math.Sin"));
        Assert.Equal("TinySystem.Utf8.At", IlBuiltins.Canonical("TinySystem.Utf8.At"));
        Assert.Null(IlBuiltins.Rule(Call("Math.Sin", Float)));
        Assert.Equal("argument 0 of Math.Sin is int, not float", IlBuiltins.Rule(Call("Math.Sin", IlLiterals.Int(1))));
    }

    // The check runs the list on every IlCall
    [Fact]
    public void CheckReportsACallOutsideItsForm()
    {
        var method = new ExMethod();
        method.Name = "F";
        method.Body = new IlBlock(new List<IlStat> { new IlCallStat(Call("Math.Sin", IlLiterals.Int(1)), null) });
        var holder = new ExClass();
        holder.Name = "Holder";
        holder.Methods.Add(method);
        var program = new ExportResult();
        program.Classes.Add(holder);
        Assert.StartsWith("Holder.F: argument 0 of Math.Sin is int, not float", Assert.Single(IlTypeCheck.Violations(program)));
    }

    // A double is computed as a float: an int that goes to a double parameter is converted in the IL
    [Fact]
    public void IntThatGoesToADoubleParameterIsConverted()
    {
        var program = IlExport.Export(["""
            using System;
            public class Holder
            {
                public static float F(int n) { return (float)Math.Atan2(1, n); }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.Contains("IlCall(\"Math.Atan2\", [IlLit(Float, 1", body);
        Assert.DoesNotContain("IlCall(\"Math.Atan2\", [IlLit(Int", body);
    }
}
