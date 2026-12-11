using System.Collections.Generic;

namespace Tcs;

/// <summary>組み込みの呼び出し (`IlCall`) の一覧と、それぞれが受ける引数。IL が持つ callee はここにある名前だけで、backend はこの形の呼び出しだけを受け取る。
/// 引数は空白で区切った語で書く。`?` の後ろの引数は省ける。`...` の後ろの語は 0 個以上の引数。`|` はどれか。</summary>
public static class IlBuiltins
{
    // int: an integer type. num: an integer type or float. text: what is written as text (int, float, bool, string, char).
    // seq: a List, an array, or the Keys or the Values of a Dictionary. fn: a delegate. any: any value.
    // elem: a place of the element type of the first argument. key, value: a place of the key type and of the value type of the first argument (a Dictionary).
    // same: the type of the first argument. intlit, stringlit: a literal, which the backend reads when it compiles
    private static Dictionary<string, string>? _table;

    private static Dictionary<string, string> Table()
    {
        if (_table != null) return _table;
        var table = new Dictionary<string, string>();
        Add(table, "Char.ConvertFromUtf32", "int");
        Add(table, "Char.IsDigit", "char");
        Add(table, "Char.IsLetter", "char");
        Add(table, "Char.IsLetterOrDigit", "char");
        Add(table, "Char.IsLower", "char");
        Add(table, "Char.IsUpper", "char");
        Add(table, "Char.IsWhiteSpace", "char");
        Add(table, "Char.ToLower", "char");
        Add(table, "Char.ToUpper", "char");
        Add(table, "Dict.Add", "dict key value");
        Add(table, "Dict.Clear", "dict");
        Add(table, "Dict.ContainsKey", "dict key");
        Add(table, "Dict.Count", "dict");
        Add(table, "Dict.Keys", "dict");
        Add(table, "Dict.Remove", "dict key");
        Add(table, "Dict.TryGet", "dict key value");
        Add(table, "Dict.Values", "dict");
        Add(table, "List.Add", "list elem");
        Add(table, "List.Clear", "list");
        Add(table, "List.Contains", "seq elem");
        Add(table, "List.Copy", "seq");
        Add(table, "List.FindIndex", "seq fn");
        Add(table, "List.GetRange", "list int int");
        Add(table, "List.IndexOf", "seq elem");
        Add(table, "List.Insert", "list int elem");
        Add(table, "List.Remove", "list elem");
        Add(table, "List.RemoveAll", "list fn");
        Add(table, "List.RemoveAt", "list int");
        Add(table, "List.Reverse", "list");
        Add(table, "List.Sort", "list ? fn");
        Add(table, "Math.Abs", "num");
        Add(table, "Math.Atan2", "float float");
        Add(table, "Math.Ceil", "float");
        Add(table, "Math.Ceiling", "float");
        Add(table, "Math.Clamp", "num same same");
        Add(table, "Math.CompareTo", "num same");
        Add(table, "Math.Cos", "float");
        Add(table, "Math.Exp", "float");
        Add(table, "Math.Floor", "float");
        Add(table, "Math.Log", "float ? float");
        Add(table, "Math.Max", "num same");
        Add(table, "Math.Min", "num same");
        Add(table, "Math.Pow", "float float");
        Add(table, "Math.Round", "float ? int");
        Add(table, "Math.Sign", "num");
        Add(table, "Math.Sin", "float");
        Add(table, "Math.Sqrt", "float");
        Add(table, "Math.Tan", "float");
        Add(table, "Math.TryParseFloat", "string float");
        Add(table, "Math.TryParseInt", "string int");
        Add(table, "String.Align", "string intlit");
        Add(table, "String.CompareOrdinal", "string string");
        Add(table, "String.Contains", "string string");
        Add(table, "String.EndsWith", "string string");
        Add(table, "String.FormatEnum", "enum|nullable stringlit stringlit");
        Add(table, "String.FormatFloat", "float|nullable string");
        Add(table, "String.FormatInt", "int|nullable string");
        Add(table, "String.IsNullOrEmpty", "string");
        Add(table, "String.JoinArgs", "string ... string");
        Add(table, "String.JoinBool", "string seq");
        Add(table, "String.JoinChar", "string seq");
        Add(table, "String.JoinEnum", "string seq stringlit");
        Add(table, "String.JoinFloat", "string seq");
        Add(table, "String.JoinInt", "string seq");
        Add(table, "String.JoinOther", "string seq string");
        Add(table, "String.JoinString", "string seq");
        Add(table, "String.Replace", "string string string");
        Add(table, "String.Split", "string ? string");
        Add(table, "String.StartsWith", "string string");
        Add(table, "String.ToLower", "string");
        Add(table, "String.ToUpper", "string");
        Add(table, "String.Trim", "string");
        Add(table, "TcsHashSet.Add", "set elem");
        Add(table, "TcsHashSet.Clear", "set");
        Add(table, "TcsHashSet.Contains", "set elem");
        Add(table, "TcsHashSet.Count", "set");
        Add(table, "TcsHashSet.Remove", "set elem");
        Add(table, "TcsHashSet.ToList", "set");
        Add(table, "TcsQueue.Clear", "queue");
        Add(table, "TcsQueue.Contains", "queue elem");
        Add(table, "TcsQueue.Count", "queue");
        Add(table, "TcsQueue.Dequeue", "queue");
        Add(table, "TcsQueue.Enqueue", "queue elem");
        Add(table, "TcsQueue.Peek", "queue");
        Add(table, "TcsQueue.ToList", "queue");
        Add(table, "TinySystem.Random.Seed", "int");
        Add(table, "TinySystem.Random.Shared", "");
        Add(table, "TinySystem.Utf8.At", "utf8 int");
        Add(table, "TinySystem.Utf8.Default", "");
        Add(table, "TinySystem.Utf8.New", "string");
        Add(table, "TinySystem.Utf8.RuneCount", "string");
        Add(table, "TinySystem.Utf8.RuneSubstring", "string int int");
        Add(table, "TinySystem.Utf8.Slice", "utf8 int int");
        Add(table, "TinySystem.Utf8.ToString", "utf8");
        Add(table, "__tcs_bstr", "bool");
        Add(table, "__tcs_cadd", "int int");
        Add(table, "__tcs_char", "int");
        Add(table, "__tcs_cmul", "int int");
        Add(table, "__tcs_cneg", "int");
        Add(table, "__tcs_cstr", "char");
        Add(table, "__tcs_csub", "int int");
        Add(table, "__tcs_dv", "any");
        Add(table, "__tcs_etd", "string");
        Add(table, "__tcs_fmod", "float float");
        Add(table, "__tcs_fparse", "string");
        Add(table, "__tcs_fstr", "float");
        Add(table, "__tcs_gc_collect", "");
        Add(table, "__tcs_getenv", "string");
        Add(table, "__tcs_idiv", "int int");
        Add(table, "__tcs_iparse", "string");
        Add(table, "__tcs_irem", "int int");
        Add(table, "__tcs_lower", "string");
        Add(table, "__tcs_nomatch", "");
        Add(table, "__tcs_nstr", "any");
        Add(table, "__tcs_nt", "any");
        Add(table, "__tcs_refeq", "any any");
        Add(table, "__tcs_str", "int|string");
        Add(table, "__tcs_tc", "any any");
        Add(table, "__tcs_trunc", "float");
        Add(table, "__tcs_tstr", "any any");
        Add(table, "__tcs_upper", "string");
        Add(table, "__tcs_write", "text");
        Add(table, "__tcs_writeline", "? text");
        _table = table;
        return table;
    }

