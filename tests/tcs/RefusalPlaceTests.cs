namespace TinyCs.Tests;

// A form the subset has no row for is refused where it is bound, from what binding it decided there; nothing walks a finished tree for it.
// What depends on the rest of a body (an `out` argument, the use of string.CompareOrdinal's value) is decided when that body's bind ends
public class RefusalPlaceTests
{
    // A local whose type the binder gave and that holds a double is refused where it is declared; a written double type is refused where it is written
    [Fact]
    public void ALocalOfAnInferredDoubleType_IsRefusedAtItsDeclaration()
    {
        var result = Checker.Check(["""
            public static class P
            {
                public static double F() { double d = 1; var e = d; return e; }
            }
            """]);
        Assert.Equal(
            [
                "(3,19): error TCS1001: unsupported syntax: DoubleType (numbers are int and float)",
                "(3,32): error TCS1001: unsupported syntax: DoubleType (numbers are int and float)",
                "(3,50): error TCS1001: unsupported syntax: DoubleType (numbers are int and float)",
            ],
            result.Errors);
    }

    // A uint literal of 2^31 or more is read as its bits where it is the operand of a cast to int, and is a uint value that does not fit anywhere else
    [Fact]
    public void AUIntLiteralThatDoesNotFit_IsReadAsBitsOnlyAsTheOperandOfACastToInt()
    {
        var result = Checker.Check(["""
            public static class P
            {
                public static int F(uint x) { int a = (int)3000000000u; int b = (int)(x + 3000000000u); return a + b; }
            }
            """]);
        Assert.Equal(
            [
                "(3,75): error TCS1001: unsupported syntax: UIntArithmetic",
                "(3,79): error TCS1001: unsupported syntax: UIntRange",
            ],
            result.Errors);
    }

    // The value of string.CompareOrdinal is for a comparison with 0, and an `out` argument is a new variable or a local no lambda captures:
    // both are decided when the bind of the body ends, also for a lambda written after the call
    [Fact]
    public void WhatTheRestOfTheBodyDecides_IsDecidedWhenTheBodyEnds()
    {
        var result = Checker.Check(["""
            public static class P
            {
                static void G(out int a, out int b) { a = 1; b = 2; }
                public static int F(string s, string t)
                {
                    bool ok = (string.CompareOrdinal(s, t)) < 0 && 0 == string.CompareOrdinal(t, s);
                    int n = string.CompareOrdinal(s, t) + 1;
                    int x;
                    G(out x, out x);
                    int y = 0;
                    G(out y, out _);
                    System.Action f = () => y++;
                    return n + x + y + (ok ? 1 : 0);
                }
            }
            """]);
        Assert.Equal(
            [
                "(7,17): error TCS1001: unsupported syntax: CompareOrdinalValue",
                "(9,18): error TCS1001: unsupported syntax: OutArgumentDuplicate",
                "(11,11): error TCS1001: unsupported syntax: OutArgumentNotDeclaration",
            ],
            result.Errors);
    }
}
