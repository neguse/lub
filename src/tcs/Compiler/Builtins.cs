using System.Collections.Generic;

namespace Tcs;

// Members of the BCL and TinySystem. A member whose call is a runtime operation holds its row of BuiltinTable (Symbol.Row).
// Type parameters are written as the receiver's type arguments (TypeParam Index), and method type arguments as TypeParam with IsMethodParam.
public static class Builtins
{
    private static TypeSym R(TypeTable types, int i) => types.TypeParam(i == 0 ? "T" : "U", i, false, false);

    private static TypeSym M(TypeTable types, int i) => types.TypeParam(i == 0 ? "TResult" : "TKey", i, true, false);

    // Dictionary<K, V>.KeyCollection / ValueCollection
    private static TypeSym Collection(TypeTable types, TypeKind kind, TypeSym key, TypeSym value)
    {
        var args = new List<TypeSym>();
        args.Add(key);
        args.Add(value);
        return types.Collection(kind, args);
    }

    private static TypeSym Fn(TypeTable types, TypeSym a, TypeSym ret)
    {
        var ps = new List<TypeSym>();
        ps.Add(a);
        return types.Delegate(ps, ret);
    }

    private static TypeSym Fn2(TypeTable types, TypeSym a, TypeSym b, TypeSym ret)
    {
        var ps = new List<TypeSym>();
        ps.Add(a);
        ps.Add(b);
        return types.Delegate(ps, ret);
    }

    private static Symbol Method(string name, string id, TypeSym ret, bool isStatic)
    {
        var s = new Symbol(SymKind.Method, name, ret);
        s.Builtin = id;
        s.IsStatic = isStatic;
        s.Params = new List<ParamSym>();
        return s;
    }

    private static Symbol P(Symbol s, string name, TypeSym t)
    {
        s.Params!.Add(new ParamSym(name, t));
        return s;
    }

    private static Symbol POut(Symbol s, string name, TypeSym t)
    {
        var p = new ParamSym(name, t);
        p.IsOut = true;
        s.Params!.Add(p);
        return s;
    }

    private static Symbol Prop(string name, string id, TypeSym t, bool isStatic)
    {
        var s = new Symbol(SymKind.Property, name, t);
        s.Builtin = id;
        s.IsStatic = isStatic;
        s.HasGetter = true;
        return s;
    }

    private static Symbol Const(string name, string id, TypeSym t)
    {
        var s = new Symbol(SymKind.Field, name, t);
        s.Builtin = id;
        s.IsStatic = true;
        s.IsConst = true;
        return s;
    }

    // The values of the constants of the built-in types, by their catalog id. Made once: compiles on other threads read it
    private static readonly Dictionary<string, ConstValue> ConstantsById = ConstantValues();

    private static Dictionary<string, ConstValue> ConstantValues()
    {
        var d = new Dictionary<string, ConstValue>();
        d["Math.PI"] = ConstValue.OfFloat(3.1415927f);
        d["Int.MaxValue"] = ConstValue.OfInt(2147483647);
        d["Int.MinValue"] = ConstValue.OfInt(-2147483647 - 1);
        d["Float.MaxValue"] = ConstValue.OfFloat(float.MaxValue);
        d["Float.MinValue"] = ConstValue.OfFloat(float.MinValue);
        d["Float.PositiveInfinity"] = ConstValue.OfFloat(float.PositiveInfinity);
        d["Float.NegativeInfinity"] = ConstValue.OfFloat(float.NegativeInfinity);
        d["Float.NaN"] = ConstValue.OfFloat(float.NaN);
        d["Float.Epsilon"] = ConstValue.OfFloat(float.Epsilon);
        return d;
    }

    /// <summary>組み込みの型の定数 (catalog の id) の値。定数でない member は null。</summary>
    public static ConstValue? Constant(string id)
    {
        ConstValue? v;
        return ConstantsById.TryGetValue(id, out v) ? v : null;
    }

    // A member whose call is the runtime operation op
    private static void Add(Dictionary<string, List<Symbol>> d, BuiltinOp op, string owner, Symbol s)
    {
        s.Row = BuiltinTable.Row(op);
        Add(d, owner, s);
    }

    private static void Add(Dictionary<string, List<Symbol>> d, string owner, Symbol s)
    {
        string key = owner + "." + s.Name;
        s.BuiltinOwner = owner;
        if (!d.TryGetValue(key, out var list))
        {
            list = new List<Symbol>();
            d[key] = list;
        }
        list.Add(s);
    }

