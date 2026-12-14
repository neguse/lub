using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// What a use of a generic entity or of a type parameter is (GenericUse)
public enum UseKind
{
    // A type a node has (of a value, of a declaration, of a conversion or a test) that names a type parameter or a generic type the program declares (a tuple is a ValueTuple)
    Type,
    // A member of a generic type, or a generic method, named with its type arguments (the owner's first, then the method's)
    Entity,
    // An operation whose choice depends on the type argument: a conversion whose types name a type parameter,
    // `default(T)`, `new T()`, a method called through a constraint, the text of a value of a type parameter, `==` on one,
    // a pattern on one (`is`, a switch: a type test is a pattern in a bound body)
    Convert,
    Default,
    New,
    ConstrainedCall,
    Text,
    Equality,
    Pattern,
}

/// <summary>body が generic な entity か type parameter を使う 1 か所: 何の使い方か、その型、使う member (無ければ null)、body の中の位置。</summary>
public sealed record GenericUse(UseKind Kind, List<TypeSym> Types, Symbol? Member, int Pos);

/// <summary>
/// body の要約: assemble が木を読まずに要る instance を集めるための、body が使う generic な entity と type parameter、entry を名指すか、GC.Collect を呼ぶか。
/// 木から求め、毎回の compile では作らない (BoundBody.Summary)。
/// </summary>
public sealed class BodySummary
{
    public readonly List<GenericUse> Uses;
    // The body names a static method called Main (a call, or a method as a function value): the entry point C# takes
    public readonly bool ReferencesEntry;
    // The body calls GC.Collect
    public readonly bool Collects;
    // H(Uses, ReferencesEntry, Collects): what assemble reads of the body
    public readonly Hash128 UsesHash;

    private BodySummary(List<GenericUse> uses, bool referencesEntry, bool collects)
    {
        Uses = uses;
        ReferencesEntry = referencesEntry;
        Collects = collects;
        var h = new Hasher(Format);
        h.Int(uses.Count);
        foreach (var u in uses)
        {
            h.Int((int)u.Kind);
            h.Int(u.Types.Count);
            foreach (var t in u.Types) h.Hash(t.Id);
            if (u.Member != null && u.Member.Id != null)
            {
                h.Int(1);
                h.Hash(u.Member.Id.Hash);
            }
            else h.Int(0);
            h.Int(u.Pos);
        }
        h.Int(referencesEntry ? 1 : 0);
        h.Int(collects ? 1 : 0);
        UsesHash = h.Finish();
    }

    // The format of UsesHash: change it when what is hashed changes
    private const int Format = 1;

    /// <summary>木 body (binder が作った段の木) の要約。</summary>
    public static BodySummary Of(BoundBlock body)
    {
        var walk = new UseWalk();
        walk.Visit(body);
        return new BodySummary(walk.Uses, walk.ReferencesEntry, walk.Collects);
    }

    // Whether a type names a type parameter, or a generic type the program declares (a tuple is one: a ValueTuple), anywhere in it
    public static bool Generic(TypeSym t)
    {
        if (t.ContainsTypeParam() || t.Kind == TypeKind.Tuple) return true;
        if (t.Decl != null && t.Decl.TypeParams.Count > 0) return true;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (Generic(a)) return true;
            }
        }
        return t.Ret != null && Generic(t.Ret);
    }
}

// The walk of one tree that BodySummary.Of makes
public sealed class UseWalk
{
    public readonly List<GenericUse> Uses = new List<GenericUse>();
    public bool ReferencesEntry;
    public bool Collects;
    // The walk of one child, made once: BoundNodes.Each gives it each child of a node
    private readonly System.Action<object> _walk;

    public UseWalk()
    {
        _walk = x => Visit(x);
    }

    private void Use(UseKind kind, TypeSym t, Symbol? member, int pos)
    {
        var types = new List<TypeSym>();
        types.Add(t);
        Uses.Add(new GenericUse(kind, types, member, pos));
    }

    // A member of a generic type, or a generic method, named with the type arguments of its owner and its own
    private void Entity(Symbol member, List<TypeSym>? ownerArgs, List<TypeSym>? methodArgs, int pos)
    {
        bool genericOwner = member.Owner != null && member.Owner.TypeParams.Count > 0;
        if (!genericOwner && methodArgs == null) return;
        var types = new List<TypeSym>();
        if (ownerArgs != null)
        {
            foreach (var t in ownerArgs) types.Add(t);
        }
        if (methodArgs != null)
        {
            foreach (var t in methodArgs) types.Add(t);
        }
        Uses.Add(new GenericUse(UseKind.Entity, types, member, pos));
    }

