using System.Collections.Generic;

namespace Tcs;

// What lowering one unit gave: a bound body lowered as the body of the function Fn (null: the default value of a parameter), closed with the type arguments of the
// closed type Type and of the closed generic method Method (null: none). It is the IL of the body, the functions lifted out of it in the order lowering made them,
// and the types whose equality member the IL names, in the order it names them (IlNames.Compared). Its positions count tokens from the first token of the body
// (IlPositions), and it names every entity by its identity, so it is the same IL wherever an edit moved the body and whichever compile placed it
public sealed class LoweredUnit
{
    public readonly EntityId? Fn;
    public readonly EntityId? Type;
    public readonly EntityId? Method;
    public readonly IlBlock Block;
    // null for none
    public readonly List<IlLifted>? Lambdas;
    public readonly List<EntityId>? Compared;
    // The compile that last used it (LowerMemo.Begin)
    public int Used;
    // The unit of the same body in another context (another instance), if any
    public LoweredUnit? Next;
    // Whether the checks of the IL (IlTypeCheck, IlOrderCheck) found it right in a compile that used it: what they find of it is a function of its IL and the
    // symbol table, so they need not walk it again (ExportResult.Checked)
    public bool Checked;

    public LoweredUnit(EntityId? fn, EntityId? type, EntityId? method, IlBlock block, List<IlLifted>? lambdas, List<EntityId>? compared)
    {
        Fn = fn;
        Type = type;
        Method = method;
        Block = block;
        Lambdas = lambdas;
        Compared = compared;
    }

    // Whether it is the unit of the function fn closed with the closed type type and the closed method method
    public bool Of(EntityId? fn, EntityId? type, EntityId? method) => Fn == fn && Type == type && Method == method;
}

// What lowering gave, by unit, for the compiles of one symbol table (the session makes another for another symbol table). A unit is lowered again only when what lowering reads of it changed: lowering reads the bound
// body (the bind memo gives the same object while the tokens of its site are the same, and the constants pass the same object while every signature is), the symbol
// table, the closed instances the body is closed with, which are a function of their identities and the symbol table (Instances.Argument), and the identity of the
// function, by which the functions lifted out of it are named. It reads nothing of another body and nothing a compile places (IlPositions), so a kept unit is what
// lowering the same unit in this compile gives. A unit whose lowering found a bug of the compiler (an internal error, a closed instance assemble did not make) is not kept.
// The labels of the entities the IL names are kept here too: a label is a function of the identity and the declarations, the same in every compile of the symbol
// table, so the labels a kept unit's IL needs are those its lowering gave
public sealed class LowerMemo
{
    // Whether the trees of the passes were checked against their stages (Session.VerifyStages): a unit kept without the checks is not one that passed them
    public readonly bool Verified;
    public readonly Labels Labels = new Labels();
    // The units of each body, linked by Next
    private readonly Dictionary<BoundBody, LoweredUnit> _units = new Dictionary<BoundBody, LoweredUnit>();
    // The functions the export makes itself, of no bound body (equality members, accessors of a field that implements a property of an interface, positional
    // constructors), by their identity: each is a function of its identity and the symbol table
    private readonly Dictionary<EntityId, LoweredUnit> _made = new Dictionary<EntityId, LoweredUnit>();
    // The number of the compile being made (each Begin starts another), and how many units it lowered and how many it took from here
    private int _compile;
    public int Lowered;
    public int Reused;

    public LowerMemo(bool verified)
    {
        Verified = verified;
    }

    /// <summary>次の compile の lowering を始める。</summary>
    public void Begin()
    {
        _compile++;
        Lowered = 0;
        Reused = 0;
    }

    /// <summary>body を fn の body として type と method の type argument で閉じた unit の、前に lowering したもの (無ければ null)。</summary>
    public LoweredUnit? Get(BoundBody body, EntityId? fn, EntityId? type, EntityId? method)
    {
        LoweredUnit? u;
        if (!_units.TryGetValue(body, out u)) return null;
        for (; u != null; u = u.Next)
        {
            if (!u.Of(fn, type, method)) continue;
            u.Used = _compile;
            Reused++;
            return u;
        }
        return null;
    }

    /// <summary>body を lowering した unit を置く。</summary>
    public void Put(BoundBody body, LoweredUnit unit)
    {
        unit.Used = _compile;
        Lowered++;
        LoweredUnit? first;
        if (_units.TryGetValue(body, out first)) unit.Next = first;
        _units[body] = unit;
    }

    /// <summary>export が自分で作る関数 fn の、前に作ったもの (無ければ null)。</summary>
    public LoweredUnit? Made(EntityId fn)
    {
        LoweredUnit? made;
        if (!_made.TryGetValue(fn, out made)) return null;
        made.Used = _compile;
        return made;
    }

    /// <summary>export が自分で作った関数 (unit.Fn) を置く。</summary>
    public void PutMade(LoweredUnit unit)
    {
        unit.Used = _compile;
        _made[unit.Fn!] = unit;
    }

    /// <summary>一度も置かれずに lowering した unit を数える (bug を見つけて置かないもの)。</summary>
    public void Lost() => Lowered++;

    /// <summary>この compile の IL の検査が何も見つけなかった: この compile が使った unit と export が作った関数は、検査を通った。</summary>
    public void AllChecked()
    {
        foreach (var kv in _units)
        {
            for (LoweredUnit? u = kv.Value; u != null; u = u.Next)
            {
                if (u.Used == _compile) u.Checked = true;
            }
        }
        foreach (var kv in _made)
        {
            if (kv.Value.Used == _compile) kv.Value.Checked = true;
        }
    }

    /// <summary>compile が終わった: その compile が使わなかった unit (消えた body、bind し直す前の body、無くなった instance) を捨てる。</summary>
    public void Commit()
    {
        var bodies = new List<BoundBody>();
        var kept = new List<LoweredUnit?>();
        foreach (var kv in _units)
        {
            bool all = true;
            for (LoweredUnit? u = kv.Value; u != null; u = u.Next)
            {
                if (u.Used != _compile) all = false;
            }
            if (all) continue;
            // The used units of the body, linked again in their order
            LoweredUnit? first = null;
            LoweredUnit? last = null;
            for (LoweredUnit? u = kv.Value; u != null; u = u.Next)
            {
                if (u.Used != _compile) continue;
                if (last == null) first = u;
                else last.Next = u;
                last = u;
            }
            if (last != null) last.Next = null;
            bodies.Add(kv.Key);
            kept.Add(first);
        }
        for (int i = 0; i < bodies.Count; i++)
        {
            var first = kept[i];
            if (first == null) _units.Remove(bodies[i]);
            else _units[bodies[i]] = first;
        }
        var unused = new List<EntityId>();
        foreach (var kv in _made)
        {
            if (kv.Value.Used != _compile) unused.Add(kv.Key);
        }
        foreach (var fn in unused) _made.Remove(fn);
    }
}
