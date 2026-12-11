using Tcs;
namespace TinyCs.Tests;

/// <summary>builder が組み立てる式の型が operand から決まること (Compiler/IlTyping.cs) を確かめる。</summary>
public class IlTypingTests
{
    private static IlExpr Var(IlType? type) => new IlVar("v", type, null);

    private static string? TypeOf(IlExpr e) => e.Ty?.Text;

    [Fact]
    public void LiteralsCarryTheirTypes()
    {
        Assert.Equal("int", TypeOf(IlLiterals.Int(1)));
        Assert.Equal("float", TypeOf(IlLiterals.Float(1f)));
        Assert.Equal("bool", TypeOf(IlLiterals.Bool(true)));
        Assert.Equal("string", TypeOf(IlLiterals.Str("a")));
        Assert.Null(TypeOf(IlLiterals.Null()));
    }

    [Theory]
    [InlineData(IlBinOp.Eq, "bool")]
    [InlineData(IlBinOp.Lt, "bool")]
    [InlineData(IlBinOp.And, "bool")]
    [InlineData(IlBinOp.Concat, "string")]
    [InlineData(IlBinOp.DivNum, "float")]
    [InlineData(IlBinOp.RemNum, "float")]
    [InlineData(IlBinOp.Shl, "int")]
    public void OperatorsWithOneResultTypeDoNotNeedTheOperandTypes(IlBinOp op, string type)
    {
        Assert.Equal(type, TypeOf(IlTyping.Bin(op, Var(null), Var(null), null)));
    }

    [Fact]
    public void ArithmeticFollowsTheOperands()
    {
        Assert.Equal("int", TypeOf(IlTyping.Bin(IlBinOp.AddNum, Var(IlType.Int), IlLiterals.Int(1), null)));
        Assert.Equal("float", TypeOf(IlTyping.Bin(IlBinOp.Mul, Var(IlType.Int), Var(IlType.Float), null)));
        Assert.Equal("int", TypeOf(IlTyping.Bin(IlBinOp.BitOr, Var(IlType.Int), Var(IlType.Int), null)));
        Assert.Equal("bool", TypeOf(IlTyping.Bin(IlBinOp.BitXor, Var(IlType.Bool), Var(IlType.Bool), null)));
        Assert.Equal("int", TypeOf(IlTyping.Un(IlUnOp.Neg, Var(IlType.Int), null)));
        Assert.Equal("float", TypeOf(IlTyping.Un(IlUnOp.Neg, Var(IlType.Float), null)));
        Assert.Equal("float", TypeOf(IlTyping.Un(IlUnOp.ToFloat, Var(null), null)));
        Assert.Equal("bool", TypeOf(IlTyping.Un(IlUnOp.Not, Var(null), null)));
    }

    [Fact]
    public void TypeIsUnknownWhenAnOperandHasNone()
    {
        Assert.Null(TypeOf(IlTyping.Bin(IlBinOp.AddNum, Var(IlType.Int), Var(null), null)));
        Assert.Null(TypeOf(IlTyping.Un(IlUnOp.Neg, Var(null), null)));
        Assert.Null(TypeOf(IlTyping.Paren(Var(null), null)));
    }

    [Fact]
    public void CoalesceHasTheTypeOfItsOperandsAndOrIsBool()
    {
        Assert.Equal("bool", TypeOf(IlTyping.Bin(IlBinOp.Or, Var(IlType.Bool), Var(IlType.Bool), null)));
        Assert.Equal("string", TypeOf(IlTyping.Bin(IlBinOp.Coalesce, Var(IlType.String), IlLiterals.Str(""), null)));
        Assert.Equal("string", TypeOf(IlTyping.Bin(IlBinOp.Coalesce, Var(null), IlLiterals.Str(""), null)));
        Assert.Null(TypeOf(IlTyping.Bin(IlBinOp.Coalesce, Var(IlType.Named("object")), IlLiterals.Str(""), null)));
        Assert.Null(TypeOf(IlTyping.Bin(IlBinOp.Coalesce, Var(IlType.Named("C")), Var(IlType.Named("D")), null)));
    }

    [Fact]
    public void ParenHasTheTypeOfItsContent()
    {
        Assert.Equal("float", TypeOf(IlTyping.Paren(Var(IlType.Float), null)));
    }

    private static IlType NullableInt => IlType.Of1(IlTypeKind.Nullable, "int?", IlType.Int);

    [Fact]
    public void NullableOperationsFollowTheWrappedType()
    {
        var wrapped = IlTyping.NullableWrap(IlLiterals.Int(1), IlType.Int, null);
        Assert.Equal(IlTypeKind.Nullable, wrapped.Ty!.Kind);
        Assert.Equal("int?", TypeOf(wrapped));
        Assert.Equal("int", TypeOf(IlTyping.NullableValue(Var(NullableInt), null)));
        Assert.Null(TypeOf(IlTyping.NullableValue(Var(null), null)));
        Assert.Equal("bool", TypeOf(IlTyping.NullableHasValue(Var(null), null)));
        Assert.Equal("int", TypeOf(IlTyping.NullableGetOrDefault(Var(NullableInt), Var(null), null)));
        Assert.Equal("float", TypeOf(IlTyping.NullableGetOrDefault(Var(null), Var(IlType.Float), null)));
    }