    private static void AddMath(Dictionary<string, List<Symbol>> d, string owner, bool system)
    {
        var I = TypeSym.IntType;
        var F = TypeSym.FloatType;
        var R = system ? TypeSym.DoubleType : TypeSym.FloatType;
        Add(d, BuiltinOp.MathMinInt, owner, P(P(Method("Min", "Math.Min", I, true), "a", I), "b", I));
        Add(d, BuiltinOp.MathMinFloat, owner, P(P(Method("Min", "Math.Min", F, true), "a", F), "b", F));
        Add(d, BuiltinOp.MathMaxInt, owner, P(P(Method("Max", "Math.Max", I, true), "a", I), "b", I));
        Add(d, BuiltinOp.MathMaxFloat, owner, P(P(Method("Max", "Math.Max", F, true), "a", F), "b", F));
        Add(d, BuiltinOp.MathAbsInt, owner, P(Method("Abs", "Math.Abs", I, true), "x", I));
        Add(d, BuiltinOp.MathAbsFloat, owner, P(Method("Abs", "Math.Abs", F, true), "x", F));
        Add(d, BuiltinOp.MathClampInt, owner, P(P(P(Method("Clamp", "Math.Clamp", I, true), "v", I), "min", I), "max", I));
        Add(d, BuiltinOp.MathClampFloat, owner, P(P(P(Method("Clamp", "Math.Clamp", F, true), "v", F), "min", F), "max", F));
        Add(d, BuiltinOp.MathSignInt, owner, P(Method("Sign", "Math.Sign", I, true), "x", I));
        Add(d, BuiltinOp.MathSignFloat, owner, P(Method("Sign", "Math.Sign", I, true), "x", F));
        if (system)
        {
            Add(d, BuiltinOp.MathMinFloat, owner, P(P(Method("Min", "Math.Min", R, true), "a", R), "b", R));
            Add(d, BuiltinOp.MathMaxFloat, owner, P(P(Method("Max", "Math.Max", R, true), "a", R), "b", R));
            Add(d, BuiltinOp.MathAbsFloat, owner, P(Method("Abs", "Math.Abs", R, true), "x", R));
            Add(d, BuiltinOp.MathClampFloat, owner, P(P(P(Method("Clamp", "Math.Clamp", R, true), "v", R), "min", R), "max", R));
            Add(d, BuiltinOp.MathSignFloat, owner, P(Method("Sign", "Math.Sign", I, true), "x", R));
        }
        // Unary functions in System.Math and TinySystem.Math (Asin / Acos / Atan / Log10 / Truncate are missing; TCS1002)
        Add(d, BuiltinOp.MathFloor, owner, P(Method("Floor", "Math.Floor", R, true), "x", R));
        Add(d, BuiltinOp.MathCeiling, owner, P(Method("Ceiling", "Math.Ceiling", R, true), "x", R));
        Add(d, BuiltinOp.MathSqrt, owner, P(Method("Sqrt", "Math.Sqrt", R, true), "x", R));
        Add(d, BuiltinOp.MathSin, owner, P(Method("Sin", "Math.Sin", R, true), "x", R));
        Add(d, BuiltinOp.MathCos, owner, P(Method("Cos", "Math.Cos", R, true), "x", R));
        Add(d, BuiltinOp.MathTan, owner, P(Method("Tan", "Math.Tan", R, true), "x", R));
        Add(d, BuiltinOp.MathExp, owner, P(Method("Exp", "Math.Exp", R, true), "x", R));
        Add(d, BuiltinOp.MathLog, owner, P(Method("Log", "Math.Log", R, true), "x", R));
        Add(d, BuiltinOp.MathRound, owner, P(Method("Round", "Math.Round", R, true), "x", R));
        Add(d, BuiltinOp.MathAtan2, owner, P(P(Method("Atan2", "Math.Atan2", R, true), "y", R), "x", R));
        Add(d, BuiltinOp.MathPow, owner, P(P(Method("Pow", "Math.Pow", R, true), "x", R), "y", R));
        if (!system) Add(d, BuiltinOp.MathCeiling, owner, P(Method("Ceil", "Math.Ceiling", F, true), "x", F));
        Add(d, BuiltinOp.MathRoundDigits, owner, P(P(Method("Round", "Math.RoundDigits", R, true), "x", R), "digits", I));
        Add(d, BuiltinOp.MathLogBase, owner, P(P(Method("Log", "Math.LogBase", R, true), "x", R), "newBase", R));
        // System.Math.PI is a const double and TinySystem.Math.PI a const float. A double is carried as a float, so both hold the float value
        Add(d, owner, Const("PI", "Math.PI", R));
    }

