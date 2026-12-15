using System.Collections.Generic;

namespace Tcs;

// The equality members a record class and a struct have without declaring them: op_Equality(a, b), whether two values have equal members (C# §15.16.4 for a record,
// ValueType.Equals for a struct), and op_Inequality(a, b), whether they are not equal (the negation of op_Equality, which it calls). `==` and `!=` of records and record structs call them (ValueSemantics.cs),
// and so do the members of a type whose members are of those types: no backend decides how two values of a type are compared.
// Each member is compared as EqualityComparer<T>.Default compares it: a float as float.Equals (NaN equals NaN), a string by its text, a `T?` by whether it has a value
// and then by the value, a KeyValuePair by its key and then by its value (ValueType.Equals), a record or a struct by its own equality member, an object or an interface
// by what it is at run time (ObjectEquals), and any other reference by identity. Two records are equal when they are the same object, or neither is null and their
// members are equal (there is no inheritance, so both are of the one class). The bodies are IL in the exit form of order: a call is the whole value of its statement.
public static class Equality
{
    /// <summary>型 self の等価の member の本体。equal なら op_Equality、でなければ op_Inequality (op_Equality の否定)。members は self の値の member を layout の順に。</summary>
    public static IlBlock Body(TypeSym self, List<EqualityMember> members, bool equal, IlNames il)
    {
        var body = new List<IlStat>();
        var compare = new Comparer(body, equal, il, new int[1]);
        var type = il.ValueType(self);
        IlExpr a = new IlVar("a", type, null);
        IlExpr b = new IlVar("b", type, null);
        if (!equal)
        {
            var same = compare.Held(new IlStaticCall(il.Equality(self.Decl!), Two(a, b), IlType.Bool, null), IlType.Bool);
            body.Add(new IlReturn(IlTyping.Un(IlUnOp.Not, same, null), null));
            return new IlBlock(body);
        }
        if (!self.IsValueType)
        {
            // The same object (or both null) is equal; one null is not
            body.Add(compare.Gives(new IlCall(BuiltinOp.RefEq, Two(a, b), IlType.Bool, null), equal));
            body.Add(compare.Gives(IlTyping.Bin(IlBinOp.Or, IlTyping.Bin(IlBinOp.Eq, a, IlLiterals.Null(), null), IlTyping.Bin(IlBinOp.Eq, b, IlLiterals.Null(), null), null), !equal));
        }
        foreach (var m in members)
        {
            var t = il.ValueType(m.Type);
            if (self.IsValueType) compare.Members(new IlField(a, m.Field, t, null), new IlField(b, m.Field, t, null), m.Type);
            else
            {
                // A field of an object is read through its check, which is the read's own: each read is the whole value of its statement
                var x = compare.Held(new IlField(new IlNonNull(a, type, null), m.Field, t, null), t);
                var y = compare.Held(new IlField(new IlNonNull(b, type, null), m.Field, t, null), t);
                compare.Members(x, y, m.Type);
            }
        }
        body.Add(new IlReturn(IlLiterals.Bool(equal), null));
        return new IlBlock(body);
    }

    /// <summary>t の 2 つの値 (parameter の x と y) が等しいかを返す関数の本体: 要素を比べる組み込みの操作が受ける関数 (struct の要素は型の member、`T?` と KeyValuePair の要素はこれ)。</summary>
    public static IlBlock Function(TypeSym t, IlNames il)
    {
        var body = new List<IlStat>();
        var type = il.ValueType(t);
        new Comparer(body, true, il, new int[1]).Members(new IlVar(Names.Temp("x"), type, null), new IlVar(Names.Temp("y"), type, null), t);
        body.Add(new IlReturn(IlLiterals.Bool(true), null));
        return new IlBlock(body);
    }

    private static List<IlExpr> Two(IlExpr a, IlExpr b)
    {
        var r = new List<IlExpr>();
        r.Add(a);
        r.Add(b);
        return r;
    }

    // The statements that compare two values of one type and return (whether they are unequal, for op_Inequality) as soon as they differ
    private sealed class Comparer
    {
        private readonly List<IlStat> _body;
        private readonly bool _equal;
        private readonly IlNames _il;
        // The locals made so far, numbered on in a `T?` the comparer of its value shares
        private int[] _locals;