    private static void Add(Dictionary<string, string> table, string callee, string signature)
    {
        table[callee] = signature;
    }

    // A call through the facade (`using TinySystem;`) has the same callee under "TinySystem."
    private static string Normalize(string callee)
    {
        if (callee.StartsWith("TinySystem.Math.") || callee.StartsWith("TinySystem.List.") || callee.StartsWith("TinySystem.Dict.") || callee.StartsWith("TinySystem.String."))
            return Strings.From(callee, Strings.ByteLength("TinySystem."));
        return callee;
    }

    /// <summary>callee がこの一覧にあるか。</summary>
    public static bool Has(string callee) => Table().ContainsKey(Normalize(callee));

    /// <summary>呼び出しが一覧の形に合わない所の説明。合えば null。</summary>
    public static string? Rule(IlCall call)
    {
        string name = Normalize(call.Callee);
        if (!Table().ContainsKey(name)) return "callee " + call.Callee + " is not a built-in";
        string signature = Table()[name];
        var words = signature == "" ? new List<string>() : new List<string>(signature.Split(' '));
        int at = 0;
        bool optional = false;
        for (int w = 0; w < words.Count; w++)
        {
            string word = words[w];
            if (word == "?")
            {
                optional = true;
                continue;
            }
            if (word == "...")
            {
                string each = words[w + 1];
                while (at < call.Args.Count)
                {
                    if (!Takes(each, call.Args, at)) return Wrong(call, at, each);
                    at++;
                }
                break;
            }
            if (at >= call.Args.Count)
            {
                if (optional) break;
                return call.Callee + " takes (" + signature + "), given " + call.Args.Count + " arguments";
            }
            if (!Takes(word, call.Args, at)) return Wrong(call, at, word);
            at++;
        }
        if (at < call.Args.Count) return call.Callee + " takes (" + signature + "), given " + call.Args.Count + " arguments";
        return null;
    }