    // The members of the built-in types, by owner key and name, made once per compile (their types are types of the compile)
    private static Dictionary<string, List<Symbol>> Catalog(TypeTable types)
    {
        if (types.Catalog != null) return types.Catalog;
        var d = new Dictionary<string, List<Symbol>>();
        var I = TypeSym.IntType;
        var F = TypeSym.FloatType;
        var B = TypeSym.BoolType;
        var S = TypeSym.StringType;
        var C = TypeSym.CharType;
        var V = TypeSym.VoidType;
        var O = TypeSym.ObjectType;

        // List<T>
        Add(d, "List", Prop("Count", "List.Count", I, false));
        Add(d, BuiltinOp.ListAdd, "List", P(Method("Add", "List.Add", V, false), "item", R(types, 0)));
        Add(d, BuiltinOp.ListInsert, "List", P(P(Method("Insert", "List.Insert", V, false), "index", I), "item", R(types, 0)));
        Add(d, BuiltinOp.ListRemoveAt, "List", P(Method("RemoveAt", "List.RemoveAt", V, false), "index", I));
        Add(d, BuiltinOp.ListRemove, "List", P(Method("Remove", "List.Remove", B, false), "item", R(types, 0)));
        Add(d, BuiltinOp.ListContains, "List", P(Method("Contains", "List.Contains", B, false), "item", R(types, 0)));
        Add(d, BuiltinOp.ListIndexOf, "List", P(Method("IndexOf", "List.IndexOf", I, false), "item", R(types, 0)));
        Add(d, BuiltinOp.ListClear, "List", Method("Clear", "List.Clear", V, false));
        Add(d, BuiltinOp.ListSort, "List", Method("Sort", "List.Sort", V, false));
        Add(d, BuiltinOp.ListSortBy, "List", P(Method("Sort", "List.Sort", V, false), "comparison", Fn2(types, R(types, 0), R(types, 0), I)));
        Add(d, BuiltinOp.ListFindIndex, "List", P(Method("FindIndex", "List.FindIndex", I, false), "match", Fn(types, R(types, 0), B)));
        Add(d, BuiltinOp.ListRemoveAll, "List", P(Method("RemoveAll", "List.RemoveAll", I, false), "match", Fn(types, R(types, 0), B)));
        Add(d, BuiltinOp.ListGetRange, "List", P(P(Method("GetRange", "List.GetRange", types.ListOf(R(types, 0)), false), "index", I), "count", I));

        // Dictionary<K, V>
        Add(d, BuiltinOp.DictCount, "Dictionary", Prop("Count", "Dict.Count", I, false));
        Add(d, BuiltinOp.DictAdd, "Dictionary", P(P(Method("Add", "Dict.Add", V, false), "key", R(types, 0)), "value", R(types, 1)));
        Add(d, BuiltinOp.DictRemove, "Dictionary", P(Method("Remove", "Dict.Remove", B, false), "key", R(types, 0)));
        Add(d, BuiltinOp.DictContainsKey, "Dictionary", P(Method("ContainsKey", "Dict.ContainsKey", B, false), "key", R(types, 0)));
        Add(d, BuiltinOp.DictTryGet, "Dictionary", POut(P(Method("TryGetValue", "Dict.TryGetValue", B, false), "key", R(types, 0)), "value", R(types, 1)));
        Add(d, BuiltinOp.DictClear, "Dictionary", Method("Clear", "Dict.Clear", V, false));
        var keys = Collection(types, TypeKind.KeyCollection, R(types, 0), R(types, 1));
        var values = Collection(types, TypeKind.ValueCollection, R(types, 0), R(types, 1));
        Add(d, BuiltinOp.DictKeys, "Dictionary", Prop("Keys", "Dict.Keys", keys, false));
        Add(d, BuiltinOp.DictValues, "Dictionary", Prop("Values", "Dict.Values", values, false));
        Add(d, "KeyCollection", Prop("Count", "Array.Length", I, false));
        Add(d, "ValueCollection", Prop("Count", "Array.Length", I, false));

        // HashSet<T>
        Add(d, BuiltinOp.HashSetCount, "HashSet", Prop("Count", "HashSet.Count", I, false));
        Add(d, BuiltinOp.HashSetAdd, "HashSet", P(Method("Add", "HashSet.Add", B, false), "item", R(types, 0)));
        Add(d, BuiltinOp.HashSetRemove, "HashSet", P(Method("Remove", "HashSet.Remove", B, false), "item", R(types, 0)));
        Add(d, BuiltinOp.HashSetContains, "HashSet", P(Method("Contains", "HashSet.Contains", B, false), "item", R(types, 0)));
        Add(d, BuiltinOp.HashSetClear, "HashSet", Method("Clear", "HashSet.Clear", V, false));

        // Queue<T>
        Add(d, BuiltinOp.QueueCount, "Queue", Prop("Count", "Queue.Count", I, false));
        Add(d, BuiltinOp.QueueEnqueue, "Queue", P(Method("Enqueue", "Queue.Enqueue", V, false), "item", R(types, 0)));
        Add(d, BuiltinOp.QueueDequeue, "Queue", Method("Dequeue", "Queue.Dequeue", R(types, 0), false));
        Add(d, BuiltinOp.QueuePeek, "Queue", Method("Peek", "Queue.Peek", R(types, 0), false));
        Add(d, BuiltinOp.QueueClear, "Queue", Method("Clear", "Queue.Clear", V, false));
        Add(d, BuiltinOp.QueueContains, "Queue", P(Method("Contains", "Queue.Contains", B, false), "item", R(types, 0)));

        // KeyValuePair<K, V>
        Add(d, "KeyValuePair", Prop("Key", "KVP.Key", R(types, 0), false));
        Add(d, "KeyValuePair", Prop("Value", "KVP.Value", R(types, 1), false));

        // Arrays
        Add(d, "Array", Prop("Length", "Array.Length", I, false));

        // string
        Add(d, BuiltinOp.StringContains, "string", P(Method("Contains", "String.Contains", B, false), "value", S));
        Add(d, BuiltinOp.StringContains, "string", P(Method("Contains", "String.ContainsChar", B, false), "value", C));
        Add(d, BuiltinOp.StringStartsWith, "string", P(Method("StartsWith", "String.StartsWith", B, false), "value", S));
        Add(d, BuiltinOp.StringStartsWith, "string", P(Method("StartsWith", "String.StartsWithChar", B, false), "value", C));
        Add(d, BuiltinOp.StringEndsWith, "string", P(Method("EndsWith", "String.EndsWith", B, false), "value", S));
        Add(d, BuiltinOp.StringEndsWith, "string", P(Method("EndsWith", "String.EndsWithChar", B, false), "value", C));
        Add(d, BuiltinOp.StringReplace, "string", P(P(Method("Replace", "String.Replace", S, false), "oldValue", S), "newValue", S));
        Add(d, BuiltinOp.StringReplace, "string", P(P(Method("Replace", "String.ReplaceChar", S, false), "oldChar", C), "newChar", C));
        Add(d, BuiltinOp.StringSplit, "string", P(Method("Split", "String.SplitChar", types.ArrayOf(S), false), "separator", C));
        Add(d, BuiltinOp.StringSplit, "string", P(Method("Split", "String.Split", types.ArrayOf(S), false), "separator", S));
        Add(d, BuiltinOp.StringSplitWhite, "string", Method("Split", "String.SplitWhite", types.ArrayOf(S), false));
        Add(d, BuiltinOp.StringTrim, "string", Method("Trim", "String.Trim", S, false));
        Add(d, BuiltinOp.StringToUpper, "string", Method("ToUpper", "String.ToUpper", S, false));
        Add(d, BuiltinOp.StringToLower, "string", Method("ToLower", "String.ToLower", S, false));
        Add(d, "string", Method("ToString", "String.ToString", S, false));
        Add(d, "string", Method("EnumerateRunes", "String.EnumerateRunes", types.ListOf(TypeSym.RuneType), false));
        Add(d, BuiltinOp.RuneCount, "string", Method("RuneCount", "Runes.RuneCount", I, false));
        Add(d, BuiltinOp.RuneSubstring, "string", P(P(Method("RuneSubstring", "Runes.RuneSubstring", S, false), "start", I), "count", I));
        Add(d, BuiltinOp.JoinString, "string.static", P(P(Method("Join", "String.Join", S, true), "separator", S), "values", types.ListOf(S)));
        Add(d, BuiltinOp.JoinString, "string.static", P(P(Method("Join", "String.Join", S, true), "separator", S), "values", types.ArrayOf(S)));
        Add(d, "string.static", P(P(Method("Join", "String.JoinAny", S, true), "separator", S), "values", types.ListOf(M(types, 0))));
        Add(d, "string.static", P(P(Method("Join", "String.JoinAny", S, true), "separator", S), "values", types.ArrayOf(M(types, 0))));
        // Dictionary Keys / Values (.NET Join(string, IEnumerable<T>); IL passes the value copied into a List)
        Add(d, "string.static", P(P(Method("Join", "String.JoinAny", S, true), "separator", S), "values", Collection(types, TypeKind.KeyCollection, M(types, 0), M(types, 1))));
        Add(d, "string.static", P(P(Method("Join", "String.JoinAny", S, true), "separator", S), "values", Collection(types, TypeKind.ValueCollection, M(types, 0), M(types, 1))));
        var join3 = P(P(P(Method("Join", "String.JoinArgs", S, true), "separator", S), "a", S), "b", S);
        Add(d, BuiltinOp.JoinArgs, "string.static", join3);
        var join4 = P(P(P(P(Method("Join", "String.JoinArgs", S, true), "separator", S), "a", S), "b", S), "c", S);
        Add(d, BuiltinOp.JoinArgs, "string.static", join4);
        var join5 = P(P(P(P(P(Method("Join", "String.JoinArgs", S, true), "separator", S), "a", S), "b", S), "c", S), "d", S);
        Add(d, BuiltinOp.JoinArgs, "string.static", join5);
        Add(d, BuiltinOp.StringIsNullOrEmpty, "string.static", P(Method("IsNullOrEmpty", "String.IsNullOrEmpty", B, true), "value", S));
        Add(d, BuiltinOp.StringCompareOrdinal, "string.static", P(P(Method("CompareOrdinal", "String.CompareOrdinal", I, true), "a", S), "b", S));

        // int / float / char / bool
        Add(d, BuiltinOp.IntTryParse, "int.static", POut(P(Method("TryParse", "Int.TryParse", B, true), "s", S), "result", I));
        Add(d, BuiltinOp.IntParse, "int.static", P(Method("Parse", "Int.Parse", I, true), "s", S));
        Add(d, BuiltinOp.FloatParse, "float.static", P(Method("Parse", "Float.Parse", F, true), "s", S));
        Add(d, BuiltinOp.GetEnv, "Environment", P(Method("GetEnvironmentVariable", "Environment.GetEnvironmentVariable", S, true), "variable", S));
        // GC.Collect(): collects at this point. Only in the body of the entry method (the binder reports any other place; il-spec §13)
        Add(d, BuiltinOp.GcCollect, "GC", Method("Collect", "GC.Collect", V, true));
        Add(d, "int.static", Const("MaxValue", "Int.MaxValue", I));
        Add(d, "int.static", Const("MinValue", "Int.MinValue", I));
        Add(d, BuiltinOp.FloatTryParse, "float.static", POut(P(Method("TryParse", "Float.TryParse", B, true), "s", S), "result", F));
        Add(d, "float.static", Const("MaxValue", "Float.MaxValue", F));
        Add(d, "float.static", Const("MinValue", "Float.MinValue", F));
        Add(d, "float.static", Const("PositiveInfinity", "Float.PositiveInfinity", F));
        Add(d, "float.static", Const("NegativeInfinity", "Float.NegativeInfinity", F));
        Add(d, "float.static", Const("NaN", "Float.NaN", F));
        Add(d, "float.static", Const("Epsilon", "Float.Epsilon", F));
        Add(d, BuiltinOp.CharIsDigit, "char.static", P(Method("IsDigit", "Char.IsDigit", B, true), "c", C));
        Add(d, BuiltinOp.CharIsLetter, "char.static", P(Method("IsLetter", "Char.IsLetter", B, true), "c", C));
        Add(d, BuiltinOp.CharIsLetterOrDigit, "char.static", P(Method("IsLetterOrDigit", "Char.IsLetterOrDigit", B, true), "c", C));
        Add(d, BuiltinOp.CharIsWhiteSpace, "char.static", P(Method("IsWhiteSpace", "Char.IsWhiteSpace", B, true), "c", C));
        Add(d, BuiltinOp.CharIsUpper, "char.static", P(Method("IsUpper", "Char.IsUpper", B, true), "c", C));
        Add(d, BuiltinOp.CharIsLower, "char.static", P(Method("IsLower", "Char.IsLower", B, true), "c", C));
        Add(d, BuiltinOp.CharToUpper, "char.static", P(Method("ToUpper", "Char.ToUpper", C, true), "c", C));
        Add(d, BuiltinOp.CharToLower, "char.static", P(Method("ToLower", "Char.ToLower", C, true), "c", C));
        Add(d, BuiltinOp.CharConvertFromUtf32, "char.static", P(Method("ConvertFromUtf32", "Char.ConvertFromUtf32", S, true), "utf32", I));
        Add(d, "int", Method("ToString", "Int.ToString", S, false));
        Add(d, "int", P(Method("ToString", "Int.ToStringFormat", S, false), "format", S));
        Add(d, BuiltinOp.CompareInt, "int", P(Method("CompareTo", "Math.CompareTo", I, false), "value", I));
        Add(d, "float", Method("ToString", "Float.ToString", S, false));
        Add(d, "float", P(Method("ToString", "Float.ToStringFormat", S, false), "format", S));
        Add(d, BuiltinOp.CompareFloat, "float", P(Method("CompareTo", "Math.CompareTo", I, false), "value", F));
        Add(d, "bool", Method("ToString", "Bool.ToString", S, false));
        Add(d, "char", Method("ToString", "Char.ToString", S, false));
        Add(d, "object", Method("ToString", "Object.ToString", S, false));
        Add(d, "enum", Method("ToString", "Enum.ToString", S, false));
        Add(d, "enum", P(Method("ToString", "Enum.ToStringFormat", S, false), "format", S));
        Add(d, "Rune", Prop("Value", "Rune.Value", I, false));
        Add(d, "Rune", Method("ToString", "Rune.ToString", S, false));
        Add(d, BuiltinOp.RuneCount, "Runes", P(Method("RuneCount", "Runes.RuneCountStatic", I, true), "s", S));
        Add(d, BuiltinOp.RuneSubstring, "Runes", P(P(P(Method("RuneSubstring", "Runes.RuneSubstringStatic", S, true), "s", S), "start", I), "count", I));
        // Random (System.Random and TinySystem.Random; the VM and C use the runtime Random)
        var RT = TypeSym.RandomType;
        Add(d, BuiltinOp.RandomNext, "Random", Method("Next", "Random.Next", I, false));
        Add(d, BuiltinOp.RandomNext, "Random", P(Method("Next", "Random.Next", I, false), "max", I));
        Add(d, BuiltinOp.RandomNext, "Random", P(P(Method("Next", "Random.Next", I, false), "min", I), "max", I));
        Add(d, BuiltinOp.RandomNextFloat, "Random", Method("NextFloat", "Random.NextFloat", F, false));
        Add(d, BuiltinOp.RandomNextFloat, "Random", Method("NextSingle", "Random.NextFloat", F, false));
        Add(d, BuiltinOp.RandomRange, "Random", P(P(Method("Range", "Random.Range", I, false), "min", I), "max", I));
        Add(d, BuiltinOp.RandomShared, "Random.static", Prop("Shared", "Random.Shared", RT, true));
        Add(d, BuiltinOp.RandomSeed, "Random.static", P(Method("Seed", "Random.Seed", V, true), "seed", I));

        // System.Math has double functions, as in C# (Min / Max / Abs / Clamp / Sign have int / float / double overloads).
        // TinySystem.Math (facade) and MathF have float signatures
        AddMath(d, "Math", true);
        AddMath(d, "TinySystem.Math", false);

        // TinySystem.List (static facade for List<T> operations)
        Add(d, BuiltinOp.ListSort, "TinySystem.List", P(Method("Sort", "List.SortStatic", V, true), "list", types.ListOf(M(types, 0))));
        Add(d, BuiltinOp.ListAdd, "TinySystem.List", P(P(Method("Add", "List.AddStatic", V, true), "list", types.ListOf(M(types, 0))), "item", M(types, 0)));
        Add(d, "TinySystem.List", P(Method("Count", "List.CountStatic", I, true), "list", types.ListOf(M(types, 0))));
        Add(d, BuiltinOp.ListContains, "TinySystem.List", P(P(Method("Contains", "List.ContainsStatic", B, true), "list", types.ListOf(M(types, 0))), "item", M(types, 0)));
        Add(d, BuiltinOp.ListIndexOf, "TinySystem.List", P(P(Method("IndexOf", "List.IndexOfStatic", I, true), "list", types.ListOf(M(types, 0))), "item", M(types, 0)));
        Add(d, BuiltinOp.ListRemove, "TinySystem.List", P(P(Method("Remove", "List.RemoveStatic", B, true), "list", types.ListOf(M(types, 0))), "item", M(types, 0)));

        // TinySystem.String (static facade for string operations; TinySystem/RuntimeFacades.cs)
        var TS = "TinySystem.String";
        Add(d, BuiltinOp.StringContains, TS, P(P(Method("Contains", "TinySystem.String.Contains", B, true), "str", S), "substr", S));
        Add(d, BuiltinOp.StringIsNullOrEmpty, TS, P(Method("IsNullOrEmpty", "TinySystem.String.IsNullOrEmpty", B, true), "str", S));
        Add(d, BuiltinOp.JoinString, TS, P(P(Method("Join", "TinySystem.String.Join", S, true), "sep", S), "values", types.ListOf(S)));
        Add(d, BuiltinOp.JoinString, TS, P(P(Method("Join", "TinySystem.String.Join", S, true), "sep", S), "values", types.ArrayOf(S)));
        Add(d, BuiltinOp.JoinArgs, TS, P(P(P(Method("Join", "TinySystem.String.Join", S, true), "sep", S), "a", S), "b", S));
        Add(d, BuiltinOp.JoinArgs, TS, P(P(P(P(Method("Join", "TinySystem.String.Join", S, true), "sep", S), "a", S), "b", S), "c", S));
        Add(d, BuiltinOp.JoinArgs, TS, P(P(P(P(P(Method("Join", "TinySystem.String.Join", S, true), "sep", S), "a", S), "b", S), "c", S), "d", S));
        Add(d, BuiltinOp.StringReplace, TS, P(P(P(Method("Replace", "TinySystem.String.Replace", S, true), "str", S), "old", S), "replacement", S));
        Add(d, BuiltinOp.StringStartsWith, TS, P(P(Method("StartsWith", "TinySystem.String.StartsWith", B, true), "str", S), "prefix", S));
        Add(d, BuiltinOp.StringEndsWith, TS, P(P(Method("EndsWith", "TinySystem.String.EndsWith", B, true), "str", S), "suffix", S));
        Add(d, BuiltinOp.StringTrim, TS, P(Method("Trim", "TinySystem.String.Trim", S, true), "str", S));
        Add(d, BuiltinOp.StringSplit, TS, P(P(Method("Split", "TinySystem.String.Split", types.ListOf(S), true), "str", S), "sep", S));

        // TinySystem.Dict (static facade for Dictionary operations)
        var TD = "TinySystem.Dict";
        var DT = types.DictOf(M(types, 0), M(types, 1));
        Add(d, BuiltinOp.DictAdd, TD, P(P(P(Method("Add", "TinySystem.Dict.Add", V, true), "dict", DT), "key", M(types, 0)), "value", M(types, 1)));
        Add(d, BuiltinOp.DictRemove, TD, P(P(Method("Remove", "TinySystem.Dict.Remove", B, true), "dict", DT), "key", M(types, 0)));
        Add(d, BuiltinOp.DictContainsKey, TD, P(P(Method("ContainsKey", "TinySystem.Dict.ContainsKey", B, true), "dict", DT), "key", M(types, 0)));
        Add(d, BuiltinOp.DictCount, TD, P(Method("Count", "TinySystem.Dict.Count", I, true), "dict", DT));
        Add(d, BuiltinOp.DictKeys, TD, P(Method("Keys", "TinySystem.Dict.Keys", types.ListOf(M(types, 0)), true), "dict", DT));
        Add(d, BuiltinOp.DictValues, TD, P(Method("Values", "TinySystem.Dict.Values", types.ListOf(M(types, 1)), true), "dict", DT));

        // Console
        Add(d, BuiltinOp.WriteLineEmpty, "Console", Method("WriteLine", "Console.WriteLine", V, true));
        Add(d, BuiltinOp.WriteLine, "Console", P(Method("WriteLine", "Console.WriteLine", V, true), "value", O));
        Add(d, BuiltinOp.Write, "Console", P(Method("Write", "Console.Write", V, true), "value", O));

        // Utf8Bytes
        Add(d, "Utf8Bytes", Prop("Length", "Utf8.Length", I, false));
        Add(d, BuiltinOp.Utf8Slice, "Utf8Bytes", P(P(Method("Slice", "Utf8.Slice", TypeSym.Utf8BytesType, false), "start", I), "count", I));
        Add(d, BuiltinOp.Utf8ToString, "Utf8Bytes", Method("ToString", "Utf8.ToString", S, false));

        // Nullable<T>
        Add(d, "Nullable", Prop("HasValue", "Nullable.HasValue", B, false));
        Add(d, "Nullable", Prop("Value", "Nullable.Value", R(types, 0), false));
        Add(d, "Nullable", Method("GetValueOrDefault", "Nullable.GetValueOrDefault", R(types, 0), false));
        Add(d, "Nullable", Method("ToString", "Nullable.ToString", S, false));
        Add(d, "TypeParam", Method("ToString", "TypeParam.ToString", S, false));
        Add(d, "Nullable", P(Method("GetValueOrDefault", "Nullable.GetValueOrDefaultValue", R(types, 0), false), "defaultValue", R(types, 0)));

        // delegate
        Add(d, "Delegate", Method("Invoke", "Delegate.Invoke", V, false));

        types.Catalog = d;
        return d;
    }

