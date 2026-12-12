using System.Collections.Generic;

namespace Tcs;

// Which expressions are variables. A value of a struct lives in a variable: a local, a parameter, `this` of a struct, a field of an object,
// a static field, an element of an array, and a field of a struct that is itself in a variable. A method called on a variable works on the variable
// (what it writes stays there), and an assignment to a field of it writes there. Every other expression of a struct type is a value:
// the result of a call, a property, an element of a List, a readonly field outside the constructor of its type. A method called on a value works on a copy.
//
// The order pass reads this to know when a struct is read (a variable is read where it is used, a value where it is evaluated), and the copy pass
// to know which receivers need a copy.
public sealed class Places
{
    // The constructor the body is of, or null for any other body: a readonly field is a variable only there
    private readonly Symbol? _constructor;

    public Places(Symbol? function)
    {
        _constructor = function != null && function.Kind == SymKind.Ctor ? function : null;
    }

    /// <summary>e が変数 (その場で書き換わる格納場所) か。</summary>
    public bool IsVariable(BoundExpr e)
    {
        if (e is BoundLocal || e is BoundThis) return true;
        if (e is BoundStaticField stat) return IsWritable(stat.Field);
        if (e is BoundField field)
        {
            if (!IsWritable(field.Field)) return false;
            var recv = field.Recv is BoundNonNull check ? check.E : field.Recv;
            return !recv.Type.IsValueType || IsVariable(recv);
        }
        if (e is BoundElement element) return element.Recv.Type.Kind == TypeKind.Array;
        return false;
    }

    // An auto property is read through its accessor: what it gives is a value. A readonly field is a variable only in the constructor of its type
    // (the static constructor for a static field)
    private bool IsWritable(Symbol field)
    {
        if (field.Kind != SymKind.Field) return false;
        if (!field.IsReadonly) return true;
        return _constructor != null && _constructor.Owner == field.Owner && _constructor.IsStatic == field.IsStatic;
    }

    /// <summary>変数 e を持つ local (e が local か、local の中の struct の field)。`this` や object の中なら null。</summary>
    public static LocalSym? RootLocal(BoundExpr e)
    {
        if (e is BoundLocal local) return local.Local;
        if (e is BoundField field && field.Recv.Type.IsValueType) return RootLocal(field.Recv);
        if (e is BoundProperty property && property.Recv != null && property.Recv.Type.IsValueType) return RootLocal(property.Recv);
        return null;
    }

    /// <summary>変数 e が struct の `this` の中にあるか。</summary>
    public static bool IsInThis(BoundExpr e)
    {
        if (e is BoundThis me) return me.Type.IsValueType;
        if (e is BoundField field && field.Recv.Type.IsValueType) return IsInThis(field.Recv);
        if (e is BoundProperty property && property.Recv != null && property.Recv.Type.IsValueType) return IsInThis(property.Recv);
        return false;
    }
}