        public Comparer(List<IlStat> body, bool equal, IlNames il, int[] locals)
        {
            _body = body;
            _equal = equal;
            _il = il;
            _locals = locals;
        }

        // `if (test) return result;`
        public IlStat Gives(IlExpr test, bool result)
        {
            var then = new List<IlStat>();
            then.Add(new IlReturn(IlLiterals.Bool(result), null));
            var arms = new List<IlArm>();
            arms.Add(new IlArm(test, new IlBlock(then)));
            return new IlIf(arms, null, null);
        }

        // A new local that holds value
        public IlExpr Held(IlExpr value, IlType type)
        {
            var name = Names.Temp("q" + _locals[0]);
            _locals[0]++;
            _body.Add(new IlLocal(name, value, type, null));
            return new IlVar(name, type, null);
        }

        // Returns that the values differ when x and y, of the type t, differ
        public void Members(IlExpr x, IlExpr y, TypeSym t)
        {
            if (t.Kind == TypeKind.Nullable && t.Elem.IsValueType)
            {
                // Of two `T?`: whether each has a value, then the values
                _body.Add(Gives(IlTyping.Bin(IlBinOp.Ne, IlTyping.NullableHasValue(x, null), IlTyping.NullableHasValue(y, null), null), !_equal));
                var inner = new List<IlStat>();
                var values = new Comparer(inner, _equal, _il, _locals);
                var held = _il.ValueType(t.Elem);
                values.Members(values.Held(IlTyping.NullableValue(x, null), held), values.Held(IlTyping.NullableValue(y, null), held), t.Elem);
                var arms = new List<IlArm>();
                arms.Add(new IlArm(IlTyping.NullableHasValue(x, null), new IlBlock(inner)));
                _body.Add(new IlIf(arms, null, null));
                return;
            }
            if (t.Kind == TypeKind.KeyValuePair)
            {
                // Of two KeyValuePairs (ValueType.Equals): the keys, then the values
                var key = _il.ValueType(t.Arg(0));
                var value = _il.ValueType(t.Arg(1));
                Members(new IlField(x, _il.PairField(true), key, null), new IlField(y, _il.PairField(true), key, null), t.Arg(0));
                Members(new IlField(x, _il.PairField(false), value, null), new IlField(y, _il.PairField(false), value, null), t.Arg(1));
                return;
            }
            _body.Add(Gives(Differ(x, y, t.WithoutAnnotation()), !_equal));
        }

        // Whether x and y, of the type t, differ
        private IlExpr Differ(IlExpr x, IlExpr y, TypeSym t)
        {
            // A record and a struct compare their own members: the value of the call goes to a local, as the value of a call does
            if (t.Decl != null && (t.Kind == TypeKind.Struct || t.Kind == TypeKind.Tuple || t.Kind == TypeKind.Class && t.Decl.IsRecord))
                return IlTyping.Un(IlUnOp.Not, Held(new IlStaticCall(_il.Equality(t.Decl), Two(x, y), IlType.Bool, null), IlType.Bool), null);
            switch (t.Kind)
            {
                case TypeKind.Float:
                case TypeKind.Double:
                    // float.Equals: equal numbers, or two NaNs
                    return IlTyping.Un(IlUnOp.Not, IlTyping.Bin(IlBinOp.Or, IlTyping.Bin(IlBinOp.Eq, x, y, null),
                        IlTyping.Bin(IlBinOp.And, IlTyping.Bin(IlBinOp.Ne, x, x, null), IlTyping.Bin(IlBinOp.Ne, y, y, null), null), null), null);
                case TypeKind.String:
                    return IlTyping.Bin(IlBinOp.Ne, x, y, null);
                case TypeKind.Object:
                case TypeKind.Interface:
                    return IlTyping.Un(IlUnOp.Not, new IlCall(BuiltinOp.ObjectEquals, Two(x, y), IlType.Bool, null), null);
            }
            if (!t.IsValueType) return IlTyping.Un(IlUnOp.Not, new IlCall(BuiltinOp.RefEq, Two(x, y), IlType.Bool, null), null);
            // A number, a bool, a char, an enum: the same value
            return IlTyping.Bin(IlBinOp.Ne, x, y, null);
        }
    }
}

// A member of a value an equality member compares: the field (an auto property is its field, the parameter of a positional record its property) and its type
public sealed record EqualityMember(EntityId Field, TypeSym Type);
