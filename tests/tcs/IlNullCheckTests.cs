using Tcs;

namespace TinyCs.Tests;

// A place or a call that follows a reference takes its receiver through IlNonNull unless the receiver cannot be null, and the IL check
// refuses an IL where one is missing: no backend decides where a null is looked for
public class IlNullCheckTests
{
    private const string Program = """
        using System;
        public struct Pt { public int X; }
        public record Rec(int A, int B);
        public class Box
        {
            public int F;
            public Pt P;
            public Box Next;
            public int Own() { return F; }
            public void Set(int v) { F = v; }
            public void Add(int a, int b, int c, int d) { F = a + b + c + d; }
            public int Plus(int v) { return F + v; }
            public int Twice() { return Plus(Arg2()) + this.Plus(1); }
            static int Arg2() { return 2; }
        }
        public static class P
        {
            static int Arg() { return 1; }
            public static int Read(Box b) { return b.F; }
            public static int ReadNew() { return new Box().F; }
            public static int ReadChain(Box b) { return b.Next.F; }
            public static void WriteLiteral(Box b) { b.F = 1; }
            public static void WriteCall(Box b) { b.F = Arg(); }
            public static void WriteInside(Box b) { b.P.X = Arg(); }
            public static int Call(Box b) { return b.Own(); }
            public static void CallWithVariable(Box b, int n) { b.Set(n); }
            public static void CallWithCall(Box b, int n) { b.Add(n, Arg(), n, 2); }
            public static int CallInExpression(Box b) { return 1 + b.Plus(Arg()); }
            public static int CallFunction(Func<int, int> f) { return f(Arg()); }
            public static int CallOwn() { return new Box().Plus(Arg()); }
            public static int CallOwnWithLiteral() { return new Box().Plus(1); }
            public static Rec Copy(Rec r) { return r with { A = Arg() }; }
            public static Rec CopyNew() { return new Rec(1, 2) with { A = 3 }; }
            public static int Find(System.Collections.Generic.List<int> list, Predicate<int> p) { return list.FindIndex(p); }
            public static int FindLambda(System.Collections.Generic.List<int> list) { return list.FindIndex(x => x > 1); }
            public static void Main() { }
        }
        """;