    // Determine the table key from the kind of the receiver's type
    public static string? OwnerKey(TypeSym t, bool isStatic)
    {
        switch (t.Kind)
        {
            case TypeKind.List: return "List";
            case TypeKind.Dict: return "Dictionary";
            case TypeKind.HashSet: return "HashSet";
            case TypeKind.Queue: return "Queue";
            case TypeKind.KeyValuePair: return "KeyValuePair";
            case TypeKind.Array: return "Array";
            case TypeKind.KeyCollection: return "KeyCollection";
            case TypeKind.ValueCollection: return "ValueCollection";
            case TypeKind.String: return isStatic ? "string.static" : "string";
            case TypeKind.Int: return isStatic ? "int.static" : "int";
            case TypeKind.Float: return isStatic ? "float.static" : "float";
            case TypeKind.Char: return isStatic ? "char.static" : "char";
            case TypeKind.Byte: return isStatic ? null : "int";
            case TypeKind.Bool: return isStatic ? null : "bool";
            case TypeKind.Object: return isStatic ? null : "object";
            case TypeKind.Enum: return isStatic ? null : "enum";
            case TypeKind.Utf8Bytes: return "Utf8Bytes";
            case TypeKind.Nullable: return "Nullable";
            case TypeKind.Rune: return "Rune";
            // TinySystem facades (TinySystem.String / List / Dict / Math) have their own tables
            case TypeKind.StaticRef: return t.Name;
            case TypeKind.Random: return isStatic ? "Random.static" : "Random";
            case TypeKind.TypeParam: return isStatic ? null : "TypeParam";
            case TypeKind.Delegate: return "Delegate";
        }
        return null;
    }

