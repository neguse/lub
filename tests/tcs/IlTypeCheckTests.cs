using Tcs;
namespace TinyCs.Tests;

/// <summary>IL の値の式がすべて型を持つことの検査 (Compiler/IlTypeCheck.cs) を確かめる。</summary>
public class IlTypeCheckTests
{
    private static ExportResult ProgramReturning(IlExpr value)
    {
        var method = new ExMethod();
        method.Name = "F";
        method.Body = new IlBlock(new List<IlStat> { new IlReturn(value, null) });
        var holder = new ExClass();
        holder.Name = "Holder";
        holder.Methods.Add(method);
        var program = new ExportResult();
        program.Classes.Add(holder);
        return program;
    }

    [Fact]
    public void ExpressionWithoutATypeIsReportedWithItsPlace()
    {
        var inner = new IlVar("x", null, null);
        var found = IlTypeCheck.Untyped(ProgramReturning(new IlParen(inner, IlType.Int, null)));
        var line = Assert.Single(found);
        Assert.StartsWith("Holder.F: IlVar has no type", line);
    }

    [Fact]
    public void NullTakesItsTypeFromItsPlace()
    {
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(IlLiterals.Null())));
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(new IlParen(IlLiterals.Null(), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(IlLiterals.Int(1))));
    }

    private static ExportResult ProgramDeclaring(IlLocal local)
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].Body!.Stats.Insert(0, local);
        return program;
    }

    // A local gets its type from its declaration or from its initial value. `_` with neither is a discard
    [Fact]
    public void LocalWithoutATypeIsReported()
    {
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, null, null))));
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, IlType.Int, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), IlType.String, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Int(1), null, null))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("_", null, null, null))));
    }

    // The check runs on every export of a program without errors, and a miss is an internal error
    [Fact]
    public void ExportOfAProgramRunsTheCheck()
    {
        var program = IlExport.Export(["""
            using System.Collections.Generic;
            public class Holder
            {
                public static int F(Dictionary<string, int> d, string s)
                {
                    return d.TryGetValue(s, out var v) ? v : int.TryParse(s, out var n) ? n : 0;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        Assert.Empty(IlTypeCheck.Untyped(program));
    }

    private static IlExpr Bin(IlBinOp op, IlExpr l, IlExpr r, IlType ty) => new IlBin(op, l, r, ty, null);

    // An operation takes operands of the types it works on. The backends read the IL without checking it again
    [Fact]
    public void OperandOfATypeTheOperationDoesNotTakeIsReported()
    {
        var found = IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.AddNum, IlLiterals.Int(1), IlLiterals.Str("a"), IlType.Int)));
        Assert.StartsWith("Holder.F: operands of AddNum are not numbers (int, string): IlBin(AddNum, ", Assert.Single(found));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.And, IlLiterals.Bool(true), IlLiterals.Int(1), IlType.Bool))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.BitOr, IlLiterals.Int(1), IlLiterals.Float(1f), IlType.Int))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Lt, IlLiterals.Int(1), IlLiterals.Null(), IlType.Bool))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Not, IlLiterals.Int(1), IlType.Bool, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Neg, IlLiterals.Bool(true), IlType.Int, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.BitNot, IlLiterals.Float(1f), IlType.Int, null))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Float(1f), IlType.Float, null))));
    }

    [Fact]
    public void OperandsTheOperationTakesAreNotReported()
    {
        var e = new IlType(IlTypeKind.Enum, "E");
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, IlLiterals.Int(1), IlLiterals.Float(2f), IlType.Float))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.BitOr, new IlParen(IlLiterals.Int(1), e, null), IlLiterals.Int(2), e))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.And, IlLiterals.Bool(true), IlLiterals.Bool(false), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Int(1), IlType.Float, null))));
    }

    // A `T` value goes to a `T?` place through IlNullableWrap: the backends do not wrap it themselves
    [Fact]
    public void ValueThatGoesToANullablePlaceWithoutAWrapIsReported()
    {
        var nullableInt = IlType.Of1(IlTypeKind.Nullable, "int?", IlType.Int);
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Int(1), nullableInt, null)));
        Assert.StartsWith("Holder.F: int goes to a place of int? without a wrap: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNullableWrap(IlLiterals.Int(1), IlType.Int, nullableInt, null), nullableInt, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), nullableInt, null))));
        var nullableString = IlType.Of1(IlTypeKind.Nullable, "string?", IlType.String);
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Str("a"), nullableString, null))));
    }

    [Fact]
    public void CoalescingAssignmentWrapsItsRightSide()
    {
        var program = IlExport.Export(["""
            public struct S { public int X; }
            public class H { public int? Opt; public int? P { get; set; } public S? Q; }
            public class Holder
            {
                public static int F(H h, S s, int?[] arr)
                {
                    int? a = null;
                    a ??= 4;
                    h.Opt ??= 3;
                    h.P ??= 2;
                    h.Q ??= s;
                    arr[0] ??= 1;
                    int b = h.Opt ??= 5;
                    return a.Value + b + (h.P ??= 6);
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
    }

    // `new()` and `new int()` are constants the binder folds, and a typed `default` is 0, not null: each is still a T that goes to a T? place
    [Fact]
    public void ConstantCreationThatGoesToANullablePlaceIsWrapped()
    {
        var program = IlExport.Export(["""
            public class Holder
            {
                static int? G;
                public static bool F(int x, bool c)
                {
                    int? a = new();
                    int? b = new int();
                    G = new();
                    int? d = c ? 1 : default;
                    return a == b && G == d && x == default;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!);
        Assert.Contains("IlLocal(\"a\", IlNullableWrap(IlLit(Int, 0", body);
        // An int compared with `default` is a comparison of two ints
        Assert.Contains("IlBin(Eq, IlVar(\"x\"), IlLit(Int, 0", body);
    }

    // A T? input against a T constant is the lifted comparison, with the constant wrapped
    [Fact]
    public void ConstantPatternOnANullableInputComparesTwoNullables()
    {
        var program = IlExport.Export(["""
            public class Holder { public static bool F(int? n) { return n is (int?)5 || n is 6; } }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!);
        Assert.DoesNotContain("IlBin(Eq, IlVar(\"n\")", body);
    }

    // The integer types run as one integer, but a place takes the value of its own type
    [Fact]
    public void IntegerThatGoesToAPlaceOfAnotherIntegerTypeIsReported()
    {
        var charType = new IlType(IlTypeKind.Char, "char");
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("c", IlLiterals.Int(97), charType, null)));
        Assert.StartsWith("Holder.F: int goes to a place of char: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("c", new IlLit(IlLitKind.Int, 97, 0f, "", charType, null), charType, null))));
    }

    [Fact]
    public void IntegerLiteralsAndStepsHaveTheTypeOfTheirPlace()
    {
        var program = IlExport.Export(["""
            public enum E : byte { A, B }
            public class Holder
            {
                static char Sep = ',';
                public static int F(E e, char c, byte b, uint u, short s)
                {
                    char x = 'a';
                    byte y = 7;
                    uint z = 3;
                    short w = -2;
                    E first = E.A;
                    e++; e += 1; e = (E)1;
                    c++; c = (char)(c + 1);
                    s++;
                    return x + y + (int)z + w + (int)first + (int)e + c + b + (int)u + s + Sep;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
    }

    // A value goes to an object place as an object: IlUpcast boxes a value and converts a reference. The backends do not box by themselves
    [Fact]
    public void ValueThatGoesToAnObjectPlaceWithoutAConversionIsReported()
    {
        var objectType = new IlType(IlTypeKind.Object, "object");
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", IlLiterals.Int(1), objectType, null)));
        Assert.StartsWith("Holder.F: int goes to a place of object without a conversion: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", new IlUpcast(IlLiterals.Int(1), objectType, null), objectType, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", IlLiterals.Null(), objectType, null))));
    }

    [Fact]
    public void ConversionToAWiderTypeIsANodeAndTextIsMadeFromTheNaturalValue()
    {
        var program = IlExport.Export(["""
            public interface IShape { }
            public class Sq : IShape { }
            public struct S { public int X; }
            public class Holder
            {
                static object Keep(object o) => o;
                public static void F(Sq q, S s, int? n)
                {
                    object a = 5;
                    object b = q;
                    object d = n;
                    IShape e = q;
                    object f = Keep("t");
                    a = 1.5f;
                    System.Console.WriteLine(7);
                    System.Console.WriteLine("x" + 7 + (a == b) + (d == f) + (e == q));
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!);
        Assert.Contains("IlLocal(\"a\", IlUpcast(IlLit(Int, 5", body);
        Assert.Contains("IlLocal(\"e\", IlUpcast(IlVar(\"q\")", body);
        Assert.Contains("IlUpcast(IlLit(String", body);
        // Console.WriteLine(7) prints the int: its text is not made from a box
        Assert.Contains("IlCall(\"__tcs_writeline\", [IlLit(Int, 7", body);
    }

    // A place of a class or of an interface takes a value of that type. A pattern variable is bound before the pattern is matched on it,
    // so an input of another type goes through IlAs
    [Fact]
    public void ReferenceThatGoesToAPlaceOfAnotherClassWithoutAConversionIsReported()
    {
        var shape = new IlType(IlTypeKind.Interface, "IShape") { Name = "IShape" };
        var sq = new IlType(IlTypeKind.Class, "Sq") { Name = "Sq" };
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("q", new IlVar("s", shape, null), sq, null)));
        Assert.StartsWith("Holder.F: IShape goes to a place of Sq without a conversion: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("q", new IlAs(new IlVar("s", shape, null), sq, null), sq, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("s", new IlUpcast(new IlVar("q", sq, null), shape, null), shape, null))));
    }

    [Fact]
    public void PatternVariableOfANarrowerTypeTakesItsInputThroughIlAs()
    {
        var program = IlExport.Export(["""
            public interface IShape { }
            public class Sq : IShape { public int W; }
            public class Holder
            {
                public static int F(object o, IShape s)
                {
                    if (o is Sq a) return a.W;
                    if (s is Sq { W: 2 } b) return b.W;
                    if (o is IShape c) return 1;
                    return s switch { Sq d => d.W, _ => 0 };
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!);
        Assert.Contains("IlAssign(IlVar(\"a\"), IlAs(IlVar(\"o\")))", body);
        Assert.Contains("IlAs(IlVar(\"s\"))", body);
    }
}