    private static ExportResult Exported()
    {
        var session = new Session("") { ExportOnly = true };
        session.SetSource("p.cs", Program);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Export!.InternalErrors);
        return result.Export!;
    }

    private static string Body(ExportResult export, string owner, string method)
    {
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != owner) continue;
            foreach (var m in c.Methods)
            {
                if (export.Labels.ShortName(m.Id) == method) return IlNodes.Dump(m.Body, export.Labels);
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + owner + "." + method);
    }

    [Fact]
    public void FieldOfAReference_IsReadThroughACheck()
    {
        var export = Exported();
        Assert.Contains("IlField(IlNonNull(IlVar(\"b\"))", Body(export, "P", "Read"));
        Assert.Equal("{ IlTemp(\"<t0>\", IlField(IlNonNull(IlVar(\"b\")), \"Next\"), \"Box\"); IlReturn(IlField(IlNonNull(IlVar(\"<t0>\")), \"F\")) }", Body(export, "P", "ReadChain"));
    }

    [Fact]
    public void ReceiverThatCannotBeNull_HasNoCheck()
    {
        var export = Exported();
        Assert.DoesNotContain("IlNonNull", Body(export, "Box", "Own"));
        Assert.DoesNotContain("IlNonNull", Body(export, "Box", "Set"));
        Assert.DoesNotContain("IlNonNull", Body(export, "P", "ReadNew"));
    }

    // `o.F = v` finds a null o at the write, after v: a value that does something is evaluated before the check
    [Fact]
    public void FieldWrite_ChecksAfterTheValue()
    {
        var export = Exported();
        var literal = Body(export, "P", "WriteLiteral");
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"b\"))", literal);

        var call = Body(export, "P", "WriteCall");
        int value = call.IndexOf("IlStaticCall(\"P\", \"Arg()\"");
        int write = call.IndexOf("IlAssign(IlField(IlNonNull(");
        Assert.True(value >= 0 && value < write, call);
    }

    // `o.S.X = v` takes the place of o.S before v: the check is before the value
    [Fact]
    public void WriteInsideAStructOfAnObject_ChecksBeforeTheValue()
    {
        var inside = Body(Exported(), "P", "WriteInside");
        int check = inside.IndexOf("IlNonNull(IlVar(\"b\"))");
        int value = inside.IndexOf("Arg");
        Assert.True(check >= 0 && check < value, inside);
    }

    // A call finds a null receiver after its arguments: an argument that does something is evaluated before the check
    [Fact]
    public void Call_ChecksAfterTheArguments()
    {
        var export = Exported();
        Assert.Contains("IlInvoke(IlNonNull(IlVar(\"b\")), \"Own()\"", Body(export, "P", "Call"));
        var variable = Body(export, "P", "CallWithVariable");
        Assert.Contains("IlInvoke(IlNonNull(IlVar(\"b\")), \"Set(int)\"", variable);

        foreach (var name in new[] { "CallWithCall", "CallInExpression" })
        {
            var call = Body(export, "P", name);
            int argument = call.IndexOf("IlStaticCall(\"P\", \"Arg()\"");
            int invoke = call.IndexOf("IlInvoke(IlNonNull(");
            Assert.True(argument >= 0 && argument < invoke, call);
        }
    }

    [Fact]
    public void CallOfAFunction_ChecksTheFunction()
    {
        var export = Exported();
        var function = Body(export, "P", "CallFunction");
        // The function is checked at the call, after the argument is evaluated
        int argument = function.IndexOf("IlStaticCall(\"P\", \"Arg()\"");
        int call = function.IndexOf("IlDynCall(IlNonNull(IlVar(\"f\"))");
        Assert.True(argument >= 0 && argument < call, function);
    }

    [Fact]
    public void CallOnAReceiverThatCannotBeNull_HasNoCheck()
    {
        var export = Exported();
        Assert.DoesNotContain("IlNonNull", Body(export, "Box", "Twice"));
        Assert.DoesNotContain("IlNonNull", Body(export, "P", "CallOwnWithLiteral"));
    }

    // The new object is made before the argument runs, so it goes to a temporary, and a temporary is checked as any variable is (il-spec §9): the check is after the argument
    [Fact]
    public void CallOnANewObject_WithAnArgumentThatActs_MakesTheObjectFirst()
    {
        var call = Body(Exported(), "P", "CallOwn");
        int made = call.IndexOf("IlNewObj(\"Box\"");
        int argument = call.IndexOf("IlStaticCall(\"P\", \"Arg()\"");
        int invoke = call.IndexOf("IlInvoke(IlNonNull(IlVar(\"<t0>\")), \"Plus(int)\"");
        Assert.True(made >= 0 && made < argument && argument < invoke, call);
    }

    // `o with { .. }` copies o first (which finds a null one; a new object is not checked), and a built-in that calls a function it is given finds a null one where it is given
    [Fact]
    public void WithAndFunctionArgument_AreChecked()
    {
        var export = Exported();
        Assert.Contains("IlClone(IlNonNull(IlVar(\"r\")))", Body(export, "P", "Copy"));
        Assert.DoesNotContain("IlClone(IlNonNull", Body(export, "P", "CopyNew"));
        Assert.Contains("IlNonNull(IlVar(\"p\"))", Body(export, "P", "Find"));
        Assert.DoesNotContain("IlNonNull", Body(export, "P", "FindLambda"));
    }

    [Fact]
    public void IlCheck_RefusesACallOnAReceiverThatIsNotChecked()
    {
        var export = Exported();
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != "P") continue;
            foreach (var m in c.Methods)
            {
                if (export.Labels.ShortName(m.Id) != "Call") continue;
                var ret = (IlReturn)m.Body!.Stats[0];
                var invoke = (IlInvoke)ret.Value!;
                m.Body = new IlBlock(new List<IlStat> { ret with { Value = invoke with { Recv = ((IlNonNull)invoke.Recv).E } } });
            }
        }
        Assert.Contains(IlTypeCheck.Violations(export), b => b.Contains("call of Own() on a Box that is not checked for null"));
    }

    [Fact]
    public void IlCheck_RefusesAFieldOfAReferenceThatIsNotChecked()
    {
        var export = Exported();
        foreach (var c in export.Classes)
        {
            if (export.Labels.Name(c.Id) != "P") continue;
            foreach (var m in c.Methods)
            {
                if (export.Labels.ShortName(m.Id) != "Read") continue;
                var ret = (IlReturn)m.Body!.Stats[0];
                var field = (IlField)ret.Value!;
                var unchecked_ = field with { Recv = ((IlNonNull)field.Recv).E };
                m.Body = new IlBlock(new List<IlStat> { ret with { Value = unchecked_ } });
            }
        }
        var broken = IlTypeCheck.Violations(export);
        Assert.Contains(broken, b => b.Contains("field F of Box that is not checked for null"));
    }
}
