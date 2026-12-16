using System.Collections.Generic;

namespace Tcs;

// The values of the constants the signatures declare (const fields, enum members and the default values of parameters), by their symbol, and the diagnostics of working them out.
// The binder's constants pass (Binder.Constants) makes the table from the tokens of the signatures alone, after Declare and before any body is bound,
// and nothing writes it after that: a body cannot change a constant, and binding a body reads the constants it names here.
// A constant of a built-in type (int.MaxValue) is a row of the catalog, and has its value there (Builtins.Constant)
public sealed class ConstTable
{
    // The value of each constant (null for a const field whose initializer is not constant)
    private readonly Dictionary<Symbol, ConstValue?> _values;
    // The default value of each parameter written with one that has a value: a constant converted to the type of the parameter,
    // or null for the default value of that type (`default`, `new S()`). A default that has no value has an error where it is written, and no entry
    private readonly Dictionary<ParamSym, ConstValue?> _defaults;

    /// <summary>定数を求めたときの診断 (位置は signature の token から)。</summary>
    public readonly List<Remark> Diagnostics;

    // The constants pass holds values and diagnostics while it fills them: the table reads them as they are
    public ConstTable(Dictionary<Symbol, ConstValue?> values, Dictionary<ParamSym, ConstValue?> defaults, List<Remark> diagnostics)
    {
        _values = values;
        _defaults = defaults;
        Diagnostics = diagnostics;
    }

    /// <summary>定数 s の値が決まっているか (閉じた型の member は、それが閉じる宣言の値)。</summary>
    public bool Known(Symbol s) => _values.ContainsKey(Declared(s));

    /// <summary>定数 s の値。閉じた型の member は、それが閉じる宣言の値。値の無い定数は null。</summary>
    public ConstValue? Of(Symbol s)
    {
        ConstValue? v;
        return _values.TryGetValue(Declared(s), out v) ? v : null;
    }

    /// <summary>parameter p に書いた default が値を持つか。</summary>
    public bool HasDefault(ParamSym p) => _defaults.ContainsKey(p);

    /// <summary>parameter p の default の値 (p の型に変換した定数)。null は型の default の値 (`default`、`new S()`)。</summary>
    public ConstValue? Default(ParamSym p)
    {
        ConstValue? v;
        return _defaults.TryGetValue(p, out v) ? v : null;
    }

    private static Symbol Declared(Symbol s)
    {
        while (s.Open != null) s = s.Open;
        return s;
    }
}
