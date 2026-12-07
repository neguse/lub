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
    public void OrOnReferencesIsTheNullCoalescing()
    {
        Assert.Equal("bool", TypeOf(IlTyping.Bin(IlBinOp.Or, Var(IlType.Bool), Var(IlType.Bool), null)));
        Assert.Equal("string", TypeOf(IlTyping.Bin(IlBinOp.Or, Var(IlType.String), IlLiterals.Str(""), null)));
        Assert.Equal("string", TypeOf(IlTyping.Bin(IlBinOp.Or, Var(null), IlLiterals.Str(""), null)));
        Assert.Null(TypeOf(IlTyping.Bin(IlBinOp.Or, Var(IlType.Named("object")), IlLiterals.Str(""), null)));
        Assert.Null(TypeOf(IlTyping.Bin(IlBinOp.Or, Var(IlType.Named("C")), Var(IlType.Named("D")), null)));
    }

    [Fact]
    public void ParenHasTheTypeOfItsContent()
    {
        Assert.Equal("float", TypeOf(IlTyping.Paren(Var(IlType.Float), null)));
    }
}
