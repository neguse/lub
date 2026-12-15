using System.Collections.Generic;

namespace Tcs;

// The check of the exit form of the value semantics pass (ValueSemantics.cs) on a tree of the stage Explicit: a value of a struct the program can change
// (or of a `T?` of one) is a value of its own at every copy point (il-spec §10). There it is a copy (BoundCopy), a new value nothing else reads (BoundTypes.IsFresh),
// or the wrap into a `T?` of one of these. The copy points are the initial value of a local, the value of an assignment (but to a discard, and but the values
// of a call that writes places), the value returned, an argument of a call, of a constructor, of a function value, of a built-in method and of a runtime
// operation, an element of a new tuple, the value a set accessor is given, and the receiver of a method or an accessor of a struct that is not a variable
// (no PlaceArg). The body of a function value is a body of its own, checked where the value is made.
public static class CopyCheck
{
    /// <summary>value semantics の出口の形に合わない所の説明を返す (合っていれば "")。</summary>
    public static string Violation(BoundBlock block)
    {
        var check = new Checker();
        check.Walk(block);
        return check.Found;
    }

    private sealed class Checker
    {
        public string Found = "";
        private readonly System.Action<object> _walk;

        public Checker()
        {
            _walk = x => Walk(x);
        }

        public void Walk(object node)
        {
            if (Found != "") return;
            if (node is BoundLocalDecl decl && decl.Init != null) Copied(decl.Init, "the initial value of " + decl.Local.Name);
            else if (node is BoundAssign assign && !(assign.Target is DiscardPlace) && !(assign.Value is BoundOutCall)) Copied(assign.Value, "an assigned value");
            else if (node is BoundReturn ret && ret.Value != null) Copied(ret.Value, "a returned value");
            else if (node is BoundCall call)
            {
                Receiver(call.Recv);
                Passed(call.Args);
            }
            else if (node is BoundGet get) Receiver(get.Recv);
            else if (node is BoundSet set)
            {
                Receiver(set.Recv);
                Copied(set.Value, "the value of a set accessor");
            }
            else if (node is BoundNew made) Passed(made.Args);
            else if (node is BoundInvoke invoke) Passed(invoke.Args);
            else if (node is BoundBuiltinCall builtin) Passed(builtin.Args);
            else if (node is BoundTuple tuple) Passed(tuple.Items);
            else if (node is BoundHostOperator computed) Passed(computed.Operands);
            BoundNodes.Each(node, _walk);
        }

        private void Passed(List<BoundExpr> values)
        {
            foreach (var v in values) Copied(v, "an argument");
        }

        private void Receiver(BoundExpr? recv)
        {
            if (recv == null || !recv.Type.IsValueType || recv is PlaceArg) return;
            Copied(recv, "the receiver of a call on a value");
        }

        private void Copied(BoundExpr value, string where)
        {
            if (Found != "" || IsOwn(value)) return;
            Found = where + " of a struct is not a value of its own: " + BoundNodes.Name(value);
        }

        private static bool IsOwn(BoundExpr value)
        {
            var t = value.Type;
            if (!TypeFacts.IsMutableStruct(t.Kind == TypeKind.Nullable ? t.Elem : t) || BoundTypes.IsFresh(value)) return true;
            return value is BoundNullableWrap wrap && IsOwn(wrap.E);
        }
    }
}
