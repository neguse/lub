using System.Collections.Generic;

namespace Tcs;

// What the bound tree has nodes for, as facts about types and symbols. The binder asks these where it makes a node; a body with something that has none is refused.
public static class BoundTypes
{
    /// <summary>`==` か `!=` の bin が、値の型 (record class か record struct) の等価の member の呼び出しか: 同じ record class の 2 つの値 (null の literal でない) か、
    /// 同じ record struct の 2 つの値を比べる。</summary>
    public static bool ComparesByMember(BoundBinary bin)
    {
        switch (bin.Op)
        {
            case BoundBinaryOp.ValueEq:
            case BoundBinaryOp.ValueNe:
                return true;
            case BoundBinaryOp.RecordEq:
            case BoundBinaryOp.RecordNe:
            case BoundBinaryOp.RefEq:
            case BoundBinaryOp.RefNe:
                return IsRecordClass(bin.L.Type) && bin.L.Type.Canon == bin.R.Type.Canon && !IsNull(bin.L) && !IsNull(bin.R);
        }
        return false;
    }

    private static bool IsRecordClass(TypeSym t) => t.Kind == TypeKind.Class && t.Decl != null && t.Decl.IsRecord;

    private static bool IsNull(BoundExpr e) => e is BoundConst c && c.Value.Kind == ConstKind.Null;

    /// <summary>e の値が、ほかのどこからも読まれない新しい値か (写さなくてよい)。</summary>
    public static bool IsFresh(BoundExpr e)
    {
        if (e is BoundNew || e is BoundCopy || e is BoundClone || e is BoundDefault || e is BoundTuple) return true;
        if (e is BoundConst lit) return lit.Value.Kind == ConstKind.Null;
        if (e is BoundConversion conv && conv.Kind == BoundConversionKind.ToNullable) return IsFresh(conv.E);
        if (e is BoundNullableWrap wrap) return IsFresh(wrap.E);
        return false;
    }

