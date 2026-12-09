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
        if (value.Ty != null) method.ReturnType = value.Ty;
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

    private static ExportResult ProgramDeclaring(IlStat local)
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

    // ---- Every place a value goes to: a return, a field, an argument, a default, an arm of a conditional, an element ----

    private static readonly IlType ObjectType = new IlType(IlTypeKind.Object, "object");

    private static ExMethod MethodTaking(string name, IlType parameter, bool isStatic)
    {
        var m = new ExMethod();
        m.Name = name;
        m.IsStatic = isStatic;
        m.Parameters.Add("p");
        m.ParameterTypes.Add(parameter);
        m.ParameterDefaults.Add(null);
        m.Body = new IlBlock(new List<IlStat>());
        return m;
    }

    private static void AssertOnePlace(ExportResult program, string expected)
    {
        var line = Assert.Single(IlTypeCheck.Violations(program));
        Assert.Contains(expected, line);
    }

    [Fact]
    public void ReturnedValueHasTheReturnTypeOfItsFunction()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = ObjectType;
        AssertOnePlace(program, "Holder.F: int goes to a place of object without a conversion");
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        Assert.Empty(IlTypeCheck.Violations(program));
    }

    // A return inside a closure or an IlIife gives its value to that one
    [Fact]
    public void ReturnInsideAClosureOrAnIifeIsCheckedAgainstThatOne()
    {
        var func = new IlType(IlTypeKind.Func, "Func<object>");
        func.Ret = ObjectType;
        var body = new IlBlock(new List<IlStat> { new IlReturn(IlLiterals.Int(1), null) });
        var closure = new IlClosure(new List<string>(), body, null, new List<string>(), func, null);
        var program = ProgramDeclaring(new IlLocal("f", closure, func, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var expression = new IlClosure(new List<string>(), null, IlLiterals.Int(1), new List<string>(), func, null);
        program = ProgramDeclaring(new IlLocal("f", expression, func, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var iife = new IlIife(new List<IlStat> { new IlReturn(IlLiterals.Int(1), null) }, ObjectType, null);
        program = ProgramDeclaring(new IlLocal("o", iife, ObjectType, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");
    }

    [Fact]
    public void FieldInitializerAndParameterDefaultHaveTheTypeOfTheirPlace()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        program.Classes[0].Fields.Add(new ExField("X", ObjectType, true, IlLiterals.Int(1), null));
        AssertOnePlace(program, "Holder.X: int goes to a place of object");

        program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        var taking = MethodTaking("G", ObjectType, true);
        taking.ParameterDefaults[0] = IlLiterals.Int(1);
        program.Classes[0].Methods.Add(taking);
        AssertOnePlace(program, "Holder.G: int goes to a place of object");
    }

    [Fact]
    public void ArgumentHasTheTypeOfItsParameter()
    {
        var holder = new IlType(IlTypeKind.Class, "Holder");
        holder.Name = "Holder";
        var one = new List<IlExpr> { IlLiterals.Int(1) };
        var recv = new IlVar("h", holder, null);
        var func = new IlType(IlTypeKind.Func, "Action<object>");
        func.Args.Add(ObjectType);
        var calls = new List<IlExpr>
        {
            new IlStaticCall("Holder", "S", one, IlType.Void, null),
            new IlInvoke(recv, "I", one, IlType.Void, null),
            new IlNewObj("Holder", one, "new", holder, null),
            new IlDynCall(new IlVar("f", func, null), one, IlType.Void, null),
            new IlStaticCall("Pair", "new", one, IlType.Void, null),
            // A member of a struct takes the receiver first
            new IlStaticCall("Pair", "M", new List<IlExpr> { new IlVar("p", IlType.Int, null), IlLiterals.Int(1) }, IlType.Void, null),
        };
        foreach (var call in calls)
        {
            var program = ProgramDeclaring(new IlCallStat(call, null));
            program.Classes[0].Methods[0].ReturnType = IlType.Int;
            program.Classes[0].Methods.Add(MethodTaking("S", ObjectType, true));
            program.Classes[0].Methods.Add(MethodTaking("I", ObjectType, false));
            var ctor = new ExCtor();
            ctor.Parameters.Add("p");
            ctor.ParameterTypes.Add(ObjectType);
            program.Classes[0].Ctors.Add(ctor);
            var pair = new ExStruct();
            pair.Name = "Pair";
            pair.Ctors.Add(ctor);
            pair.Methods.Add(MethodTaking("M", ObjectType, false));
            program.Structs.Add(pair);
            AssertOnePlace(program, "int goes to a place of object");
        }
    }

    // A method is looked up through the base classes and the interfaces
    [Fact]
    public void ArgumentOfAnInheritedMethodHasTheTypeOfItsParameter()
    {
        var derived = new IlType(IlTypeKind.Class, "Derived");
        derived.Name = "Derived";
        var call = new IlInvoke(new IlVar("d", derived, null), "I", new List<IlExpr> { IlLiterals.Int(1) }, IlType.Void, null);
        var program = ProgramDeclaring(new IlCallStat(call, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        program.Classes[0].Methods.Add(MethodTaking("I", ObjectType, false));
        var sub = new ExClass();
        sub.Name = "Derived";
        sub.BaseName = "Holder";
        program.Classes.Add(sub);
        AssertOnePlace(program, "int goes to a place of object");
    }

    [Fact]
    public void BaseConstructorArgumentHasTheTypeOfItsParameter()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        var baseCtor = new ExCtor();
        baseCtor.Parameters.Add("p");
        baseCtor.ParameterTypes.Add(ObjectType);
        program.Classes[0].Ctors.Add(baseCtor);
        var sub = new ExClass();
        sub.Name = "Derived";
        sub.BaseName = "Holder";
        var ctor = new ExCtor();
        ctor.BaseArgs.Add(IlLiterals.Int(1));
        sub.Ctors.Add(ctor);
        program.Classes.Add(sub);
        AssertOnePlace(program, "Derived.new: int goes to a place of object");
    }

    [Fact]
    public void ArmOfAConditionalAndElementOfALiteralHaveTheTypeOfTheirPlace()
    {
        var cond = new IlLit(IlLitKind.Bool, 1, 0, "", IlType.Bool, null);
        var ternary = new IlTernary(cond, new IlVar("o", ObjectType, null), IlLiterals.Int(1), ObjectType, null);
        var program = ProgramDeclaring(new IlLocal("x", ternary, ObjectType, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var list = IlType.Of1(IlTypeKind.List, "List<object>", ObjectType);
        var entries = new List<IlTableEntry> { new IlTableEntry(null, IlLiterals.Int(1), null) };
        var table = new IlTable(entries, ObjectType, null, true, null, list, null);
        program = ProgramDeclaring(new IlLocal("x", table, list, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var array = IlType.Of1(IlTypeKind.Array, "object[]", ObjectType);
        var created = new IlNewArray(ObjectType, IlLiterals.Int(2), IlLiterals.Int(0), array, null);
        program = ProgramDeclaring(new IlLocal("x", created, array, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");
    }

    // An omitted argument is the default value with the conversion to the type of the parameter
    [Fact]
    public void OmittedArgumentHasTheTypeOfItsParameter()
    {
        var program = IlExport.Export(["""
            public class Point
            {
                public float X;
                public Point(float x = 2) { X = x; }
                public float Shift(float amount = 4) { X += amount; return X; }
            }
            public class Holder
            {
                public static float F() { return new Point().Shift(); }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.Name == "F").Body!);
        Assert.Contains("IlLit(Float, 2", body);
        Assert.Contains("IlLit(Float, 4", body);
        Assert.DoesNotContain("IlLit(Int", body);
    }
}