    // Metadata name of the BCL type corresponding to a built-in table's owner key (null for TinySystem types and anything not in the BCL)
    public static string? BclKey(string? owner)
    {
        switch (owner)
        {
            case "List": return "System.Collections.Generic.List`1";
            case "Dictionary": return "System.Collections.Generic.Dictionary`2";
            case "HashSet": return "System.Collections.Generic.HashSet`1";
            case "Queue": return "System.Collections.Generic.Queue`1";
            case "Array": return "System.Array";
            case "string":
            case "string.static":
                return "System.String";
            case "int":
            case "int.static":
                return "System.Int32";
            case "float":
            case "float.static":
                return "System.Single";
            case "char":
            case "char.static":
                return "System.Char";
            case "enum": return "System.Enum";
            case "Rune": return "System.Text.Rune";
            case "Math": return "System.Math";
            case "MathF": return "System.MathF";
            case "Console": return "System.Console";
            case "Environment": return "System.Environment";
            case "GC": return "System.GC";
        }
        return null;
    }

    // Display name of the type that declares name for BCL type key (for types without a member list, the type's display name; null if none)
    public static string? BclMemberOwner(string key, string name)
    {
        string? owner = BclCatalog.MemberOwner(key, name);
        if (owner != null) return owner;
        if (!BclCatalog.HasMembers(key)) return BclCatalog.TypeDisplay(key);
        return null;
    }

