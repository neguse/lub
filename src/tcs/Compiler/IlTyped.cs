// Generated from Compiler/Il.cs by VmBackend/gen-ilnodes.py. Do not edit by hand.
namespace Tcs;

// The copy of an expression with its type set (the records are immutable)
public static class IlTyped
{
    public static IlExpr With(IlExpr e, IlType ty)
    {
        if (e is IlLit nIlLit) return nIlLit with { Ty = ty };
        if (e is IlVar nIlVar) return nIlVar with { Ty = ty };
        if (e is IlField nIlField) return nIlField with { Ty = ty };
        if (e is IlIndex nIlIndex) return nIlIndex with { Ty = ty };
        if (e is IlLen nIlLen) return nIlLen with { Ty = ty };
        if (e is IlBin nIlBin) return nIlBin with { Ty = ty };
        if (e is IlUn nIlUn) return nIlUn with { Ty = ty };
        if (e is IlParen nIlParen) return nIlParen with { Ty = ty };
        if (e is IlTernary nIlTernary) return nIlTernary with { Ty = ty };
        if (e is IlCall nIlCall) return nIlCall with { Ty = ty };
        if (e is IlStaticField nIlStaticField) return nIlStaticField with { Ty = ty };
        if (e is IlStaticCall nIlStaticCall) return nIlStaticCall with { Ty = ty };
        if (e is IlHostCall nIlHostCall) return nIlHostCall with { Ty = ty };
        if (e is IlHostValue nIlHostValue) return nIlHostValue with { Ty = ty };
        if (e is IlDynCall nIlDynCall) return nIlDynCall with { Ty = ty };
        if (e is IlInvoke nIlInvoke) return nIlInvoke with { Ty = ty };
        if (e is IlNewObj nIlNewObj) return nIlNewObj with { Ty = ty };
        if (e is IlTable nIlTable) return nIlTable with { Ty = ty };
        if (e is IlNewArray nIlNewArray) return nIlNewArray with { Ty = ty };
        if (e is IlNewQueue nIlNewQueue) return nIlNewQueue with { Ty = ty };
        if (e is IlNewHashSet nIlNewHashSet) return nIlNewHashSet with { Ty = ty };
        if (e is IlNumericConvert nIlNumericConvert) return nIlNumericConvert with { Ty = ty };
        if (e is IlRefCast nIlRefCast) return nIlRefCast with { Ty = ty };
        if (e is IlIsType nIlIsType) return nIlIsType with { Ty = ty };
        if (e is IlIsPrimType nIlIsPrimType) return nIlIsPrimType with { Ty = ty };
        if (e is IlIife nIlIife) return nIlIife with { Ty = ty };
        if (e is IlClosure nIlClosure) return nIlClosure with { Ty = ty };
        if (e is IlMethodGroup nIlMethodGroup) return nIlMethodGroup with { Ty = ty };
        if (e is IlStructCopy nIlStructCopy) return nIlStructCopy with { Ty = ty };
        if (e is IlNullableWrap nIlNullableWrap) return nIlNullableWrap with { Ty = ty };
        if (e is IlNullableHasValue nIlNullableHasValue) return nIlNullableHasValue with { Ty = ty };
        if (e is IlNullableValue nIlNullableValue) return nIlNullableValue with { Ty = ty };
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault) return nIlNullableGetOrDefault with { Ty = ty };
        if (e is IlLiftedBin nIlLiftedBin) return nIlLiftedBin with { Ty = ty };
        if (e is IlLiftedUn nIlLiftedUn) return nIlLiftedUn with { Ty = ty };
        if (e is IlCast nIlCast) return nIlCast with { Ty = ty };
        if (e is IlStructDescriptor nIlStructDescriptor) return nIlStructDescriptor with { Ty = ty };
        if (e is IlWith nIlWith) return nIlWith with { Ty = ty };
        return e;
    }
}
