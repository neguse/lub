using Tcs;
namespace TinyCs.Tests;

/// <summary>IL の値の式がすべて型を持つことの検査 (Compiler/IlTypeCheck.cs) を確かめる。</summary>
public class IlTypeCheckTests
{
    private static readonly HandEntities Hand = new HandEntities();

    private static ExportResult ProgramReturning(IlExpr value)
    {
        var method = new ExMethod(Hand.Method("Holder", "F"));
        method.Body = new IlBlock(new List<IlStat> { new IlReturn(value, IlPositions.None) });
        if (value.Ty != null) method.ReturnType = value.Ty;
        var holder = new ExClass(Hand.Type("Holder"));
        holder.Methods.Add(method);
        var program = Hand.Export();
        program.Classes.Add(holder);
        return program;
    }

    [Fact]
    public void ExpressionWithoutATypeIsReportedWithItsPlace()
    {
        var inner = new IlVar("x", null);
        var found = IlTypeCheck.Untyped(ProgramReturning(new IlUn(IlUnOp.Neg, inner, IlType.Int)));
        var line = Assert.Single(found);
        Assert.StartsWith("Holder.F: IlVar has no type", line);
    }

    [Fact]
    public void NullTakesItsTypeFromItsPlace()
    {
        Assert.Empty(IlTypeCheck.Untyped(ProgramReturning(IlLiterals.Null())));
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
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, null, IlPositions.None))));
        Assert.Equal(["Holder.F: local x has no type"], IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), null, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", null, IlType.Int, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), IlType.String, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("x", IlLiterals.Int(1), null, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Untyped(ProgramDeclaring(new IlLocal("_", null, null, IlPositions.None))));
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

    private static IlExpr Bin(IlBinOp op, IlExpr l, IlExpr r, IlType ty) => new IlBin(op, l, r, ty);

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
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Not, IlLiterals.Int(1), IlType.Bool))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.Neg, IlLiterals.Bool(true), IlType.Int))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.BitNot, IlLiterals.Float(1f), IlType.Int))));
        Assert.Single(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Float(1f), IlType.Float))));
    }

    [Fact]
    public void OperandsTheOperationTakesAreNotReported()
    {
        var e = IlType.Declared(IlTypeKind.Enum, Hand.Type("E"));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, IlLiterals.Float(1f), IlLiterals.Float(2f), IlType.Float))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Mul, new IlLit(IlLitKind.Int, 97, 0f, "", new IlType(IlTypeKind.Char)), IlLiterals.Int(2), IlType.Int))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.BitOr, new IlLit(IlLitKind.Int, 1, 0f, "", e), IlLiterals.Int(2), e))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.And, IlLiterals.Bool(true), IlLiterals.Bool(false), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(new IlUn(IlUnOp.ToFloat, IlLiterals.Int(1), IlType.Float))));
    }

    // A `T` value goes to a `T?` place through IlNullableWrap: the backends do not wrap it themselves
    [Fact]
    public void ValueThatGoesToANullablePlaceWithoutAWrapIsReported()
    {
        var nullableInt = IlType.Of1(IlTypeKind.Nullable, IlType.Int);
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Int(1), nullableInt, IlPositions.None)));
        Assert.StartsWith("Holder.F: int goes to a place of int? without a wrap: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNullableWrap(IlLiterals.Int(1), IlType.Int, nullableInt), nullableInt, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Null(), nullableInt, IlPositions.None))));
        var nullableString = IlType.Annotated(IlType.String);
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", IlLiterals.Str("a"), nullableString, IlPositions.None))));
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.DoesNotContain("IlBin(Eq, IlVar(\"n\")", body);
    }

    // The integer types run as one integer, but a place takes the value of its own type
    [Fact]
    public void IntegerThatGoesToAPlaceOfAnotherIntegerTypeIsReported()
    {
        var charType = new IlType(IlTypeKind.Char);
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("c", IlLiterals.Int(97), charType, IlPositions.None)));
        Assert.StartsWith("Holder.F: int goes to a place of char: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("c", new IlLit(IlLitKind.Int, 97, 0f, "", charType), charType, IlPositions.None))));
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
        var objectType = new IlType(IlTypeKind.Object);
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", IlLiterals.Int(1), objectType, IlPositions.None)));
        Assert.StartsWith("Holder.F: int goes to a place of object without a conversion: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", new IlUpcast(IlLiterals.Int(1), objectType), objectType, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("o", IlLiterals.Null(), objectType, IlPositions.None))));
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlLocal(\"a\", IlUpcast(IlLit(Int, 5", body);
        Assert.Contains("IlLocal(\"e\", IlUpcast(IlVar(\"q\")", body);
        Assert.Contains("IlUpcast(IlLit(String", body);
        // Console.WriteLine(7) prints the int: its text is not made from a box
        Assert.Contains("IlCall(\"WriteLine\", [IlLit(Int, 7", body);
    }

    // A place of a class or of an interface takes a value of that type. A pattern variable takes an input of another type through IlAs,
    // which is the one test of its type
    [Fact]
    public void ReferenceThatGoesToAPlaceOfAnotherClassWithoutAConversionIsReported()
    {
        var shape = IlType.Declared(IlTypeKind.Interface, Hand.Type("IShape"));
        var sq = IlType.Declared(IlTypeKind.Class, Hand.Type("Sq"));
        var found = IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("q", new IlVar("s", shape), sq, IlPositions.None)));
        Assert.StartsWith("Holder.F: IShape goes to a place of Sq without a conversion: ", Assert.Single(found));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("q", new IlAs(new IlVar("s", shape), sq), sq, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("s", new IlUpcast(new IlVar("q", sq), shape), shape, IlPositions.None))));
    }

    // The type of the input is tested once for each pattern, where the decision reaches it: a case of a switch tests nothing before the cases ahead of it failed
    [Fact]
    public void PatternVariableOfANarrowerTypeTakesItsInputAfterTheOneTypeTest()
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlAssign(IlVar(\"a\"), IlAs(IlVar(\"o\")))", body);
        Assert.Contains("IlAssign(IlVar(\"b\"), IlAs(IlVar(\"s\")))", body);
        // One test of a type for each of the four patterns: IlAs when the pattern reads the object as that type, IlIsType when it does not
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(body, "IlAs\\(|IlIsType\\(").Count);
    }

    // ---- Every place a value goes to: a return, a field, an argument, a default, an arm of a conditional, an element ----

    private static readonly IlType ObjectType = new IlType(IlTypeKind.Object);

    private static ExMethod MethodTaking(string owner, string name, IlType parameter, bool isStatic)
    {
        var m = new ExMethod(Hand.Method(owner, name));
        m.IsStatic = isStatic;
        m.Parameters.Add("p");
        m.ParameterTypes.Add(parameter);
        m.ParameterDefaults.Add(null);
        m.Body = new IlBlock(new List<IlStat>());
        return m;
    }

    private static ExCtor CtorTaking(string owner, IlType parameter)
    {
        var ctor = new ExCtor(Hand.Ctor(owner));
        ctor.Parameters.Add("p");
        ctor.ParameterTypes.Add(parameter);
        return ctor;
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

    // A return inside a lifted function gives its value to that one
    [Fact]
    public void ReturnInsideAClosureIsCheckedAgainstThatOne()
    {
        var func = new IlType(IlTypeKind.Func);
        func.Ret = ObjectType;
        var body = new IlBlock(new List<IlStat> { new IlReturn(IlLiterals.Int(1), IlPositions.None) });
        var fn = Hand.Lambda("Holder", "F", 0);
        var closure = new IlMakeClosure(fn, new List<string>(), func);
        var program = ProgramDeclaring(new IlLocal("f", closure, func, IlPositions.None));
        program.Lambdas.Add(new IlLifted(fn, func, new List<string>(), new List<IlCapture>(), body, IlPositions.None));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        AssertOnePlace(program, "int goes to a place of object");
    }

    [Fact]
    public void FieldInitializerAndParameterDefaultHaveTheTypeOfTheirPlace()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        // The initial value is what the body of the field returns, after its statements
        var initial = new IlBlock(new List<IlStat> { new IlTemp("t", IlLiterals.Int(1), IlType.Int, IlPositions.None), new IlReturn(new IlVar("t", IlType.Int), IlPositions.None) });
        program.Classes[0].Fields.Add(new ExField(Hand.Field("Holder", "X"), ObjectType, true, initial, null));
        AssertOnePlace(program, "Holder.X: int goes to a place of object");

        program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        var taking = MethodTaking("Holder", "G", ObjectType, true);
        taking.ParameterDefaults[0] = IlLiterals.Int(1);
        program.Classes[0].Methods.Add(taking);
        AssertOnePlace(program, "Holder.G: int goes to a place of object");
    }

    [Fact]
    public void ArgumentHasTheTypeOfItsParameter()
    {
        var holder = IlType.Declared(IlTypeKind.Class, Hand.Type("Holder"));
        var one = new List<IlExpr> { IlLiterals.Int(1) };
        var recv = new IlNonNull(new IlVar("h", holder), holder);
        var func = new IlType(IlTypeKind.Func);
        func.Args.Add(ObjectType);
        var calls = new List<IlExpr>
        {
            new IlStaticCall(Hand.Method("Holder", "S"), one, IlType.Void),
            new IlInvoke(recv, Hand.Method("Holder", "I"), one, IlType.Void),
            new IlNewObj(Hand.Ctor("Holder"), one, holder),
            new IlDynCall(new IlNonNull(new IlVar("f", func), func), one, IlType.Void),
            new IlStaticCall(Hand.Ctor("Pair"), one, IlType.Void),
            // A member of a struct takes the receiver first
            new IlStaticCall(Hand.Method("Pair", "M"), new List<IlExpr> { new IlVar("p", IlType.Int), IlLiterals.Int(1) }, IlType.Void),
        };
        foreach (var call in calls)
        {
            var program = ProgramDeclaring(new IlCallStat(call, IlPositions.None));
            program.Classes[0].Methods[0].ReturnType = IlType.Int;
            program.Classes[0].Methods.Add(MethodTaking("Holder", "S", ObjectType, true));
            program.Classes[0].Methods.Add(MethodTaking("Holder", "I", ObjectType, false));
            program.Classes[0].Ctors.Add(CtorTaking("Holder", ObjectType));
            var pair = new ExStruct(Hand.Type("Pair"));
            pair.Ctors.Add(CtorTaking("Pair", ObjectType));
            pair.Methods.Add(MethodTaking("Pair", "M", ObjectType, false));
            program.Structs.Add(pair);
            AssertOnePlace(program, "int goes to a place of object");
        }
    }

    // A call on a derived class names the method its base class declares, by that method's identity
    [Fact]
    public void ArgumentOfAnInheritedMethodHasTheTypeOfItsParameter()
    {
        var derived = IlType.Declared(IlTypeKind.Class, Hand.Type("Derived"));
        var call = new IlInvoke(new IlNonNull(new IlVar("d", derived), derived), Hand.Method("Holder", "I"), new List<IlExpr> { IlLiterals.Int(1) }, IlType.Void);
        var program = ProgramDeclaring(new IlCallStat(call, IlPositions.None));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        program.Classes[0].Methods.Add(MethodTaking("Holder", "I", ObjectType, false));
        var sub = new ExClass(Hand.Type("Derived"));
        sub.Base = Hand.Type("Holder");
        program.Classes.Add(sub);
        AssertOnePlace(program, "int goes to a place of object");
    }

    [Fact]
    public void BaseConstructorArgumentHasTheTypeOfItsParameter()
    {
        var program = ProgramReturning(IlLiterals.Int(1));
        program.Classes[0].Methods[0].ReturnType = IlType.Int;
        program.Classes[0].Ctors.Add(CtorTaking("Holder", ObjectType));
        var sub = new ExClass(Hand.Type("Derived"));
        sub.Base = Hand.Type("Holder");
        var ctor = new ExCtor(Hand.Ctor("Derived"));
        ctor.BaseArgs.Add(IlLiterals.Int(1));
        sub.Ctors.Add(ctor);
        program.Classes.Add(sub);
        AssertOnePlace(program, "Derived.new: int goes to a place of object");
    }

    [Fact]
    public void ArmOfAConditionalHasTheTypeOfItsPlace()
    {
        var cond = new IlLit(IlLitKind.Bool, 1, 0, "", IlType.Bool);
        var ternary = new IlTernary(cond, new IlVar("o", ObjectType), IlLiterals.Int(1), ObjectType);
        var program = ProgramDeclaring(new IlLocal("x", ternary, ObjectType, IlPositions.None));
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlLit(Float, 2", body);
        Assert.Contains("IlLit(Float, 4", body);
        Assert.DoesNotContain("IlLit(Int", body);
    }

    // ---- The operands of the other nodes ----

    private static readonly IlType NullableInt = IlType.Of1(IlTypeKind.Nullable, IlType.Int);
    private static IlExpr True => new IlLit(IlLitKind.Bool, 1, 0, "", IlType.Bool);

    private static void AssertOneNode(IlStat stat, string expected)
    {
        var line = Assert.Single(IlTypeCheck.Violations(ProgramDeclaring(stat)));
        Assert.Contains(expected, line);
    }

    [Fact]
    public void NullableOperationTakesANullableOperand()
    {
        var plain = new IlVar("n", IlType.Int);
        var nullable = new IlVar("m", NullableInt);
        AssertOneNode(new IlLocal("x", new IlNullableHasValue(plain, IlType.Bool), IlType.Bool, IlPositions.None), "operand of IlNullableHasValue is not T?");
        AssertOneNode(new IlLocal("x", new IlNullableValue(plain, IlType.Int), IlType.Int, IlPositions.None), "operand of IlNullableValue is not T?");
        AssertOneNode(new IlLocal("x", new IlNullableGetOrDefault(plain, IlLiterals.Int(0), IlType.Int), IlType.Int, IlPositions.None), "operand of IlNullableGetOrDefault is not T?");
        AssertOneNode(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Add, nullable, plain, NullableInt), NullableInt, IlPositions.None), "operands of a lifted operation are not T?");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, plain, NullableInt), NullableInt, IlPositions.None), "operand of a lifted operation is not T?");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Add, nullable, IlLiterals.Null(), NullableInt), NullableInt, IlPositions.None))));
    }

    // `string?` is an annotation, not a value with a has-value flag
    [Fact]
    public void AnnotatedReferenceIsNotANullableValue()
    {
        var annotated = IlType.Annotated(IlType.String);
        Assert.False(annotated.IsNullableValue);
        Assert.True(NullableInt.IsNullableValue);
        Assert.True(IlTypeCheck.Same(annotated, IlType.String));
        AssertOneNode(new IlLocal("x", new IlNullableHasValue(new IlVar("s", annotated), IlType.Bool), IlType.Bool, IlPositions.None), "operand of IlNullableHasValue is not T?");
    }

    [Fact]
    public void ValueInsideANullableNodeHasTheTypeOfItsPlace()
    {
        var floating = new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float);
        AssertOneNode(new IlLocal("x", new IlNullableWrap(floating, IlType.Int, NullableInt), NullableInt, IlPositions.None), "float goes to a place of int");
        AssertOneNode(new IlLocal("x", new IlNullableGetOrDefault(new IlVar("m", NullableInt), floating, IlType.Int), IlType.Int, IlPositions.None), "float goes to a place of int");
    }

    [Fact]
    public void ConditionIsBoolAndIndexesAreIntegers()
    {
        var one = IlLiterals.Int(1);
        var empty = new IlBlock(new List<IlStat>());
        var array = IlType.Of1(IlTypeKind.Array, IlType.Int);
        var floating = new IlLit(IlLitKind.Float, 0, 1f, "", IlType.Float);
        AssertOneNode(new IlIf(new List<IlArm> { new IlArm(one, empty) }, null, IlPositions.None), "condition is int");
        AssertOneNode(new IlLocal("x", new IlTernary(one, one, one, IlType.Int), IlType.Int, IlPositions.None), "condition is int");
        AssertOneNode(new IlLocal("x", new IlIndex(new IlVar("a", array), floating, IlType.Int), IlType.Int, IlPositions.None), "index is float");
        AssertOneNode(new IlLocal("x", new IlIndex(one, one, IlType.Int), IlType.Int, IlPositions.None), "index of int");
        AssertOneNode(new IlLocal("x", new IlLen(one, IlType.Int), IlType.Int, IlPositions.None), "length of int");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLoop(new IlLabel(), empty, IlPositions.None))));
    }

    // A key of a dictionary is a place of the key type (the key the runtime operation that reads its value takes)
    [Fact]
    public void DictionaryIndexHasTheKeyType()
    {
        var dict = new IlType(IlTypeKind.Dict);
        dict.Args.Add(IlType.String);
        dict.Args.Add(IlType.Int);
        AssertOneNode(new IlLocal("x", new IlCall(BuiltinOp.DictGet, new List<IlExpr> { new IlVar("d", dict), IlLiterals.Int(1) }, IlType.Int), IlType.Int, IlPositions.None), "argument 1 of DictGet is int");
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlNullableWrap(IlStructCopy(", body);
        Assert.DoesNotContain("IlStructCopy(IlNullableWrap(", body);

        var s = IlType.Declared(IlTypeKind.Struct, Hand.Type("S"));
        var wrapped = new IlNullableWrap(new IlVar("v", s), s, IlType.Of1(IlTypeKind.Nullable, s));
        AssertOneNode(new IlLocal("x", new IlStructCopy(wrapped, false, wrapped.Ty), wrapped.Ty, IlPositions.None), "copy of S?");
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlBin(AddNum, IlVar(\"f\"), IlLit(Float, 1", body);
        Assert.Contains("IlBin(Mul, IlVar(\"f\"), IlLit(Float, 2", body);
        Assert.Contains("IlCall(\"FloatRem\", [IlNumericConvert(IlVar(\"n\")", body);
    }

    // ---- Or, Concat, Eq and Ne ----

    [Fact]
    public void OrConcatAndEqualityTakeOperandsOfOneType()
    {
        var one = IlLiterals.Int(1);
        var text = IlLiterals.Str("a");
        var holder = IlType.Declared(IlTypeKind.Class, Hand.Type("Holder"));
        IlExpr Broken(IlBinOp op, IlExpr l, IlExpr r, IlType ty) => Bin(op, l, r, ty);
        Assert.Contains("operands of Or are not bool (string, string)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Or, text, text, IlType.String)))));
        Assert.Contains("operands of Concat are not strings (string, int)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Concat, text, one, IlType.String)))));
        Assert.Contains("operands of Eq are of two types (Holder, string)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, new IlVar("h", holder), text, IlType.Bool)))));
        Assert.Contains("operands of Ne are of two types (float, int)", Assert.Single(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Ne, IlLiterals.Float(1f), one, IlType.Bool)))));

        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Or, IlLiterals.Bool(true), IlLiterals.Bool(false), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Concat, text, text, IlType.String))));
        // null takes the type of the other side, and the integer types are one integer
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, text, IlLiterals.Null(), IlType.Bool))));
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Broken(IlBinOp.Eq, one, new IlLit(IlLitKind.Int, 97, 0f, "", new IlType(IlTypeKind.Char)), IlType.Bool))));
    }

    // Two values of parts (a struct, a KeyValuePair, a `T?` of one) are compared part by part by a function of the IL (Equality.cs), not by Eq and Ne
    [Fact]
    public void EqualityOfValuesOfPartsIsNotAnOperator()
    {
        var pair = new IlType(IlTypeKind.KeyValuePair);
        pair.Args.Add(IlType.String);
        pair.Args.Add(IlType.Int);
        var point = IlType.Declared(IlTypeKind.Struct, Hand.Type("Point"));
        var maybe = IlType.Of1(IlTypeKind.Nullable, point);
        foreach (var t in new[] { pair, point, maybe })
        {
            foreach (var op in new[] { IlBinOp.Eq, IlBinOp.Ne })
            {
                var compared = Bin(op, new IlVar("a", t), new IlVar("b", t), IlType.Bool);
                Assert.Contains("operands of " + op + " are values of parts (" + IlType.Text(t, Hand.Labels) + ")", Assert.Single(IlTypeCheck.Violations(ProgramReturning(compared))));
            }
        }
        var number = IlType.Of1(IlTypeKind.Nullable, IlType.Int);
        Assert.Empty(IlTypeCheck.Violations(ProgramReturning(Bin(IlBinOp.Eq, new IlVar("a", number), new IlVar("b", number), IlType.Bool))));
    }

    // The builder makes the operands of one type: `??` is a conditional on the left operand, an int in a concatenation is written as text,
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.Contains("IlTernary(IlBin(Ne, IlVar(\"s\"), IlLit(Null, null)), IlVar(\"s\"), IlLit(String, \"x\"))", body);
        Assert.Contains("IlCall(\"IntToString\", [IlVar(\"n\")])", body);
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
        var number = new IlVar("n", IlType.Int);
        var text = new IlVar("s", IlType.String);
        var holder = IlType.Declared(IlTypeKind.Class, Hand.Type("Holder"));
        AssertNode(new IlLocal("x", new IlIsType(number, holder, IlType.Bool), IlType.Bool, IlPositions.None), "IlIsType of int");
        AssertNode(new IlLocal("x", new IlCast(number, Hand.Type("Holder"), holder), holder, IlPositions.None), "IlCast of int");
        AssertNode(new IlLocal("x", new IlAs(number, holder), holder, IlPositions.None), "IlAs of int");
        AssertNode(new IlLocal("x", new IlRefCast(number, holder, holder), holder, IlPositions.None), "IlRefCast of int");
        AssertNode(new IlLocal("x", new IlNumericConvert(text, IlType.Int, false, IlType.Int), IlType.Int, IlPositions.None), "IlNumericConvert of string");
        AssertNode(new IlLocal("x", new IlNullableWrap(text, IlType.String, IlType.Of1(IlTypeKind.Nullable, IlType.String)), IlType.String, IlPositions.None), "IlNullableWrap of string");
        AssertNode(new IlLocal("x", new IlClone(number, IlType.Int), IlType.Int, IlPositions.None), "clone of int");
        AssertNode(new IlLocal("x", new IlDynCall(number, new List<IlExpr>(), IlType.Int), IlType.Int, IlPositions.None), "call of int");

        var boxed = new IlVar("o", ObjectType);
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlIsType(boxed, holder, IlType.Bool), IlType.Bool, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNumericConvert(boxed, IlType.Int, true, IlType.Int), IlType.Int, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlNumericConvert(new IlVar("m", NullableInt), IlType.Int, false, IlType.Int), IlType.Int, IlPositions.None))));
    }

    [Fact]
    public void LiftedOperationTakesTheOperandsOfItsOperator()
    {
        var number = new IlVar("m", NullableInt);
        var nullableBool = IlType.Of1(IlTypeKind.Nullable, IlType.Bool);
        var flag = new IlVar("b", nullableBool);
        AssertOneNode(new IlLocal("x", new IlLiftedBin(IlLiftedOp.And, number, flag, nullableBool), nullableBool, IlPositions.None), "operands of lifted And are not bool? (int?, bool?)");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Not, number, nullableBool), nullableBool, IlPositions.None), "lifted Not of int?");
        AssertOneNode(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, flag, NullableInt), NullableInt, IlPositions.None), "lifted Neg of bool?");
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedBin(IlLiftedOp.Or, flag, IlLiterals.Null(), nullableBool), nullableBool, IlPositions.None))));
        Assert.Empty(IlTypeCheck.Violations(ProgramDeclaring(new IlLocal("x", new IlLiftedUn(IlUnOp.Neg, number, NullableInt), NullableInt, IlPositions.None))));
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
        var body = IlNodes.Dump(program.Classes.Single(c => program.Labels.Name(c.Id) == "Holder").Methods.Single(m => program.Labels.ShortName(m.Id) == "F").Body!, program.Labels);
        Assert.DoesNotContain("IlRefCast", body);
    }

    // The built-in operations are the ones a method of a built-in type becomes: an operation no method becomes is not in the table
    [Theory]
    [InlineData("ListReverse")]
    [InlineData("QueueToList")]
    public void AnOperationNoMethodBecomes_IsNotABuiltin(string name)
    {
        for (int n = 0; n < BuiltinTable.Count; n++) Assert.NotEqual(name, BuiltinTable.At(n).Name);
    }

    // What the checks of the IL do not let through is a bug of the compiler when an emitter meets it, and is reported as one
    [Fact]
    public void AnEmitterFailure_IsALimitOfTheOutputOrAnInternalError()
    {
        var refused = new TcsC.CFail();
        refused.Limit("too many types");
        Assert.Equal("too many types", refused.Error);
        var broken = new TcsC.CFail();
        broken.Internal("unknown name x");
        broken.Limit("too many types");
        Assert.Equal("internal: unknown name x", broken.Error);
    }
}