    [Fact]
    public void CastsAndTypeChecksHaveTheTypeTheyName()
    {
        Assert.Equal("bool", TypeOf(IlTyping.IsType(Var(null), new IlType(IlTypeKind.Class, "C") { Name = "C" }, null)));
        Assert.Equal("C", TypeOf(IlTyping.RefCast(Var(null), IlType.Named("C"), null)));
        Assert.Equal("float", TypeOf(IlTyping.NumericConvert(Var(IlType.Int), IlType.Float, false, null)));
    }

    [Fact]
    public void TernaryNeedsBothArmsToAgree()
    {
        Assert.Equal("int", TypeOf(IlTyping.Ternary(Var(IlType.Bool), Var(IlType.Int), IlLiterals.Int(0), null)));
        Assert.Null(TypeOf(IlTyping.Ternary(Var(IlType.Bool), Var(IlType.Int), Var(IlType.Float), null)));
    }

    [Fact]
    public void TernaryWithANullArmHasTheTypeOfTheOtherArm()
    {
        Assert.Equal("string", TypeOf(IlTyping.Ternary(Var(IlType.Bool), Var(IlType.String), IlLiterals.Null(), null)));
        Assert.Equal("string", TypeOf(IlTyping.Ternary(Var(IlType.Bool), IlLiterals.Null(), Var(IlType.String), null)));
        Assert.Null(TypeOf(IlTyping.Ternary(Var(IlType.Bool), IlLiterals.Null(), IlLiterals.Null(), null)));
    }

    [Fact]
    public void StraightLineIifeWithoutAReturnedValueIsVoid()
    {
        var call = new IlCallStat(new IlCall("Dict.Add", new List<IlExpr>(), IlType.Void, null), null);
        Assert.Equal("void", TypeOf(IlTyping.Iife(new List<IlStat> { call }, null)));
        Assert.Equal("void", TypeOf(IlTyping.Iife(new List<IlStat> { call, new IlReturn(null, null) }, null)));
        var branch = new IlIf(new List<IlArm> { new IlArm(Var(IlType.Bool), new IlBlock(new List<IlStat> { call })) }, null, null);
        Assert.Null(TypeOf(IlTyping.Iife(new List<IlStat> { branch }, null)));
    }

    [Fact]
    public void IndexHasTheElementType()
    {
        var ints = IlType.Of1(IlTypeKind.Array, "int[]", IlType.Int);
        Assert.Equal("int", TypeOf(IlTyping.Index(Var(ints), IlLiterals.Int(0), true, false, null)));
        Assert.Null(TypeOf(IlTyping.Index(Var(IlType.String), IlLiterals.Int(0), true, false, null)));
        Assert.Null(TypeOf(IlTyping.Index(Var(null), IlLiterals.Int(0), true, false, null)));
    }

    [Fact]
    public void StraightLineIifeHasTheTypeOfItsReturn()
    {
        var stats = new List<IlStat>
        {
            new IlLocal("t", IlLiterals.Int(1), null, null),
            new IlReturn(Var(IlType.Int), null),
        };
        Assert.Equal("int", TypeOf(IlTyping.Iife(stats, null)));
    }

    [Fact]
    public void IifeWithABranchHasNoDecidedType()
    {
        // The branch can return a value of another type (`int` here, where the last return is `int?`)
        var early = new IlBlock(new List<IlStat> { new IlReturn(Var(IlType.Int), null) });
        var stats = new List<IlStat>
        {
            new IlIf(new List<IlArm> { new IlArm(Var(IlType.Bool), early) }, null, null),
            new IlReturn(Var(NullableInt), null),
        };
        Assert.Null(TypeOf(IlTyping.Iife(stats, null)));
    }

    [Fact]
    public void LiftedOperatorsGiveBoolOrTheNullableType()
    {
        Assert.Equal("bool", TypeOf(IlTyping.LiftedBin(IlLiftedOp.Lt, Var(null), Var(null), null)));
        Assert.Equal("int?", TypeOf(IlTyping.LiftedBin(IlLiftedOp.Add, Var(NullableInt), Var(NullableInt), null)));
        Assert.Equal("float?", TypeOf(IlTyping.LiftedBin(IlLiftedOp.DivFloat, Var(NullableInt), Var(NullableInt), null)));
        Assert.Null(TypeOf(IlTyping.LiftedBin(IlLiftedOp.Add, Var(NullableInt), Var(null), null)));
        Assert.Equal("int?", TypeOf(IlTyping.LiftedUn(IlUnOp.Neg, Var(NullableInt), null)));
        Assert.Equal("float?", TypeOf(IlTyping.LiftedUn(IlUnOp.ToFloat, Var(NullableInt), null)));
    }
}