    public static List<Symbol>? Lookup(TypeTable types, TypeSym recv, string name, bool isStatic)
    {
        string? owner = OwnerKey(recv, isStatic);
        if (owner == null) return null;
        var table = Catalog(types);
        if (table.TryGetValue(owner + "." + name, out var list)) return list;
        return null;
    }

    // Built-in static types referenced by name alone (Math, Console, etc.)
    public static TypeSym? StaticType(TypeTable types, string name)
    {
        switch (name)
        {
            case "Math":
                return types.StaticRef("Math");
            case "MathF":
                return types.StaticRef("MathF");
            case "Console":
                return types.StaticRef("Console");
            case "Environment":
                return types.StaticRef("Environment");
            case "GC":
                return types.StaticRef("GC");
            case "Runes":
                return types.StaticRef("Runes");
            case "Char":
                return types.StaticRef("char.static");
            case "String":
                return types.StaticRef("string.static");
            case "Int32":
                return types.StaticRef("int.static");
            case "Single":
                return types.StaticRef("float.static");
        }
        return null;
    }

    /// <summary>IL が呼び出しでなく、受け手の値についての式になる組み込みの method か (`x.GetValueOrDefault()`)。</summary>
    public static bool IsExpression(Symbol m)
    {
        return m.Builtin == "Nullable.GetValueOrDefault" || m.Builtin == "Nullable.GetValueOrDefaultValue";
    }