    /// <summary>組み込みの呼び出し call の index 番目の引数が、呼ばれる関数 (`fn`) か。</summary>
    public static bool TakesFunction(IlCall call, int index)
    {
        return TakesFunction(call.Callee, index);
    }

    /// <summary>組み込み callee の index 番目の引数 (受け手があれば受け手が 0 番目) が、呼ばれる関数 (`fn`) か。</summary>
    public static bool TakesFunction(string callee, int index)
    {
        string name = Normalize(callee);
        if (!Table().ContainsKey(name)) return false;
        string signature = Table()[name];
        if (signature == "") return false;
        int at = 0;
        foreach (var word in signature.Split(' '))
        {
            if (word == "?") continue;
            // What follows `...` is not a function in any built-in
            if (word == "...") return false;
            if (at == index) return word == "fn";
            at++;
        }
        return false;
    }

    private static string Wrong(IlCall call, int at, string kind)
    {
        var given = call.Args[at].Ty;
        return "argument " + at + " of " + call.Callee + " is " + (given == null ? "null" : given.Text) + ", not " + kind;
    }

    private static bool Takes(string kinds, List<IlExpr> args, int at)
    {
        foreach (var kind in kinds.Split('|'))
        {
            if (TakesOne(kind, args, at)) return true;
        }
        return false;
    }

    private static bool TakesOne(string kind, List<IlExpr> args, int at)
    {
        var arg = args[at];
        if (kind == "any") return true;
        if (kind == "intlit") return arg is IlLit number && number.Kind == IlLitKind.Int;
        if (kind == "stringlit") return arg is IlLit text && text.Kind == IlLitKind.String;
        // A function a built-in calls is checked for null where it is given (IlNullChecks)
        if (kind == "fn") return !IlNullChecks.CallNeedsCheck(arg) && (arg.Ty == null || Plain(arg.Ty).Kind == IlTypeKind.Func);
        if (kind == "elem" || kind == "key" || kind == "value")
        {
            var owner = args[0].Ty;
            if (owner == null) return false;
            owner = Plain(owner);
            int part = kind == "value" ? 1 : 0;
            return part < owner.Args.Count && IlTypeCheck.PlaceRule(owner.Args[part], arg) == null;
        }
        // null goes where a reference or a `T?` goes
        if (arg.Ty == null) return kind != "int" && kind != "float" && kind != "bool" && kind != "char" && kind != "num" && kind != "text";
        var t = Plain(arg.Ty);
        switch (kind)
        {
            case "int": return t.IsInteger;
            case "float": return t.Kind == IlTypeKind.Float;
            case "num": return t.IsInteger || t.Kind == IlTypeKind.Float;
            case "bool": return t.Kind == IlTypeKind.Bool;
            case "char": return t.Kind == IlTypeKind.Char;
            case "string": return t.Kind == IlTypeKind.String;
            case "text": return t.IsInteger || t.Kind == IlTypeKind.Float || t.Kind == IlTypeKind.Bool || t.Kind == IlTypeKind.String;
            case "list": return t.Kind == IlTypeKind.List;
            case "seq": return t.Kind == IlTypeKind.List || t.Kind == IlTypeKind.Array || t.Kind == IlTypeKind.DictKeys || t.Kind == IlTypeKind.DictValues;
            case "dict": return t.Kind == IlTypeKind.Dict;
            case "set": return t.Kind == IlTypeKind.HashSet;
            case "queue": return t.Kind == IlTypeKind.Queue;
            case "utf8": return t.Kind == IlTypeKind.Utf8Bytes;
            case "nullable": return t.IsNullableValue;
            // An enum of the host (a --ref type) is looked up by name
            case "enum": return t.Kind == IlTypeKind.Enum;
            case "same": return args[0].Ty != null && IlTypeCheck.Same(args[0].Ty!, arg.Ty);
        }
        return false;
    }

    // `T?` of a reference type is the same type as `T`
    private static IlType Plain(IlType t) => t.IsAnnotation ? t.Elem : t;
}
