using System.Collections.Generic;

namespace Tcs;

/// <summary>export した program の IL の全体を辿る。</summary>
public static class IlProgram
{
    /// <summary>すべての本体 (method と constructor の本体、field の初期値、引数の既定値、base の constructor への引数) を m で写し替える。</summary>
    public static void Map(ExportResult program, IlMap m)
    {
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) Field(f, m);
            foreach (var method in c.Methods) Method(method, m);
            foreach (var ctor in c.Ctors) Ctor(ctor, m);
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) Field(f, m);
            foreach (var f in s.StaticFields) Field(f, m);
            foreach (var method in s.Methods) Method(method, m);
            foreach (var ctor in s.Ctors) Ctor(ctor, m);
        }
    }

    private static void Field(ExField f, IlMap m)
    {
        if (f.Init != null) f.Init = m.Expr(f.Init);
    }

    private static void Method(ExMethod method, IlMap m)
    {
        if (method.Body != null) method.Body = IlTyped.MapBlock(method.Body, m);
        Defaults(method.ParameterDefaults, m);
    }

    private static void Ctor(ExCtor ctor, IlMap m)
    {
        if (ctor.Body != null) ctor.Body = IlTyped.MapBlock(ctor.Body, m);
        for (int i = 0; i < ctor.BaseArgs.Count; i++) ctor.BaseArgs[i] = m.Expr(ctor.BaseArgs[i]);
        Defaults(ctor.ParameterDefaults, m);
    }

    private static void Defaults(List<IlExpr?> defaults, IlMap m)
    {
        for (int i = 0; i < defaults.Count; i++)
        {
            var d = defaults[i];
            if (d != null) defaults[i] = m.Expr(d);
        }
    }
}