    /// <summary>out の引数で 2 つめの値を返す組み込みの method か (Dictionary.TryGetValue、int.TryParse、float.TryParse)。その操作は、見つかったかと値の両方を返す。</summary>
    public static bool HasOut(Symbol m)
    {
        if (m.Row == null || m.Params == null) return false;
        foreach (var p in m.Params)
        {
            if (p.IsOut) return true;
        }
        return false;
    }

    /// <summary>要素を比べる操作か (List.Contains、IndexOf、Remove、Queue.Contains)。比べ方の引数 (`eq`) を受け、value semantics の pass がそれを足す。</summary>
    public static bool ComparesElements(BuiltinRow row)
    {
        foreach (var p in row.Params)
        {
            if (p == BuiltinParam.Equality) return true;
        }
        return false;
    }

    /// <summary>string.Join か (どの形でも)。</summary>
    public static bool IsJoin(Symbol m)
    {
        return m.Builtin == "String.Join" || m.Builtin == "String.JoinAny" || m.Builtin == "String.JoinArgs";
    }

    /// <summary>string.Join が受ける値 (List、配列、Dictionary の Keys / Values) の要素の型。</summary>
    public static TypeSym? JoinElement(TypeSym values)
    {
        if (values.Kind == TypeKind.KeyCollection) return values.Arg(0);
        if (values.Kind == TypeKind.ValueCollection) return values.Arg(1);
        return TypeFacts.ElementOf(values);
    }

