using System.Collections.Generic;

namespace Tcs;

// The bodies of the program after binding, by the symbol each is the body of: what the binder gives the passes after it, next to the symbol table.
// The constants pass writes the defaults and the values of the const fields; the session adds the result of the bind of each other site (Add)
// A member of a closed generic type, and a closed generic method, has the bodies of the declaration it closes (Declared)
public sealed class Bodies
{
    // The body of a method, of an operator and of a constructor
    public readonly Dictionary<Symbol, BoundBody> Of = new Dictionary<Symbol, BoundBody>();
    // The get accessor and the set (or init) accessor of a property
    public readonly Dictionary<Symbol, BoundBody> Getters = new Dictionary<Symbol, BoundBody>();
    public readonly Dictionary<Symbol, BoundBody> Setters = new Dictionary<Symbol, BoundBody>();
    // The initial value of a field and of an auto property
    public readonly Dictionary<Symbol, BoundBody> Initials = new Dictionary<Symbol, BoundBody>();
    // The default value of a parameter
    public readonly Dictionary<ParamSym, BoundBody> Defaults = new Dictionary<ParamSym, BoundBody>();
    // The locals the parameters of a method, an operator or a constructor are in its body, in order
    public readonly Dictionary<Symbol, List<LocalSym>> Params = new Dictionary<Symbol, List<LocalSym>>();
    // The body of the top-level statements (null: the program has none), the type the entry point they are returns, and the file they are written in
    public BoundBody? TopLevel;
    public TypeSym? TopLevelReturn;
    public SourceFile? TopLevelFile;

    /// <summary>定数の pass が bind した body (parameter の default と const の field の値) を置く。</summary>
    public void AddConstants(Bodies constants)
    {
        foreach (var kv in constants.Defaults) Defaults[kv.Key] = kv.Value;
        foreach (var kv in constants.Initials) Initials[kv.Key] = kv.Value;
    }

    /// <summary>bind した site の body を、その site が何の body かで置く。files は compile の file。</summary>
    public void Add(BodyBind bound, List<SourceFile> files)
    {
        var site = bound.Site;
        var m = site.Member;
        if (bound.Params != null) Params[m!] = bound.Params;
        if (bound.Body == null) return;
        switch (site.Kind)
        {
            case SiteKind.Initial:
            case SiteKind.HostInitial:
                Initials[m!] = bound.Body;
                break;
            case SiteKind.Getter:
                Getters[m!] = bound.Body;
                break;
            case SiteKind.Setter:
                Setters[m!] = bound.Body;
                break;
            case SiteKind.Method:
            case SiteKind.Ctor:
                Of[m!] = bound.Body;
                break;
            case SiteKind.TopLevel:
                TopLevel = bound.Body;
                TopLevelReturn = bound.Returns;
                TopLevelFile = files[site.File];
                break;
        }
    }

    /// <summary>symbol s が閉じる宣言の symbol (program が宣言した symbol なら s 自身)。</summary>
    public static Symbol Declared(Symbol s)
    {
        while (s.Open != null) s = s.Open;
        return s;
    }

    public BoundBody? Body(Symbol m)
    {
        BoundBody? body;
        return Of.TryGetValue(Declared(m), out body) ? body : null;
    }

    public BoundBody? Getter(Symbol p)
    {
        BoundBody? body;
        return Getters.TryGetValue(Declared(p), out body) ? body : null;
    }

    public BoundBody? Setter(Symbol p)
    {
        BoundBody? body;
        return Setters.TryGetValue(Declared(p), out body) ? body : null;
    }

    public BoundBody? Initial(Symbol f)
    {
        BoundBody? body;
        return Initials.TryGetValue(Declared(f), out body) ? body : null;
    }

    public BoundBody? Default(ParamSym p)
    {
        BoundBody? body;
        return Defaults.TryGetValue(p, out body) ? body : null;
    }
}
