using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// The references IL nodes hold to entities (IlRef), made once for each entity, with the text the naming module (Names) gives
public static class IlNames
{
    /// <summary>field、auto property (その field)、組み込みの型の値の member への参照。</summary>
    public static IlRef Field(Symbol field)
    {
        if (field.Ref == null) field.Ref = new IlRef(IlRefKind.Field, field.Owner, field, Names.Owner(field), Names.Member(field));
        return field.Ref;
    }

    /// <summary>method への参照。program が宣言した operator は operator の名前を持つ。</summary>
    public static IlRef Method(Symbol method)
    {
        if (method.Ref == null)
        {
            method.Ref = new IlRef(IlRefKind.Method, method.Owner, method, Names.Owner(method), Names.Method(method));
        }
        return method.Ref;
    }

    /// <summary>property の get accessor への参照。</summary>
    public static IlRef Getter(Symbol property)
    {
        if (property.GetterRef == null) property.GetterRef = new IlRef(IlRefKind.Getter, property.Owner, property, Names.Owner(property), Names.Getter(property));
        return property.GetterRef;
    }

    /// <summary>property の set accessor への参照。</summary>
    public static IlRef Setter(Symbol property)
    {
        if (property.SetterRef == null) property.SetterRef = new IlRef(IlRefKind.Setter, property.Owner, property, Names.Owner(property), Names.Setter(property));
        return property.SetterRef;
    }

    /// <summary>型 t の新しい object を作る constructor への参照 (IlNewObj)。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public static IlRef New(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional && !t.IsStruct)
        {
            if (ctor.Ref == null) ctor.Ref = new IlRef(IlRefKind.Constructor, t, ctor, t.IlName, Names.Ctor(ctor));
            return ctor.Ref;
        }
        if (t.NewRef == null) t.NewRef = new IlRef(IlRefKind.Constructor, t, null, t.IlName, Names.New);
        return t.NewRef;
    }

    /// <summary>struct t の値を作る constructor (型の関数) への参照。ctor が null か record の positional なら、型が宣言なしに持つ constructor。</summary>
    public static IlRef StructCtor(TypeDeclSym t, Symbol? ctor)
    {
        if (ctor != null && ctor.Kind == SymKind.Ctor && !ctor.IsPositional)
        {
            if (ctor.Ref == null) ctor.Ref = new IlRef(IlRefKind.Constructor, t, ctor, t.IlName, Names.Ctor(ctor));
            return ctor.Ref;
        }
        if (t.CtorRef == null) t.CtorRef = new IlRef(IlRefKind.Constructor, t, null, t.IlName, Names.StructCtor);
        return t.CtorRef;
    }

    /// <summary>struct t の member ごとの等価 (型の関数) への参照。</summary>
    public static IlRef Equality(TypeDeclSym t)
    {
        if (t.EqualityRef == null) t.EqualityRef = new IlRef(IlRefKind.Equality, t, null, t.IlName, Names.Equality);
        return t.EqualityRef;
    }

    /// <summary>型への参照。名前は export の項の名前。</summary>
    public static IlRef Type(TypeDeclSym t)
    {
        if (t.Ref == null)
        {
            t.Ref = new IlRef(IlRefKind.Type, t, null, t.IlName, t.IlName);
        }
        return t.Ref;
    }

    /// <summary>symbol を持たない参照: export の項の名前から backend が組み立てる node と、symbol table なしに IL を組み立てるテストのためのもの。</summary>
    public static IlRef Named(IlRefKind kind, string owner, string name)
    {
        return new IlRef(kind, null, null, owner, name);
    }
}
