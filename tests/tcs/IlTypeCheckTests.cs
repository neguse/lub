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
        Assert.StartsWith("Holder.F: operands of AddNum are not two integers or two floats (int, string): IlBin(AddNum, ", Assert.Single(found));
        // An int that meets a float is converted in the IL: the operation does not promote it
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, IlLiterals.Int(1), IlLiterals.Float(2f), IlType.Float))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Lt, IlLiterals.Float(1f), IlLiterals.Int(2), IlType.Bool))));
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
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, IlLiterals.Float(1f), IlLiterals.Float(2f), IlType.Float))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, new IlLit(IlLitKind.Int, 97, 0f, "", new IlType(IlTypeKind.Char, "char"), null), IlLiterals.Int(2), IlType.Int))));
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
        var nullableString = IlType.Annotated(IlType.String);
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
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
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
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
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
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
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
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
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

    // A return inside a closure gives its value to that one
    [Fact]
    public void ReturnInsideAClosureIsCheckedAgainstThatOne()
    {
        var func = new IlType(IlTypeKind.Func, "Func<object>");
        func.Ret = ObjectType;
        var body = new IlBlock(new List<IlStat> { new IlReturn(IlLiterals.Int(1), null) });
        var closure = new IlClosure(0, new List<string>(), body, null, new List<string>(), func, null);
        var program = ProgramDeclaring(new IlLocal("f", closure, func, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var expression = new IlClosure(0, new List<string>(), null, IlLiterals.Int(1), new List<string>(), func, null);
        program = ProgramDeclaring(new IlLocal("f", expression, func, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");
    }

    [Fact]
    public void FieldInitializerAndParameterDefaultHaveTheTypeOfTheirPlace()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        // The initial value is what the body of the field returns, after its statements
        var initial = new IlBlock(new List<IlStat> { new IlTemp("t", IlLiterals.Int(1), IlType.Int, null), new IlReturn(new IlVar("t", IlType.Int, null), null) });
        program.Classes[0].Fields.Add(new ExField("X", ObjectType, true, initial, null));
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
        var recv = new IlNonNull(new IlVar("h", holder, null), holder, null);
        var func = new IlType(IlTypeKind.Func, "Action<object>");
        func.Args.Add(ObjectType);
        var calls = new List<IlExpr>
        {
            new IlStaticCall(IlNames.Named(IlRefKind.Method, "Holder", "S"), one, IlType.Void, null),
            new IlInvoke(recv, IlNames.Named(IlRefKind.Method, "", "I"), one, IlType.Void, null),
            new IlNewObj(IlNames.Named(IlRefKind.Constructor, "Holder", "new"), one, holder, null),
            new IlDynCall(new IlNonNull(new IlVar("f", func, null), func, null), one, IlType.Void, null),
            new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pair", "new"), one, IlType.Void, null),
            // A member of a struct takes the receiver first
            new IlStaticCall(IlNames.Named(IlRefKind.Method, "Pair", "M"), new List<IlExpr> { new IlVar("p", IlType.Int, null), IlLiterals.Int(1) }, IlType.Void, null),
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
        var call = new IlInvoke(new IlNonNull(new IlVar("d", derived, null), derived, null), IlNames.Named(IlRefKind.Method, "", "I"), new List<IlExpr> { IlLiterals.Int(1) }, IlType.Void, null);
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
        var table = new IlNewList(ObjectType, new List<IlExpr> { IlLiterals.Int(1) }, list, null);
        program = ProgramDeclaring(new IlLocal("x", table, list, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var objects = IlType.Of1(IlTypeKind.Array, "object[]", ObjectType);
        var elements = new IlArrayOf(ObjectType, new List<IlExpr> { IlLiterals.Int(1) }, objects, null);
        program = ProgramDeclaring(new IlLocal("x", elements, objects, null));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");

        var dict = new IlType(IlTypeKind.Dict, "Dictionary<string, object>");
        dict.Args.Add(IlType.String);
        dict.Args.Add(ObjectType);
        var pairs = new IlNewDict(IlType.String, ObjectType, new List<IlPair> { new IlPair(IlLiterals.Str("k"), IlLiterals.Int(1)) }, dict, null);
        program = ProgramDeclaring(new IlLocal("x", pairs, dict, null));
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
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.Contains("IlLit(Float, 2", body);
        Assert.Contains("IlLit(Float, 4", body);
        Assert.DoesNotContain("IlLit(Int", body);
    }

    // ---- The operands of the other nodes ----

    private static readonly IlType NullableInt = IlType.Of1(IlTypeKind.Nullable, "int?", IlType.Int);
    private static IlExpr True => new IlLit(IlLitKind.Bool, 1, 0, "", IlType.Bool, null);

    private static void AssertOneNode(IlStat stat, string expected)
    {
        var line = Assert.Single(IlTypeCheck.Violations(ProgramDeclaring(stat)));
        Assert.Contains(expected, line);
    }

    [Fact]
    public void NullableOperationTakesANullableOperand()
    {
        var plain = new IlVar("n", IlType.Int, null);
        var nullable = new IlVar("m", NullableInt, null);
        AssertOneNode(new IlLocal("x", new IlNullableHasValue(plain, IlType.Bool, null), IlType.Bool, null), "operand of IlNullableHasValue is not T?");
        AssertOneNode(new IlLocal("x", new IlNullableValue(plain, IlType.Int, null), IlType.Int, null), "operand of IlNullableValue is not T?");
        AssertOneNode(new IlLocal("x", new IlNullableGetOrDefault(plain, IlLiterals.Int(0), IlType.Int, null), IlType.Int, null), "operand of IlNullableGetOrDefault is not T?");
        AssertOneNode(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Add, nullable, plain, NullableInt, null), NullableInt, null), "operands of a lifted operation are not T?");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, plain, NullableInt, null), NullableInt, null), "operand of a lifted operation is not T?");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Add, nullable, IlLiterals.Null(), NullableInt, null), NullableInt, null))));
    }

    // `string?` is an annotation, not a value with a has-value flag
    [Fact]
    public void AnnotatedReferenceIsNotANullableValue()
    {
        var annotated = IlType.Annotated(IlType.String);
        Assert.False(annotated.IsNullableValue);
        Assert.True(NullableInt.IsNullableValue);
        Assert.True(IlTypeCheck.Same(annotated, IlType.String));
        AssertOneNode(new IlLocal("x", new IlNullableHasValue(new IlVar("s", annotated, null), IlType.Bool, null), IlType.Bool, null), "operand of IlNullableHasValue is not T?");
    }

    [Fact]
    public void ValueInsideANullableNodeHasTheTypeOfItsPlace()
    {
        var floating = new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float, null);
        AssertOneNode(new IlLocal("x", new IlNullableWrap(floating, IlType.Int, NullableInt, null), NullableInt, null), "float goes to a place of int");
        AssertOneNode(new IlLocal("x", new IlNullableGetOrDefault(new IlVar("m", NullableInt, null), floating, IlType.Int, null), IlType.Int, null), "float goes to a place of int");
    }

    [Fact]
    public void ConditionIsBoolAndBoundsAndIndexesAreIntegers()
    {
        var one = IlLiterals.Int(1);
        var empty = new IlBlock(new List<IlStat>());
        var list = IlType.Of1(IlTypeKind.List, "List<int>", IlType.Int);
        var floating = new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float, null);
        AssertOneNode(new IlWhile(one, empty, null, null), "condition is int");
        AssertOneNode(new IlIf(new List<IlArm> { new IlArm(one, empty) }, null, null), "condition is int");
        AssertOneNode(new IlLocal("x", new IlTernary(one, one, one, IlType.Int, null), IlType.Int, null), "condition is int");
        AssertOneNode(new IlNumericFor("i", one, floating, false, empty, null), "bounds of IlNumericFor are not integers (int, float)");
        AssertOneNode(new IlLocal("x", new IlIndex(new IlVar("l", list, null), floating, false, IlType.Int, null), IlType.Int, null), "index is float");
        AssertOneNode(new IlLocal("x", new IlIndex(one, one, false, IlType.Int, null), IlType.Int, null), "index of int");
        AssertOneNode(new IlLocal("x", new IlLen(one, IlType.Int, null), IlType.Int, null), "length of int");
        AssertOneNode(new IlForeachList("v", one, empty, null), "IlForeachList over int");
        AssertOneNode(new IlForeachDict("v", one, empty, null), "IlForeachDict over int");
        AssertOneNode(new IlForeachRunes("v", one, empty, null), "IlForeachRunes over int");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlWhile(True, empty, null, null))));
    }

    // A key of a dictionary is a place of the key type
    [Fact]
    public void DictionaryIndexHasTheKeyType()
    {
        var dict = new IlType(IlTypeKind.Dict, "Dictionary<string, int>");
        dict.Args.Add(IlType.String);
        dict.Args.Add(IlType.Int);
        AssertOneNode(new IlLocal("x", new IlIndex(new IlVar("d", dict, null), IlLiterals.Int(1), false, IlType.Int, null), IlType.Int, null), "int goes to a place of string");
    }

    // A struct is copied as the struct: a value that goes to a `T?` is copied before it is wrapped
    [Fact]
    public void StructIsCopiedBeforeItIsWrapped()
    {
        var program = IlExport.Export(["""
            public struct S { public int X; }
            public class Holder
            {
                public S G;
                public static S? F(Holder h) { S? r = h.G; return r; }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.Contains("IlNullableWrap(IlStructCopy(", body);
        Assert.DoesNotContain("IlStructCopy(IlNullableWrap(", body);

        var s = new IlType(IlTypeKind.Struct, "S");
        s.Name = "S";
        var wrapped = new IlNullableWrap(new IlVar("v", s, null), s, IlType.Of1(IlTypeKind.Nullable, "S?", s), null);
        AssertOneNode(new IlLocal("x", new IlStructCopy(wrapped, false, wrapped.Ty, null), wrapped.Ty, null), "copy of S?");
    }

    [Fact]
    public void OverrideOfAWithAndFieldOfAnInitializerHaveTheTypeOfTheField()
    {
        var holder = new IlType(IlTypeKind.Class, "Holder");
        holder.Name = "Holder";
        var floating = new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float, null);
        var with = new IlWith(new IlNonNull(new IlVar("h", holder, null), holder, null), new List<IlOverride> { new IlOverride(IlNames.Named(IlRefKind.Field, "", "N"), floating) }, holder, null);
        var program = ProgramDeclaring(new IlLocal("x", with, holder, null));
        program.Classes[0].Fields.Add(new ExField("N", IlType.Int, false, null, null));
        AssertOnePlace(program, "float goes to a place of int");

        var table = new IlNewRecord(holder, new List<IlOverride> { new IlOverride(IlNames.Named(IlRefKind.Field, "", "N"), floating) }, holder, null);
        program = ProgramDeclaring(new IlLocal("x", table, holder, null));
        program.Classes[0].Fields.Add(new ExField("N", IlType.Int, false, null, null));
        AssertOnePlace(program, "float goes to a place of int");
    }

    // An int operand of float arithmetic is converted in the IL, and the step of ++ on a float is a float
    [Fact]
    public void IntThatMeetsAFloatIsConvertedInTheIl()
    {
        var program = IlExport.Export(["""
            public class Holder
            {
                public static float F(float f, int n) { f++; return f * 2 + n % 3f; }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.Contains("IlBin(AddNum, IlVar(\"f\"), IlLit(Float, 1", body);
        Assert.Contains("IlBin(Mul, IlVar(\"f\"), IlLit(Float, 2", body);
        Assert.Contains("IlCall(\"__tcs_fmod\", [IlNumericConvert(IlVar(\"n\")", body);
    }

    // ---- Or, Concat, Eq, Ne and Coalesce ----

    [Fact]
    public void OrConcatEqualityAndCoalesceTakeOperandsOfOneType()
    {
        var one = IlLiterals.Int(1);
        var text = IlLiterals.Str("a");
        var holder = new IlType(IlTypeKind.Class, "Holder");
        holder.Name = "Holder";
        IlExpr Broken(IlBinOp op, IlExpr l, IlExpr r, IlType ty) => Bin(op, l, r, ty);
        Assert.Contains("operands of Or are not bool (string, string)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Or, text, text, IlType.String)))));
        Assert.Contains("operands of Concat are not strings (string, int)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Concat, text, one, IlType.String)))));
        Assert.Contains("operands of Eq are of two types (Holder, string)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, new IlVar("h", holder, null), text, IlType.Bool)))));
        Assert.Contains("operands of Ne are of two types (float, int)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Ne, IlLiterals.Float(1f), one, IlType.Bool)))));
        Assert.Contains("left of Coalesce is int", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Coalesce, one, one, IlType.Int)))));
        Assert.Contains("operands of Coalesce are of two types (Holder, string)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Coalesce, new IlVar("h", holder, null), text, holder)))));

        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Or, IlLiterals.Bool(true), IlLiterals.Bool(false), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Concat, text, text, IlType.String))));
        // null takes the type of the other side, and the integer types are one integer
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, text, IlLiterals.Null(), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, one, new IlLit(IlLitKind.Int, 97, 0f, "", new IlType(IlTypeKind.Char, "char"), null), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Coalesce, new IlVar("s", IlType.Annotated(IlType.String), null), text, IlType.String))));
    }

    // The builder makes the operands of one type: `??` is Coalesce, an int in a concatenation is written as text,
    // two references of different types are compared as objects, and a string constant pattern reads its input as a string
    [Fact]
    public void BuilderMakesTheOperandsOfOneType()
    {
        var program = IlExport.Export(["""
            public interface IShape { }
            public class Sq : IShape { }
            public class Holder
            {
                public static string F(string? s, int n, IShape a, Sq b, object o)
                {
                    string t = (s ?? "x") + n;
                    if (a == b) t += "same";
                    if (o is "k") t += "k";
                    return t;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.Contains("IlBin(Coalesce, IlVar(\"s\"), IlLit(String, \"x\"))", body);
        Assert.Contains("IlCall(\"__tcs_str\", [IlVar(\"n\")])", body);
        Assert.Contains("IlBin(Eq, IlUpcast(IlVar(\"a\")), IlUpcast(IlVar(\"b\")))", body);
        Assert.Contains("IlBin(Eq, IlAs(IlVar(\"o\")), IlLit(String, \"k\"))", body);
        Assert.DoesNotContain("IlBin(Or", body);
    }

    // ---- conversions, type tests, lifted operations, with and the call of a value ----

    // The node is reported; a value of the wrong kind can also miss the type of its place
    private static void AssertNode(IlStat stat, string expected)
    {
        Assert.Contains(IlTypeCheck.Violations(ProgramDeclaring(stat)), line => line.Contains(expected));
    }

    [Fact]
    public void ConversionAndTypeTestTakeAnOperandOfTheirKind()
    {
        var number = new IlVar("n", IlType.Int, null);
        var text = new IlVar("s", IlType.String, null);
        var holder = new IlType(IlTypeKind.Class, "Holder");
        holder.Name = "Holder";
        AssertNode(new IlLocal("x", new IlIsType(number, holder, IlType.Bool, null), IlType.Bool, null), "IlIsType of int");
        AssertNode(new IlLocal("x", new IlCast(number, IlNames.Named(IlRefKind.Type, "Holder", "Holder"), holder, null), holder, null), "IlCast of int");
        AssertNode(new IlLocal("x", new IlAs(number, holder, null), holder, null), "IlAs of int");
        AssertNode(new IlLocal("x", new IlRefCast(number, holder, holder, null), holder, null), "IlRefCast of int");
        AssertNode(new IlLocal("x", new IlNumericConvert(text, IlType.Int, false, IlType.Int, null), IlType.Int, null), "IlNumericConvert of string");
        AssertNode(new IlLocal("x", new IlNullableWrap(text, IlType.String, IlType.Of1(IlTypeKind.Nullable, "string?", IlType.String), null), IlType.String, null), "IlNullableWrap of string");
        AssertNode(new IlLocal("x", new IlWith(number, new List<IlOverride>(), IlType.Int, null), IlType.Int, null), "with of int");
        AssertNode(new IlLocal("x", new IlDynCall(number, new List<IlExpr>(), IlType.Int, null), IlType.Int, null), "call of int");

        var boxed = new IlVar("o", ObjectType, null);
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlIsType(boxed, holder, IlType.Bool, null), IlType.Bool, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNumericConvert(boxed, IlType.Int, true, IlType.Int, null), IlType.Int, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNumericConvert(new IlVar("m", NullableInt, null), IlType.Int, false, IlType.Int, null), IlType.Int, null))));
    }

    [Fact]
    public void LiftedOperationTakesTheOperandsOfItsOperator()
    {
        var number = new IlVar("m", NullableInt, null);
        var nullableBool = IlType.Of1(IlTypeKind.Nullable, "bool?", IlType.Bool);
        var flag = new IlVar("b", nullableBool, null);
        AssertOneNode(new IlLocal("x", new IlLiftedBin(IlLiftedOp.And, number, flag, nullableBool, null), nullableBool, null), "operands of lifted And are not bool? (int?, bool?)");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Not, number, nullableBool, null), nullableBool, null), "lifted Not of int?");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, flag, NullableInt, null), NullableInt, null), "lifted Neg of bool?");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Or, flag, IlLiterals.Null(), nullableBool, null), nullableBool, null))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, number, NullableInt, null), NullableInt, null))));
    }

    // A cast of a value to its own type has no node: IlRefCast is a cast of a reference
    [Fact]
    public void CastOfAValueToItsOwnTypeIsTheValue()
    {
        var program = IlExport.Export(["""
            public class Holder
            {
                public static bool F(bool b, int? n)
                {
                    int? m = (int?)n;
                    return (bool)b && m == null;
                }
            }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Empty(program.InternalErrors);
        var body = IlNodes.Dump(program.Classes.Single(c => c.Name == "Holder").Methods.Single(m => m.CsName == "F").Body!);
        Assert.DoesNotContain("IlRefCast", body);
    }

    // The built-in calls are the ones a method of a built-in type becomes: a name no method becomes is not one
    [Theory]
    [InlineData("List.Reverse")]
    [InlineData("TcsQueue.ToList")]
    public void ANameNoMethodBecomes_IsNotABuiltin(string callee)
    {
        var list = IlType.Of1(IlTypeKind.List, "List<int>", IlType.Int);
        var call = new IlCall(callee, new List<IlExpr> { new IlVar("l", list, null) }, IlType.Void, null);
        Assert.Equal("callee " + callee + " is not a built-in", IlBuiltins.Rule(call));
    }

    // What the checks of the IL do not let through is a bug of the compiler when an emitter meets it, and is reported as one
    [Fact]
    public void AnEmitterFailure_IsARefusalOrAnInternalError()
    {
        var refused = new TcsC.CFail();
        refused.Report("too many types");
        Assert.Equal("too many types", refused.Error);
        var broken = new TcsC.CFail();
        broken.Internal("unknown name x");
        broken.Report("too many types");
        Assert.Equal("internal: unknown name x", broken.Error);
    }
}