    /// <summary>string.Join が受ける値 values の要素の型で、文字列にできないもの (できれば null)。type parameter の要素は、閉じた所で決める。</summary>
    public static TypeSym? JoinElementWithoutText(TypeSym values)
    {
        var elem = JoinElement(values);
        if (elem == null || elem.Kind == TypeKind.TypeParam || TypeFacts.EnumTypeRef(elem) != null || JoinRow(elem) != null) return null;
        return elem;
    }

    /// <summary>要素の型が elem の値を string.Join でつなぐ操作 (JoinString、JoinInt など)。文字列にできない要素は null。enum の名前で書く要素 (JoinEnum) はここでは決めない。</summary>
    public static BuiltinRow? JoinRow(TypeSym elem)
    {
        if (TypeFacts.IsNullableValueType(elem)) return null;
        if (elem.Kind == TypeKind.String) return BuiltinTable.Row(BuiltinOp.JoinString);
        if (TypeFacts.IsChar(elem)) return BuiltinTable.Row(BuiltinOp.JoinChar);
        if (elem.Kind == TypeKind.Bool) return BuiltinTable.Row(BuiltinOp.JoinBool);
        if (TypeFacts.IsFloating(elem)) return BuiltinTable.Row(BuiltinOp.JoinFloat);
        // An enum whose names are not written (IlNames.EnumTypeRef) is its number
        if (TypeFacts.IsIntegral(elem) || elem.Kind == TypeKind.Enum) return BuiltinTable.Row(BuiltinOp.JoinInt);
        return null;
    }

    /// <summary>数 (と `T?`) の標準の書式 format が FormatFloat / FormatInt に渡す spec (il-spec §13)。その型の標準の書式でなければ null。
    /// 精度は 9 桁までの数で、`G03` は `G3` と同じなので数として渡す。R は G と同じで、float の R は精度を使わない。</summary>
    public static string? NumberFormatSpec(TypeSym? type, string format)
    {
        bool isFloat = TypeFacts.IsFloating(type);
        var u = new TinySystem.Text.Utf8Bytes(format);
        int n = u.Length;
        if ((!isFloat && !TypeFacts.IsIntegral(type)) || n == 0 || n > 10) return null;
        for (int i = 1; i < n; i++)
        {
            if (u[i] < '0' || u[i] > '9') return null;
        }
        int first = u[0];
        int kind = first == 'R' ? 'G' : first == 'r' ? 'g' : first;
        var kinds = isFloat ? "GgEeFfNn" : "GgEeFfNnDdXx";
        var ku = new TinySystem.Text.Utf8Bytes(kinds);
        bool known = false;
        for (int i = 0; i < ku.Length; i++)
        {
            if (ku[i] == kind) known = true;
        }
        if (!known) return null;
        var kindText = Strings.Prefix(kind == first ? format : (kind == 'G' ? "G" : "g"), 1);
        if (n == 1 || (isFloat && kind != first)) return kindText;
        int digits = 0;
        for (int i = 1; i < n; i++) digits = digits * 10 + (u[i] - '0');
        return kindText + digits;
    }
}
