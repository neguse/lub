using Tcs;

namespace TinyCs.Tests;

// A place or a call that follows a reference takes its receiver through IlNonNull unless the receiver cannot be null, and the IL check
// refuses an IL where one is missing: no backend decides where a null is looked for
public class IlNullCheckTests
{
    private const string Program = """
        using System;
        public struct Pt { public int X; }
        public class Box
        {
            public int F;
            public Pt P;
            public Box Next;
            public int Own() { return F; }
            public void Set(int v) { F = v; }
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
            if (c.Name != owner) continue;
            foreach (var m in c.Methods)
            {
                if (m.Name == method) return IlNodes.Dump(m.Body);
            }
        }
        throw new Xunit.Sdk.XunitException("no method " + owner + "." + method);
    }

    [Fact]
    public void FieldOfAReference_IsReadThroughACheck()
    {
        var export = Exported();
        Assert.Contains("IlField(IlNonNull(IlVar(\"b\"))", Body(export, "P", "Read"));
        Assert.Contains("IlField(IlNonNull(IlField(IlNonNull(IlVar(\"b\"))", Body(export, "P", "ReadChain"));
    }

    [Fact]
    public void ReceiverThatCannotBeNull_HasNoCheck()
    {
        var export = Exported();
        Assert.DoesNotContain("IlNonNull", Body(export, "Box", "Own"));
        Assert.DoesNotContain("IlNonNull", Body(export, "Box", "Set"));
        Assert.DoesNotContain("IlNonNull", Body(export, "P", "ReadNew"));
    }

    // `o.F = v` finds a null o at the write, after v: the receiver and the value go to temps and the check is at the write
    [Fact]
    public void FieldWrite_ChecksAfterTheValue()
    {
        var export = Exported();
        var literal = Body(export, "P", "WriteLiteral");
        Assert.DoesNotContain("__tcs_recv", literal);
        Assert.Contains("IlAssign(IlField(IlNonNull(IlVar(\"b\"))", literal);

        var call = Body(export, "P", "WriteCall");
        int recv = call.IndexOf("IlLocal(\"__tcs_recv\"");
        int stored = call.IndexOf("IlLocal(\"__tcs_stored\"");
        int write = call.IndexOf("IlAssign(IlField(IlNonNull(IlVar(\"__tcs_recv\"))");
        Assert.True(recv >= 0 && recv < stored && stored < write, call);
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

    [Fact]
    public void IlCheck_RefusesAFieldOfAReferenceThatIsNotChecked()
    {
        var export = Exported();
        foreach (var c in export.Classes)
        {
            if (c.Name != "P") continue;
            foreach (var m in c.Methods)
            {
                if (m.Name != "Read") continue;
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
