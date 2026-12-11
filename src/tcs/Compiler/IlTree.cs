using System.Collections.Generic;

namespace Tcs;

// Utilities for the IL tree (detecting call-free expressions)
public static class IlTree
{
    // An expression containing no calls (no side effects observable when reordered). Runtime helpers / math / string are pure, so they are allowed
    public static bool IsCallFree(IlExpr e)
    {
        switch (e)
        {
            case IlLit:
            case IlVar:
            case IlClosure:
            case IlMethodGroup:
            case IlStaticField:
            case IlHostValue:
                return true;
            case IlField f:
                return IsCallFree(f.Recv);
            case IlNonNull nn:
                return IsCallFree(nn.E);
            // Reading a List / array element faults when out of range, so it is not reordered
            case IlIndex ix:
                return (!ix.PlusOne || ix.Unchecked) && IsCallFree(ix.Recv) && IsCallFree(ix.Idx);
            case IlLen len:
                return IsCallFree(len.E);
            case IlBin bin:
                return IsCallFree(bin.L) && IsCallFree(bin.R)
                    && (!IsOverloadableOp(bin.Op) || (IsPrimitive(bin.L) && IsPrimitive(bin.R)));
            case IlUn un:
                return IsCallFree(un.E) && (un.Op != IlUnOp.Neg || IsPrimitive(un.E));
            case IlParen p:
                return IsCallFree(p.E);
            case IlTernary t:
                return IsCallFree(t.Cond) && IsCallFree(t.T) && IsCallFree(t.F);
            case IlStructCopy sc:
                return IsCallFree(sc.E);
            case IlNumericConvert n:
                return !n.Unbox && IsCallFree(n.Value);
            case IlNullableWrap w:
                return IsCallFree(w.E);
            case IlUpcast up:
                return IsCallFree(up.E);
            case IlAs narrowed:
                return IsCallFree(narrowed.E);
            case IlNullableHasValue h:
                return IsCallFree(h.E);
            case IlIsType it:
                return IsCallFree(it.E);
            case IlIsPrimType ipt:
                return IsCallFree(ipt.E);
            case IlNewQueue:
            case IlNewHashSet:
                return true;
            case IlNewArray na:
                return IsCallFree(na.Length) && (na.Default == null || na.Default is IlLit || na.Default is IlNewObj);
            case IlTable tbl:
                foreach (var en in tbl.Entries)
                {
                    if (en.Key != null && !IsCallFree(en.Key)) return false;
                    if (!IsCallFree(en.Value)) return false;
                }
                return true;
            case IlCall c:
                if (!IsPureCallee(c.Callee)) return false;
                foreach (var a in c.Args)
                {
                    if (!IsCallFree(a)) return false;
                }
                return true;
        }
        return false;
    }

    // An expression that does nothing but give a value: it runs no code of the program, changes nothing and cannot fault.
    // Evaluating it before or after another expression gives the same run
    public static bool IsInert(IlExpr e)
    {
        switch (e)
        {
            case IlLit:
            case IlVar:
            case IlClosure:
            case IlMethodGroup:
                return true;
            case IlParen p:
                return IsInert(p.E);
            case IlUpcast up:
                return IsInert(up.E);
            case IlNullableWrap w:
                return IsInert(w.E);
            case IlStructCopy sc:
                return IsInert(sc.E);
        }
        return false;
    }

    // Unless the operands are known to be primitive, + - * / % may be operator overloads (host operators of --ref types) and may call arbitrary code
    private static bool IsOverloadableOp(IlBinOp op)
    {
        return op == IlBinOp.AddNum || op == IlBinOp.Sub || op == IlBinOp.Mul || op == IlBinOp.DivNum || op == IlBinOp.RemNum;
    }

    // An expression whose value is known from its IL shape to be primitive (not a class instance). false for IlVar / field etc., since their type is unknown
    private static bool IsPrimitive(IlExpr e)
    {
        if (e is IlLit || e is IlLen || e is IlIsType || e is IlIsPrimType || e is IlNullableHasValue || e is IlNumericConvert) return true;
        if (e is IlParen p) return IsPrimitive(p.E);
        bool logical = false;
        if (e is IlBin lb && (lb.Op == IlBinOp.And || lb.Op == IlBinOp.Or)) logical = true;
        if (e is IlUn nu && nu.Op == IlUnOp.Neg) logical = true;
        if (logical)
        {
            foreach (var k in IlTyped.Children(e))
            {
                if (!IsPrimitive(k)) return false;
            }
            return true;
        }
        if (e is IlBin b && IsOverloadableOp(b.Op)) return IsPrimitive(b.L) && IsPrimitive(b.R);
        if (e is IlBin || e is IlUn) return true;
        if (e is IlTernary t) return IsPrimitive(t.T) && IsPrimitive(t.F);
        return false;
    }

    // Intrinsics without side effects (excluding __tcs_write / __tcs_writeline, which write to standard output, and __tcs_getenv, which reads environment variables)
    private static bool IsPureCallee(string callee)
    {
        if (callee == "__tcs_write" || callee == "__tcs_writeline" || callee == "__tcs_getenv") return false;
        return callee.StartsWith("__tcs_")
            || callee.StartsWith("Math.")
            || callee.StartsWith("String.")
            // Reads the shared generator (made on the first read) and draws nothing from it
            || callee == "TinySystem.Random.Shared";
    }

}
