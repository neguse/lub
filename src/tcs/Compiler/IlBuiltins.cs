using System.Collections.Generic;

namespace Tcs;

/// <summary>組み込みの呼び出し (`IlCall`) の一覧と、それぞれが受ける引数。IL が持つ callee はここにある名前だけで、backend はこの形の呼び出しだけを受け取る。
/// 引数は空白で区切った語で書く。`?` の後ろの引数は省ける。`...` の後ろの語は 0 個以上の引数。`|` はどれか。</summary>
public static class IlBuiltins
{
    /// <summary>IL が呼び出しでなく、受け手の値についての式になる組み込みの method か (`x.GetValueOrDefault()`)。</summary>
    public static bool IsExpression(Symbol m)
    {
        return m.Builtin == "Nullable.GetValueOrDefault" || m.Builtin == "Nullable.GetValueOrDefaultValue";
    }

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
        Add(table, "__tcs_refeq", "any any");
        Add(table, "__tcs_str", "int|string");
        Add(table, "__tcs_trunc", "float");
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
        // A function a built-in calls is checked for null where it is given
        if (kind == "fn") return !IlTypeCheck.CallNeedsCheck(arg) && (arg.Ty == null || Plain(arg.Ty).Kind == IlTypeKind.Func);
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

    // ---- The built-in members of the language, as runtime functions ----

    /// <summary>組み込みの method m を呼ぶ runtime の関数の名前。bound tree が呼ばない method は ""。IL は、受け手 (あれば) と引数をそのまま並べた、その関数の呼び出し 1 つになる。
    /// 関数は null の受け手を自分で見つける (il-spec §9)。string の method の char の引数は bound tree で 1 文字の string なので、string を受ける関数になる。
    /// static の method は型の名前で呼ぶもの (`Math.Abs`、`char.IsDigit`) で、TinySystem の facade のものではない。</summary>
    public static string Callee(Symbol m)
    {
        switch (m.Builtin)
        {
            case "List.Add":
            case "List.RemoveAt":
            case "List.Clear":
            case "List.Sort":
            case "List.Contains":
            case "List.IndexOf":
            case "List.Remove":
            case "List.FindIndex":
            case "List.RemoveAll":
            case "List.Insert":
            case "List.GetRange":
            case "Dict.Add":
            case "Dict.Clear":
            case "Dict.ContainsKey":
            case "Dict.Remove":
            case "String.Trim":
            case "String.Contains":
            case "String.Replace":
            case "String.Split":
            case "String.StartsWith":
            case "String.EndsWith":
                return m.Builtin;
            // `s.Split()` splits at white space
            case "String.SplitWhite":
                return "String.Split";
            case "Queue.Contains":
            case "Queue.Enqueue":
            case "Queue.Dequeue":
            case "Queue.Clear":
                return "TcsQueue." + m.Name;
            case "HashSet.Add":
            case "HashSet.Remove":
            case "HashSet.Contains":
            case "HashSet.Clear":
                return "TcsHashSet." + m.Name;
            // TinySystem.Text methods are calls to the runtime's TinySystem.Utf8
            case "Runes.RuneCount":
            case "Runes.RuneSubstring":
            case "Utf8.Slice":
            case "Utf8.ToString":
                return "TinySystem.Utf8." + m.Name;
            case "String.ToUpper":
                return "__tcs_upper";
            case "String.ToLower":
                return "__tcs_lower";
            case "Queue.Peek": return "TcsQueue.Peek";
            case "String.ContainsChar": return "String.Contains";
            case "String.ReplaceChar": return "String.Replace";
            case "String.SplitChar": return "String.Split";
            case "String.StartsWithChar": return "String.StartsWith";
            case "String.EndsWithChar": return "String.EndsWith";
            case "Console.WriteLine": return "__tcs_writeline";
            case "Console.Write": return "__tcs_write";
            case "Environment.GetEnvironmentVariable": return "__tcs_getenv";
            case "String.IsNullOrEmpty":
            case "String.CompareOrdinal":
                return m.Builtin;
            case "Int.Parse": return "__tcs_iparse";
            case "Float.Parse": return "__tcs_fparse";
            case "Runes.RuneCountStatic":
            case "Runes.RuneSubstringStatic":
                return "TinySystem.Utf8." + m.Name;
            case "Math.Abs":
            case "Math.Min":
            case "Math.Max":
            case "Math.Atan2":
            case "Math.Clamp":
            case "Math.Pow":
            case "Math.Sign":
            case "Math.CompareTo":
                return m.Builtin;
            case "Random.Seed": return "TinySystem.Random." + m.Name;
            case "GC.Collect": return "__tcs_gc_collect";
        }
        if (!m.IsStatic) return "";
        if (m.Builtin.StartsWith("Char.")) return "Char." + m.Name;
        if (m.Builtin.StartsWith("Math.")) return "Math." + (m.Name == "Ceiling" ? "Ceil" : m.Name);
        return "";
    }

    /// <summary>out の引数で 2 つめの値を返す組み込みの method (Dictionary.TryGetValue、int.TryParse、float.TryParse) が呼ぶ、両方の値を返す runtime の関数の名前。ほかの method は ""。</summary>
    public static string OutCallee(Symbol m)
    {
        switch (m.Builtin)
        {
            case "Dict.TryGetValue": return "Dict.TryGet";
            case "Int.TryParse": return "Math.TryParseInt";
            case "Float.TryParse": return "Math.TryParseFloat";
        }
        return "";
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
        return IlTypes.ElementOf(values);
    }

    /// <summary>要素の型ごとの `String.Join*` の callee の接尾辞。文字列にできない要素は null。</summary>
    public static string? JoinKind(TypeSym elem)
    {
        if (IlTypes.IsNullableValueType(elem)) return null;
        if (elem.Kind == TypeKind.String) return "String";
        if (IlTypes.IsChar(elem)) return "Char";
        if (elem.Kind == TypeKind.Bool) return "Bool";
        if (IlTypes.IsFloating(elem)) return "Float";
        // An enum whose names are not written (IlNames.EnumTypeRef) is its number
        if (IlTypes.IsIntegral(elem) || elem.Kind == TypeKind.Enum) return "Int";
        return null;
    }

    /// <summary>数 (と `T?`) の標準の書式 format が `String.FormatFloat` / `String.FormatInt` に渡す spec (il-spec §13)。その型の標準の書式でなければ null。
    /// 精度は 9 桁までの数で、`G03` は `G3` と同じなので数として渡す。R は G と同じで、float の R は精度を使わない。</summary>
    public static string? NumberFormatSpec(TypeSym? type, string format)
    {
        bool isFloat = IlTypes.IsFloating(type);
        var u = new TinySystem.Text.Utf8Bytes(format);
        int n = u.Length;
        if ((!isFloat && !IlTypes.IsIntegral(type)) || n == 0 || n > 10) return null;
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