    // The type arguments a type has, as the owner of a member named on a value of it
    private static List<TypeSym>? ArgsOf(TypeSym t) => t.Decl != null && t.Decl.TypeParams.Count > 0 ? t.Args : null;

    public void Visit(object node)
    {
        if (node is BoundExpr e && BodySummary.Generic(e.Type)) Use(UseKind.Type, e.Type, null, e.Pos);
        if (node is BoundCall call)
        {
            Entity(call.Method, call.Recv != null ? ArgsOf(call.Recv.Type) : call.OwnerArgs, call.TypeArgs, call.Pos);
            if (call.Recv != null && call.Recv.Type.Kind == TypeKind.TypeParam) Use(UseKind.ConstrainedCall, call.Recv.Type, call.Method, call.Pos);
            if (IsEntry(call.Method)) ReferencesEntry = true;
        }
        else if (node is BoundMethodGroup group)
        {
            Entity(group.Method, group.OwnerArgs, group.TypeArgs, group.Pos);
            if (IsEntry(group.Method)) ReferencesEntry = true;
        }
        else if (node is BoundBuiltinCall builtin)
        {
            if (builtin.Method.Builtin == "GC.Collect") Collects = true;
            if (builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.TypeParam) Use(UseKind.ConstrainedCall, builtin.Recv.Type, builtin.Method, builtin.Pos);
        }
        else if (node is FieldPlace field) Entity(field.Field, ArgsOf(field.Recv.Type), null, field.Pos);
        else if (node is StaticPlace stat) Entity(stat.Field, stat.TypeArgs, null, stat.Pos);
        else if (node is PropertyPlace property)
        {
            Entity(property.Property, property.Recv != null ? ArgsOf(property.Recv.Type) : property.TypeArgs, null, property.Pos);
            if (property.Recv != null && property.Recv.Type.Kind == TypeKind.TypeParam) Use(UseKind.ConstrainedCall, property.Recv.Type, property.Property, property.Pos);
        }
        else if (node is BoundNew made)
        {
            if (made.Ctor != null) Entity(made.Ctor, ArgsOf(made.Type), null, made.Pos);
            else if (made.Type.Kind == TypeKind.TypeParam) Use(UseKind.New, made.Type, null, made.Pos);
        }
        else if (node is BoundDefault zero && zero.Type.ContainsTypeParam()) Use(UseKind.Default, zero.Type, null, zero.Pos);
        else if (node is BoundConversion conv && (conv.E.Type.ContainsTypeParam() || conv.Type.ContainsTypeParam()))
        {
            if (conv.Kind == BoundConversionKind.HeldToText) Use(UseKind.Text, conv.E.Type, null, conv.Pos);
            else Use(UseKind.Convert, conv.E.Type.ContainsTypeParam() ? conv.E.Type : conv.Type, null, conv.Pos);
        }
        else if (node is BoundBinary bin && bin.L.Type.ContainsTypeParam() && IsEquality(bin.Op)) Use(UseKind.Equality, bin.L.Type, null, bin.Pos);
        else if (node is BoundIsPattern isTest && isTest.Input.Type.ContainsTypeParam()) Use(UseKind.Pattern, isTest.Input.Type, null, isTest.Pos);
        else if (node is BoundSwitchExpr choice && choice.Input.Type.ContainsTypeParam()) Use(UseKind.Pattern, choice.Input.Type, null, choice.Pos);
        else if (node is BoundSwitch section && section.Input.Type.ContainsTypeParam()) Use(UseKind.Pattern, section.Input.Type, null, section.Pos);
        else if (node is BoundLocalDecl decl && BodySummary.Generic(decl.DeclaredType)) Use(UseKind.Type, decl.DeclaredType, null, decl.Pos);
        BoundNodes.Each(node, _walk);
    }

    private static bool IsEntry(Symbol m) => m.Name == "Main" && m.IsStatic && m.Builtin == "";

    private static bool IsEquality(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.RefEq || op == BoundBinaryOp.RefNe || op == BoundBinaryOp.RecordEq || op == BoundBinaryOp.RecordNe
            || op == BoundBinaryOp.ValueEq || op == BoundBinaryOp.ValueNe;
    }
}
