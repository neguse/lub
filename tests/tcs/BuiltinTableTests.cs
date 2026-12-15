using Tcs;
namespace TinyCs.Tests;

/// <summary>組み込みの操作の表 (Compiler/BuiltinTable.cs) が 1 つで、IL の呼び出しの形をその行の引数の種類で判定することを確かめる。</summary>
public class BuiltinTableTests
{
    private static readonly HandEntities Hand = new HandEntities();
    private static readonly IlType ListOfInt = IlType.Of1(IlTypeKind.List, IlType.Int);
    private static IlExpr Float => new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float, null);
    private static IlExpr Var(string name, IlType type) => new IlVar(name, type, null);
    private static IlCall Call(BuiltinOp op, params IlExpr[] args) => new IlCall(op, args.ToList(), IlType.Void, null);

    // The number of an operation is its position in the table, and each operation has one row with a name of its own
    [Fact]
    public void EveryOperationHasOneRowAtItsNumber()
    {
        var names = new HashSet<string>();
        for (int n = 0; n < BuiltinTable.Count; n++)
        {
            var row = BuiltinTable.At(n);
            Assert.Equal(n, (int)row.Op);
            Assert.Same(row, BuiltinTable.Row(row.Op));
            Assert.True(names.Add(row.Name), row.Name);
        }
        Assert.Equal(Enum.GetValues<BuiltinOp>().Length, BuiltinTable.Count);
    }

    [Fact]
    public void NumberOfArgumentsIsChecked()
    {
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListClear, Var("l", ListOfInt)), Hand.Labels));
        Assert.Equal("ListClear takes (list), given 0 arguments", IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListClear), Hand.Labels));
        Assert.Equal("ListClear takes (list), given 2 arguments", IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListClear, Var("l", ListOfInt), IlLiterals.Int(1)), Hand.Labels));
    }

    [Fact]
    public void KindOfAnArgumentIsChecked()
    {
        Assert.Equal("argument 0 of ListClear is int, not list", IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListClear, IlLiterals.Int(1)), Hand.Labels));
        Assert.Equal("argument 0 of MathSin is int, not float", IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathSin, IlLiterals.Int(1)), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathSin, Float), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.IntToString, IlLiterals.Int(1)), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.IntToString, IlLiterals.Str("a")), Hand.Labels));
        Assert.Equal("argument 0 of IntToString is float, not int|string", IlTypeCheck.BuiltinRule(Call(BuiltinOp.IntToString, Float), Hand.Labels));
    }

    // An element, a key and a value are places of the types the first argument holds
    [Fact]
    public void ElementKeyAndValueArePlacesOfTheContainer()
    {
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListAdd, Var("l", ListOfInt), IlLiterals.Int(1)), Hand.Labels));
        Assert.Equal("argument 1 of ListAdd is float, not elem", IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListAdd, Var("l", ListOfInt), Float), Hand.Labels));
        var dict = new IlType(IlTypeKind.Dict);
        dict.Args.Add(IlType.String);
        dict.Args.Add(IlType.Int);
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.DictAdd, Var("d", dict), IlLiterals.Str("k"), IlLiterals.Int(1)), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.DictAdd, Var("d", dict), IlLiterals.Null(), IlLiterals.Int(1)), Hand.Labels));
        Assert.Equal("argument 1 of DictAdd is int, not key", IlTypeCheck.BuiltinRule(Call(BuiltinOp.DictAdd, Var("d", dict), IlLiterals.Int(1), IlLiterals.Int(1)), Hand.Labels));
        Assert.Equal("argument 2 of DictAdd is string, not value", IlTypeCheck.BuiltinRule(Call(BuiltinOp.DictAdd, Var("d", dict), IlLiterals.Str("k"), IlLiterals.Str("v")), Hand.Labels));
    }

    // An operation takes a fixed list of arguments (a call that may leave one out is two operations), or repeats its last kind
    [Fact]
    public void FixedAndRepeatedArguments()
    {
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathRound, Float), Hand.Labels));
        Assert.Equal("MathRound takes (float), given 2 arguments", IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathRound, Float, IlLiterals.Int(2)), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathRoundDigits, Float, IlLiterals.Int(2)), Hand.Labels));
        Assert.Equal("argument 1 of MathRoundDigits is float, not int", IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathRoundDigits, Float, Float), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinArgs, IlLiterals.Str(",")), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinArgs, IlLiterals.Str(","), IlLiterals.Str("a"), IlLiterals.Str("b")), Hand.Labels));
        Assert.Equal("argument 2 of JoinArgs is int, not string", IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinArgs, IlLiterals.Str(","), IlLiterals.Str("a"), IlLiterals.Int(1)), Hand.Labels));
        Assert.Equal("JoinArgs takes (string ... string), given 0 arguments", IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinArgs), Hand.Labels));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathMinFloat, Float, Float), Hand.Labels));
        Assert.Equal("argument 1 of MathMinInt is float, not int", IlTypeCheck.BuiltinRule(Call(BuiltinOp.MathMinInt, IlLiterals.Int(1), Float), Hand.Labels));
    }

    // The backend reads the argument when it compiles, so a value that is computed does not fit
    [Fact]
    public void LiteralArgumentIsChecked()
    {
        var text = Var("s", IlType.String);
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.StringAlign, text, IlLiterals.Int(4)), Hand.Labels));
        Assert.Equal("argument 1 of StringAlign is int, not intlit", IlTypeCheck.BuiltinRule(Call(BuiltinOp.StringAlign, text, Var("w", IlType.Int)), Hand.Labels));
        var color = IlType.Declared(IlTypeKind.Enum, Hand.Type("Color"));
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.FormatEnum, Var("c", color), IlLiterals.Str("Color"), IlLiterals.Str("G")), Hand.Labels));
        Assert.Equal("argument 2 of FormatEnum is string, not stringlit", IlTypeCheck.BuiltinRule(Call(BuiltinOp.FormatEnum, Var("c", color), IlLiterals.Str("Color"), text), Hand.Labels));
    }

    // A way of comparing (ElementEquality) compares elements of one part: a struct, a KeyValuePair and a `T?` are compared by a function of two elements
    [Fact]
    public void WayOfComparingTakesElementsOfOnePart()
    {
        var way = IlLiterals.Int((int)ElementEquality.Value);
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListContains, Var("l", ListOfInt), IlLiterals.Int(1), way), Hand.Labels));
        var pair = new IlType(IlTypeKind.KeyValuePair);
        pair.Args.Add(IlType.String);
        pair.Args.Add(IlType.Int);
        var nullable = IlType.Of1(IlTypeKind.Nullable, IlType.Int);
        var point = IlType.Declared(IlTypeKind.Struct, Hand.Type("Point"));
        foreach (var element in new[] { pair, nullable, point })
        {
            var list = IlType.Of1(IlTypeKind.List, element);
            Assert.Equal("argument 2 of ListContains is int, not eq", IlTypeCheck.BuiltinRule(Call(BuiltinOp.ListContains, Var("l", list), Var("x", element), way), Hand.Labels));
            var queue = IlType.Of1(IlTypeKind.Queue, element);
            Assert.Equal("argument 2 of QueueContains is int, not eq", IlTypeCheck.BuiltinRule(Call(BuiltinOp.QueueContains, Var("q", queue), Var("x", element), way), Hand.Labels));
        }
    }

    // string.Join of strings takes only strings: an element type without text cannot reach it
    [Fact]
    public void JoinOfStringsTakesStrings()
    {
        var strings = IlType.Of1(IlTypeKind.List, IlType.String);
        Assert.Null(IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinString, IlLiterals.Str(","), Var("l", strings)), Hand.Labels));
        Assert.Equal("argument 1 of JoinString is System.Collections.Generic.List<int>, not strings", IlTypeCheck.BuiltinRule(Call(BuiltinOp.JoinString, IlLiterals.Str(","), Var("l", ListOfInt)), Hand.Labels));
    }

    // A method of a facade (TinySystem.Math) and the method of the BCL type it stands for are the same operation
    [Fact]
    public void FacadeMethodIsTheSameOperation()
    {
        var program = IlExport.Export(["""
            public class Holder
            {
                public static float F(float x) { return (float)System.Math.Sin(x) + TinySystem.Math.Sin(x); }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Equal(2, body.Split("IlCall(\"MathSin\", [").Length - 1);
    }

    // The check runs the table on every IlCall
    [Fact]
    public void CheckReportsACallOutsideItsForm()
    {
        var method = new ExMethod(Hand.Method("Holder", "F"));
        method.Body = new IlBlock(new List<IlStat> { new IlCallStat(Call(BuiltinOp.MathSin, IlLiterals.Int(1)), null) });
        var holder = new ExClass(Hand.Type("Holder"));
        holder.Methods.Add(method);
        var program = Hand.Export();
        program.Classes.Add(holder);
        Assert.StartsWith("Holder.F: argument 0 of MathSin is int, not float", Assert.Single(IlTypeCheck.Violations(program)));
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlCall(\"MathAtan2\", [IlLit(Float, 1", body);
        Assert.DoesNotContain("IlCall(\"MathAtan2\", [IlLit(Int", body);
    }
}
