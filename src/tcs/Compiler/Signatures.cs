using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>
/// 宣言の行の hash (Sig): 宣言を名指す body が、その宣言から読むもの。kind、flag、名前、signature の型の identity。
/// 型の Sig は、interface、enum の基の型、record の parameter と、各 member の identity と Sig も持つ。他の型は identity (TypeSym.Id) でだけ名指すので、輪にならない。
/// bound body の hash (BoundHash) が、名指す symbol ごとに (identity, Sig) を入れる。必要なときにだけ作る (毎回の compile では作らない)。
/// </summary>
public static class Signatures
{
    // The format of the hash: change it when what is hashed changes
    private const int Format = 1;

    /// <summary>member (field、property、method、constructor、enum の member) の Sig。</summary>
    public static Hash128 Of(Symbol s)
    {
        var h = new Hasher(Format);
        Member(h, s);
        return h.Finish();
    }

    /// <summary>型の宣言の Sig。各 member の identity と Sig を含む。</summary>
    public static Hash128 Of(TypeDeclSym t)
    {
        var h = new Hasher(Format);
        h.Hash(t.Id.Hash);
        h.Int((int)t.DeclKind);
        h.Int(t.Modifiers);
        Str(h, t.Name);
        h.Int(t.IsRef ? 1 : 0);
        h.Int(t.IsFlags ? 1 : 0);
        h.Int(t.IsImmutable ? 1 : 0);
        TypeParams(h, t.TypeParams.Count, t.TypeParamConstraints, t.TypeParamClass);
        h.Int(t.Interfaces.Count);
        foreach (var i in t.Interfaces) h.Hash(i.Id);
        TypeOrNone(h, t.EnumBase);
        h.Int(t.BaseClass != null ? 1 : 0);
        if (t.BaseClass != null) h.Hash(t.BaseClass.Id.Hash);
        h.Int(t.RecordParams != null ? t.RecordParams.Count : -1);
        if (t.RecordParams != null)
        {
            foreach (var p in t.RecordParams) Param(h, p);
        }
        h.Int(t.Members.Count);
        foreach (var m in t.Members) h.Hash(Of(m));
        h.Int(t.Ctors.Count);
        foreach (var c in t.Ctors) h.Hash(Of(c));
        return h.Finish();
    }

    private static void Member(Hasher h, Symbol s)
    {
        // A member of a built-in type has no identity: it is the row of its catalog
        if (s.Id != null) h.Hash(s.Id.Hash);
        else
        {
            Str(h, s.BuiltinOwner);
            Str(h, s.Builtin);
        }
        h.Int((int)s.Kind);
        Str(h, s.Name);
        h.Hash(s.Type.Id);
        h.Int((s.IsStatic ? 1 : 0) | (s.IsConst ? 2 : 0) | (s.IsReadonly ? 4 : 0) | (s.HasGetter ? 8 : 0) | (s.HasSetter ? 16 : 0) | (s.IsAuto ? 32 : 0)
            | (s.IsInit ? 64 : 0) | (s.IsExtension ? 128 : 0) | (s.IsPositional ? 256 : 0) | (s.IsBodiless ? 512 : 0));
        h.Int(s.Modifiers);
        Str(h, s.Operator);
        h.Int(s.Params != null ? s.Params.Count : -1);
        if (s.Params != null)
        {
            foreach (var p in s.Params) Param(h, p);
        }
        TypeParams(h, s.TypeParams != null ? s.TypeParams.Count : 0, s.TypeParamConstraints, s.TypeParamClass);
    }

    private static void Param(Hasher h, ParamSym p)
    {
        h.Hash(p.Type.Id);
        h.Int((p.IsOut ? 1 : 0) | (p.IsByRef ? 2 : 0) | (p.HasDefault ? 4 : 0) | (p.IsThis ? 8 : 0));
    }

    private static void TypeParams(Hasher h, int count, List<List<TypeSym>>? constraints, List<bool>? classes)
    {
        h.Int(count);
        for (int i = 0; i < count; i++)
        {
            var c = constraints != null && i < constraints.Count ? constraints[i] : null;
            h.Int(c != null ? c.Count : 0);
            if (c != null)
            {
                foreach (var t in c) h.Hash(t.Id);
            }
            h.Int(classes != null && i < classes.Count && classes[i] ? 1 : 0);
        }
    }

    private static void TypeOrNone(Hasher h, TypeSym? t)
    {
        h.Int(t != null ? 1 : 0);
        if (t != null) h.Hash(t.Id);
    }

    private static void Str(Hasher h, string s)
    {
        var b = new Utf8Bytes(s);
        h.Int(b.Length);
        h.Bytes(b);
    }
}