    // The types whose values this builder handles so far: int, float, bool, string, char, byte, Utf8Bytes, the enums, the classes and interfaces the program declares,
    // and the arrays, Lists, Dictionaries, HashSets and Queues of these
    public static bool IsPlain(TypeSym? t)
    {
        if (t == null) return false;
        switch (t.Kind)
        {
            // A value of a type parameter: what it holds is known where the generic type or method is closed
            case TypeKind.TypeParam:
                return true;
            case TypeKind.Int:
            case TypeKind.Float:
            case TypeKind.Bool:
            case TypeKind.String:
            // A char and a byte are integers: a value of one is read, written, compared, converted to int and written as text. Arithmetic on one is on its int
            case TypeKind.Char:
            case TypeKind.Byte:
            // The other integers that run as an int: uint, and short, sbyte and ushort. A double is computed as a float
            case TypeKind.UInt:
            case TypeKind.Short:
            case TypeKind.Double:
            // A Rune is the number of its character, and a Random an object of the runtime
            case TypeKind.Rune:
            case TypeKind.Random:
            // The bytes of a string: a value that is never null and never changes
            case TypeKind.Utf8Bytes:
            // Any object, or a number, a bool, a char or an enum in a box
            case TypeKind.Object:
                return true;
            case TypeKind.Class:
            case TypeKind.Interface:
                {
                    if (t.Decl == null) return false;
                    if (t.Args != null)
                    {
                        foreach (var a in t.Args)
                        {
                            if (!IsPlain(a)) return false;
                        }
                    }
                    return true;
                }
            // A struct the program or the host declares, and a tuple (a struct whose fields are Item1, Item2, ...)
            case TypeKind.Struct:
            case TypeKind.Tuple:
                {
                    if (t.Kind == TypeKind.Struct && t.Decl == null) return false;
                    if (t.Kind == TypeKind.Tuple && t.Args == null) return false;
                    if (t.Args != null)
                    {
                        foreach (var a in t.Args)
                        {
                            if (!IsPlain(a)) return false;
                        }
                    }
                    return true;
                }
            case TypeKind.Enum:
                return t.Decl != null;
            // A value or nothing: `T?` of a value type (a number, a bool, an enum, a struct, a Utf8Bytes, a type parameter that is limited to structs)
            case TypeKind.Nullable:
                return t.Args != null && t.Args.Count == 1 && (t.Elem.IsValueType || t.Elem.Kind == TypeKind.TypeParam) && t.Elem.Kind != TypeKind.Nullable && IsPlain(t.Elem);
            case TypeKind.Array:
            case TypeKind.List:
            case TypeKind.Queue:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem);
            case TypeKind.HashSet:
                return t.Args != null && t.Args.Count == 1 && IsElement(t.Elem);
            case TypeKind.Dict:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A pair of a key and a value of a Dictionary: a value that is never null and never changes
            case TypeKind.KeyValuePair:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A copy of the keys or of the values of a Dictionary, in the order they were added
            case TypeKind.KeyCollection:
            case TypeKind.ValueCollection:
                return t.Args != null && t.Args.Count == 2 && IsElement(t.Arg(0)) && IsElement(t.Arg(1));
            // A function value: an Action, a Func, a Comparison or a Predicate over these types
            case TypeKind.Delegate:
                {
                    if (t.Args == null || t.Ret == null || t.Ret.Kind != TypeKind.Void && !IsPlain(t.Ret)) return false;
                    foreach (var p in t.Args)
                    {
                        if (!IsPlain(p)) return false;
                    }
                    return true;
                }
        }
        return false;
    }

    // A type of the elements of a collection
    public static bool IsElement(TypeSym? t)
    {
        return IsPlain(t);
    }

    // `T?` of a value type this builder handles
    public static bool IsNullable(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Nullable && IsPlain(t);
    }

    // An array or one of the built-in collections, of types this builder handles
    public static bool IsCollection(TypeSym? t)
    {
        if (t == null || !IsPlain(t)) return false;
        return t.Kind == TypeKind.Array || t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue;
    }

    // The name the table of built-in members (Builtins) gives the type of a receiver, or "" for a type whose built-in members are not built here
    public static string BuiltinOwner(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Array: return "Array";
            case TypeKind.List: return "List";
            case TypeKind.Dict: return "Dictionary";
            case TypeKind.HashSet: return "HashSet";
            case TypeKind.Queue: return "Queue";
            case TypeKind.String: return "string";
            case TypeKind.Utf8Bytes: return "Utf8Bytes";
        }
        return "";
    }

    /// <summary>実行時に型引数を持つ collection (List、Dictionary、HashSet、Queue)。cast と型の検査は型引数まで確かめる。配列は持たない (Conversions.Cast)。</summary>
    public static bool IsTypedCollection(TypeSym t)
    {
        return IsPlain(t) && (t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue);
    }

    /// <summary>tcs VM の実行時の型が別の型と同じ collection。VM は Queue&lt;T&gt; を List&lt;T&gt; として、HashSet&lt;T&gt; を Dictionary&lt;T, bool&gt; として持つので、
    /// その値がこの型か、同じ形の他方かを確かめられない。</summary>
    public static bool SharesVmRuntimeType(TypeSym t)
    {
        return t.Kind == TypeKind.List || t.Kind == TypeKind.Queue || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Dict && t.Arg(1).Kind == TypeKind.Bool;
    }

    public static bool IsObject(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface) && IsPlain(t);
    }

    // A type whose values can be null: a string, an object of the program, a collection, an object, a function value,
    // and a type parameter that is not limited to structs (its null is the null of its argument)
    public static bool IsReference(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.String || t.Kind == TypeKind.Object || t.Kind == TypeKind.Random || IsObject(t) || IsCollection(t) || IsFunction(t) || t.Kind == TypeKind.TypeParam && !t.IsStructParam);
    }

    // An integer that runs as an int: an int, a uint, a char, a byte, a short, an sbyte or a ushort
    public static bool IsInteger(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Int || t.Kind == TypeKind.UInt || t.Kind == TypeKind.Char || t.Kind == TypeKind.Byte || t.Kind == TypeKind.Short);
    }

    public static bool IsFloat(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Float || t.Kind == TypeKind.Double);
    }

    // A struct the program declares, or a tuple
    public static bool IsStruct(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Struct || t.Kind == TypeKind.Tuple) && IsPlain(t);
    }

    // A type whose values take a call of a method the program declares: an object of the program, and a value of a type parameter (the method is of an interface it is limited to)
    public static bool IsReceiver(TypeSym? t)
    {
        return IsObject(t) || IsStruct(t) || t != null && t.Kind == TypeKind.TypeParam;
    }

    public static bool IsFunction(TypeSym? t)
    {
        return t != null && t.Kind == TypeKind.Delegate && IsPlain(t);
    }

    // A field as storage: a field, or an auto property (which is its field)
    public static bool IsStorage(Symbol? s)
    {
        if (s == null || s.IsConst || s.Owner == null || s.Owner.IsInterface) return false;
        if (s.Kind == SymKind.Field) return true;
        return s.Kind == SymKind.Property && !s.IsCustomProperty;
    }

    // Why a field or a property is not storage this builder reads and writes (IsStorage)
    public static string NotStorage(Symbol? s)
    {
        if (s == null) return "member without a symbol";
        if (s.Kind != SymKind.Field && s.Kind != SymKind.Property) return "member " + s.Kind;
        if (s.IsConst) return "const member";
        if (s.Owner == null) return "member without an owner";
        if (s.Owner.IsInterface) return "property of an interface";
        return "property with an accessor";
    }

    // A property whose accessors are methods of a class or an interface the program declares
    public static bool IsAccessed(Symbol? s)
    {
        if (s == null || s.Kind != SymKind.Property || s.IsConst || s.Builtin != "" || !s.IsCustomProperty) return false;
        return s.Owner != null;
    }

    // Whether an input of this type has a test in the IL for being of the type target (what IlGen gives one for):
    // a class or an interface (whatever the input: a backend says which inputs it tests); a value type, for an input of that type or a `T?` of it;
    // a string, a bool, a number or an enum, for an object that may hold one; a collection, for an input of that same type (it is one when it is not null)
    public static bool IsTested(TypeSym input, TypeSym target)
    {
        if (!IsPlain(input) || !IsPlain(target)) return false;
        if (IsObject(target)) return true;
        // `is T?` tests what `is T` tests
        if (IsNullable(target)) target = target.Elem;
        if (target.IsValueType && (input.Canon == target.Canon || IsNullable(input) && input.Elem.Canon == target.Canon)) return true;
        // A char has no test: the IL does not tell a char in a box from another number
        if (target.Kind == TypeKind.String || target.Kind == TypeKind.Bool || target.Kind == TypeKind.Enum || IsInteger(target) && target.Kind != TypeKind.Char || IsFloat(target)) return true;
        if (IsTypedCollection(target)) return true;
        if (IsCollection(target)) return input.Canon == target.Canon;
        return false;
    }

    /// <summary>型 type の pattern の変数が、型 input の入力から値を受け取れるか。値型の変数は、その型か、その型の `T?` の入力からだけ受け取る (IL は object から値を取り出せない)。</summary>
    public static bool TakesValue(TypeSym input, TypeSym type)
    {
        return !type.IsValueType || input.Canon == type.Canon || IsNullable(input) && input.Elem.Canon == type.Canon;
    }

    /// <summary>型の default の値。この builder が扱わない型なら null。</summary>
    public static BoundExpr? DefaultFor(TypeSym type, int origin)
    {
        if (!IsPlain(type)) return null;
        switch (type.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Char:
            case TypeKind.Byte:
            case TypeKind.UInt:
            case TypeKind.Short:
            case TypeKind.Enum:
                return new BoundConst(ConstValue.OfInt(0), type, origin);
            case TypeKind.Float:
            case TypeKind.Double:
                return new BoundConst(ConstValue.OfFloat(0f), type, origin);
            case TypeKind.Bool:
                return new BoundConst(ConstValue.OfBool(false), type, origin);
            case TypeKind.TypeParam:
            case TypeKind.Utf8Bytes:
            case TypeKind.Struct:
            case TypeKind.Tuple:
                return new BoundDefault(type, origin);
        }
        if (IsReference(type) || IsNullable(type)) return new BoundConst(new ConstValue(ConstKind.Null), type, origin);
        return null;
    }

    // Types whose `++` is the 32 bit signed addition with nothing after it (int, char, an enum of int; T? is not included)
    public static bool IncrementsAsInt32(TypeSym? t)
    {
        if (t == null) return false;
        if (t.Kind == TypeKind.Int || t.Kind == TypeKind.Char) return true;
        if (t.Kind != TypeKind.Enum || t.Decl == null) return false;
        return t.Decl.EnumBase == null || t.Decl.EnumBase.Kind == TypeKind.Int;
    }

    // Types whose IL value is an int (int, char, enum; T? is not included)
    public static bool IsIntValueType(TypeSym? t)
    {
        return t != null && (t.Kind == TypeKind.Int || t.Kind == TypeKind.Char || t.Kind == TypeKind.Enum);
    }

    // The ToString() a class or a struct of the program declares, or null
    public static Symbol? ToStringOf(TypeSym t)
    {
        if (t.Decl == null || t.Decl.IsRef || t.Kind != TypeKind.Class && t.Kind != TypeKind.Struct) return null;
        Symbol? method = null;
        var named = t.Decl.Lookup("ToString");
        if (named != null)
        {
            foreach (var c in named)
            {
                if (c.Kind == SymKind.Method && c.ParamCount == 0 && !c.IsStatic) method = c;
            }
        }
        return method;
    }
}
