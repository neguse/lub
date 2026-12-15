using System.Collections.Generic;

namespace Tcs;

// The check of the exit form of the order pass, on a tree of the stage Ordered and again on the tree the copy pass makes of it (which replaces a node only
// by one of the same effect). It reads the effect table (OrderTables.cs) and checks every statement:
// 1. An operation is only the whole value of a statement: the initial value of a local, the value assigned to a local or to a part of a struct in one
//    (a call that also writes places, as the value it gives), an expression statement, the value returned; or the statement is a write that is an operation
//    itself (to a field of an object, an element, a static field, a property). Under the operation the operands do nothing, but for its own check (a BoundNonNull
//    of the object it runs on or reads, of a function a built-in operation is given), the new object it runs on, the variable of a struct it runs on
//    (which the operation finds: an element faults on a null array and an index out of range), and the copy of the value it gives.
// 2. Every other expression of the statement, conditions included, does nothing (Pure or ReadsHeap).
// 3. Every object a field or a property is read or written through, and every object a call or an invoke runs on, is checked: the effect table says it is never null.
// 4. An assignment, a compound assignment, a call that writes places, and a sequence are only statements. The stage verifier (BoundVerifier) checks which kinds are left.
// The body of a function value is a body of its own, checked where the value is made.
public static class OrderCheck
{
    /// <summary>order の出口の形に合わない所の説明を返す (合っていれば "")。</summary>
    public static string Violation(BoundBlock block)
    {
        var check = new Checker();
        check.Block(block);
        return check.Found;
    }

    private sealed class Checker
    {
        public string Found = "";

        public void Block(BoundBlock block)
        {
            foreach (var s in block.Stats)
            {
                if (Found != "") return;
                Stat(s);
            }
        }

        private void Stat(BoundStat s)
        {
            if (s is BoundLocalDecl decl)
            {
                if (decl.Init != null) Whole(decl.Init);
            }
            else if (s is BoundExprStat stat)
            {
                if (stat.E is BoundAssign assign) Write(assign);
                else if (stat.E is BoundOutCall call) Whole(call.Call);
                else Whole(stat.E);
            }
            else if (s is BoundReturn ret)
            {
                if (ret.Value != null) Whole(ret.Value);
            }
            else if (s is BoundIf branch)
            {
                Nothing(branch.Cond);
                Block(branch.Then);
                if (branch.Else != null) Block(branch.Else);
            }
            else if (s is BoundLoop loop) Block(loop.Body);
            else if (s is BoundScope scope) Block(scope.Body);
            else if (s is BoundLabeled labeled) Block(labeled.Body);
        }

        // `target = value` as a statement: a local takes the value of an operation; any other write is the operation, of a value that does nothing
        private void Write(BoundAssign assign)
        {
            if (EffectTable.OfWrite(assign.Target) != Effect.Operation)
            {
                Variable(assign.Target);
                if (assign.Value is BoundOutCall call) Whole(call.Call);
                else Whole(assign.Value);
                return;
            }
            Variable(assign.Target);
            Nothing(assign.Value);
        }

        // The whole value of a statement: one operation, or an expression that does nothing
        private void Whole(BoundExpr e)
        {
            while (e is BoundCopy copy) e = copy.E;
            // The read of a field of a struct that is in a variable reads the variable: the object it is in is checked by the read
            if (e is FieldPlace part && part.Recv.Type.IsValueType)
            {
                Variable(part);
                return;
            }
            if (EffectTable.Of(e) != Effect.Operation)
            {
                Nothing(e);
                return;
            }
            if (e is FieldPlace field) Object(field.Recv);
            else if (e is PropertyPlace property)
            {
                if (property.Recv != null) Runs(property.Recv);
            }
            else if (e is BoundCall call)
            {
                if (call.Recv != null) Runs(call.Recv);
                foreach (var a in call.Args) Nothing(a);
            }
            else if (e is BoundInvoke invoke)
            {
                Object(invoke.Callee);
                foreach (var a in invoke.Args) Nothing(a);
            }
            else if (e is BoundClone clone) Object(clone.E);
            else if (e is BoundBuiltinCall builtin)
            {
                // A runtime operation finds a null receiver itself, but for a method of a Random, which is checked as one of the program is
                if (builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.Random) Object(builtin.Recv);
                else if (builtin.Recv != null && builtin.Recv.Type.IsValueType && builtin.Recv is Place on) Variable(on);
                else if (builtin.Recv != null) Own(builtin.Recv);
                foreach (var a in builtin.Args) Own(a);
            }
            // A check that is the value checks a value that does nothing
            else if (e is BoundNonNull check) Nothing(check.E);
            // A static field, an element, a constructor and the other operations: their operands do nothing
            else
            {
                foreach (var x in BoundNodes.Operands(e)) Nothing(x);
            }
        }

        // What an operation runs on: a variable of a struct (with its own checks), or an object it checks
        private void Runs(BoundExpr recv)
        {
            if (recv.Type.IsValueType)
            {
                if (recv is Place place) Variable(place);
                else Nothing(recv);
                return;
            }
            Object(recv);
        }

        // An object an operation reads or runs on: checked (its check is the operation's own), or never null; a new one is made right before
        private void Object(BoundExpr recv)
        {
            if (EffectTable.MayBeNull(recv))
            {
                Found = "an object that may be null is read or run on unchecked: " + BoundNodes.Name(recv);
                return;
            }
            if (recv is BoundNew made)
            {
                foreach (var a in made.Args) Nothing(a);
                return;
            }
            Own(recv);
        }

        // An operand that may be the operation's own check
        private void Own(BoundExpr e)
        {
            if (e is BoundNonNull check) Nothing(check.E);
            else Nothing(e);
        }

        // A place an operation writes or runs on: the objects it is found through are checked, and the values that find it do nothing
        private void Variable(Place place)
        {
            if (place is FieldPlace field)
            {
                if (field.Recv.Type.IsValueType && field.Recv is Place inner) Variable(inner);
                else if (field.Recv.Type.IsValueType) Nothing(field.Recv);
                else Object(field.Recv);
            }
            else if (place is PropertyPlace property)
            {
                if (property.Recv == null) return;
                if (property.Recv.Type.IsValueType && property.Recv is Place inner) Variable(inner);
                else if (property.Recv.Type.IsValueType) Nothing(property.Recv);
                else Object(property.Recv);
            }
            else if (place is ElementPlace element)
            {
                Nothing(element.Recv);
                Nothing(element.Index);
            }
            else if (place is IndexerPlace indexed)
            {
                Nothing(indexed.Recv);
                Nothing(indexed.Index);
            }
        }

        // An expression that does nothing, nor anything in it. The body of a function value is a body of its own
        private void Nothing(BoundExpr e)
        {
            if (Found != "") return;
            if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return;
            if (e is BoundLambda function)
            {
                Block(function.Body);
                return;
            }
            if (EffectTable.Of(e) == Effect.Operation)
            {
                Found = "an operation is not the whole value of its statement: " + BoundNodes.Name(e);
                return;
            }
            foreach (var x in BoundNodes.Operands(e)) Nothing(x);
        }
    }
}
