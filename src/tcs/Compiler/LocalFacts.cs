using System.Collections.Generic;

namespace Tcs;

// What the binder says of the locals of a body when its bind ends: the number of each local in the function that declares it, the function value
// that declares it, the number of each function value, and what writes each local (LocalSym, LambdaSym, BoundBody). The order pass reads these facts
// and does not look through the tree for them.
//
// A local changes in two ways: a statement writes it, or something inside an expression writes it (an assignment or a call with an out argument in the
// position of a value, a statement of a sequence, the target of a deconstruction, a method that can change a struct called on it).
// A statement runs between two expressions, never while one is evaluated, so it cannot come between two operands of a node.
// A method that is called cannot write a local of its caller. So the only locals an operand can change after another operand read them are
// the ones written inside an expression, anywhere in the body (WrittenInExpression).
// A local a sequence declares is its own temporary: only the sequence writes it, before its value is read, so the sequence does not write it inside an expression.
//
// Function values. The body of a function value has the variables of the bodies around it, not their values. So a call can write a local of its caller
// after all: any call may run a function value, whoever holds it, and that one may write a local it has from a body around it. A local written inside
// a function value other than the one that declares it (by a statement or inside an expression, at any depth of nesting) is CapturedAndWritten.
// A local that function values only read is not: its writes are statements of the function that declares it, and no statement of that activation runs
// while one of its expressions, or a function value called from it, is evaluated.
//
// Patterns. The pattern pass writes the variable of `is` inside the test, and the variable of a case when it is of a value type (it takes the value
// when the case matches); a variable of a reference type takes the input before the first test. A get accessor that can change a struct, called by a
// property pattern, is a write of the variable it is called on.
//
// A generic body is bound once, open: a method called through a constraint on a value of a type parameter, and a built-in method or the text of one
// (`ToString()`, which the argument may declare), may change a struct the argument is, so it counts as a write of the variable, whatever argument the body is closed with.
public sealed class LocalFacts
{
    // The locals of the body itself, and every function value of the body, in the order they are written
    private readonly List<LocalSym> _locals = new List<LocalSym>();
    private readonly List<LambdaSym> _lambdas = new List<LambdaSym>();
    // The function value being walked (null: the body itself), and how many function values are written directly in it so far
    private LambdaSym? _function;
    private int _nested;
    // `this` of a struct is written inside an expression
    private bool _thisWritten;

    /// <summary>bind が済んだ body の local と関数値に番号と事実を書き、body に local と関数値の列を書く。parameters は body の parameter (無ければ null)。</summary>
    public static void Of(BoundBody body, List<LocalSym>? parameters)
    {
        if (body.Block == null) return;
        var facts = new LocalFacts();
        // The parameters of a record's positional constructor are the parameters of each of its initializers: each gives them the same numbers
        if (parameters != null)
        {
            foreach (var p in parameters)
            {
                p.Ordinal = facts._locals.Count;
                facts._locals.Add(p);
            }
        }
        facts.Stats(body.Block.Stats, null);
        body.Locals = facts._locals;
        body.Lambdas = facts._lambdas;
        body.ThisWrittenInExpression = facts._thisWritten;
    }

    // A local is declared in the function being walked: it is the next local of that function (a local the tree declares twice keeps its first number)
    private void Declared(LocalSym local)
    {
        if (local.Ordinal >= 0) return;
        var list = _function != null ? _function.Locals : _locals;
        local.Function = _function;
        local.Ordinal = list.Count;
        list.Add(local);
    }

    // ---- Statements ----

    // own is null for the statements of a function. For the statements of a sequence, which run inside an expression, it is the locals the sequence declares
    private void Stats(List<BoundStat> stats, List<LocalSym>? own)
    {
        foreach (var s in stats) Stat(s, own);
    }

    private void Stat(BoundStat s, List<LocalSym>? own)
    {
        if (s is BoundLocalDecl decl)
        {
            Declared(decl.Local);
            if (decl.Init != null) Value(decl.Init);
        }
        else if (s is BoundExprStat stat) Run(stat.E, own);
        else if (s is BoundIf branch)
        {
            Value(branch.Cond);
            Stats(branch.Then.Stats, own);
            if (branch.Else != null) Stats(branch.Else.Stats, own);
        }
        else if (s is BoundWhile loop)
        {
            Value(loop.Cond);
            Stats(loop.Body.Stats, own);
            if (loop.Step != null) Stats(loop.Step.Stats, own);
        }
        else if (s is BoundDoWhile repeat)
        {
            Stats(repeat.Body.Stats, own);
            Value(repeat.Cond);
        }
        else if (s is BoundScope scope) Stats(scope.Body.Stats, own);
        else if (s is BoundLabeled labeled) Stats(labeled.Body.Stats, own);
        else if (s is BoundForeach each)
        {
            Declared(each.Local);
            Value(each.Collection);
            Stats(each.Body.Stats, own);
        }
        else if (s is BoundReturn ret)
        {
            if (ret.Value != null) Value(ret.Value);
        }
        else if (s is BoundDeconstruct multi)
        {
            // The writes run after the operands of every target are evaluated: a local one target writes and another reads to find its place is written inside an expression
            foreach (var target in multi.Targets)
            {
                WrittenPlace(target, true, own);
                Operands(target);
            }
            Stats(multi.Before.Stats, own);
            foreach (var v in multi.Values) Value(v);
        }
        else if (s is BoundSwitch choice)
        {
            // The input, then the cases of each section and its statements, which the pattern pass makes a chain of ifs in the place of the switch
            Value(choice.Input);
            foreach (var section in choice.Sections)
            {
                foreach (var c in section.Cases) Case(c, choice.Input);
                Stats(section.Body.Stats, own);
            }
        }
    }

    // An expression that is a statement. The write of an assignment or of a call that is a statement runs after everything else of the statement:
    // it is a write inside an expression only when the statement is one of a sequence. `a?.M();` declares its hole, evaluates a into it, and runs M as a statement
    private void Run(BoundExpr e, List<LocalSym>? own)
    {
        if (e is BoundConditionalAccess access && access.Type.Kind == TypeKind.Void)
        {
            Declared(access.Hole);
            Value(access.Recv);
            Run(access.WhenNotNull, own);
        }
        else if (e is BoundAssign || e is BoundCompoundAssign || e is BoundOutCall || e is BoundCall)
        {
            Written(e, own != null, own);
            Operands(e);
        }
        else Value(e);
    }

    // ---- Expressions ----

    // e is in the position of a value: a local it writes is written inside an expression
    private void Value(BoundExpr e)
    {
        // The most frequent nodes have no operand, and write nothing
        if (e is LocalPlace || e is BoundConst) return;
        if (e is BoundSequence seq)
        {
            var own = new List<LocalSym>();
            foreach (var s in seq.Before)
            {
                if (s is BoundLocalDecl decl) own.Add(decl.Local);
            }
            Stats(seq.Before, own);
            Value(seq.Value);
            return;
        }
        if (e is BoundLambda made)
        {
            // The function values written in this one are numbered in it
            var outer = _function;
            int outerNested = _nested;
            var function = made.Lambda;
            function.Outer = outer;
            function.Ordinal = _nested;
            _lambdas.Add(function);
            _function = function;
            _nested = 0;
            foreach (var p in made.Params) Declared(p);
            Stats(made.Body.Stats, null);
            _function = outer;
            _nested = outerNested + 1;
            return;
        }
        if (e is BoundIsPattern test)
        {
            // The pattern pass writes the variable inside the test
            Value(test.Input);
            if (test.Local != null) WrittenLocal(test.Local, true, null);
            Pattern(test.Pattern, test.Input);
            return;
        }
        if (e is BoundSwitchExpr choice)
        {
            Value(choice.Input);
            foreach (var arm in choice.Arms)
            {
                Case(arm.Case, choice.Input);
                Value(arm.Value);
            }
            return;
        }
        if (e is BoundConditionalAccess access)
        {
            // Its hole is declared where the receiver is held, before the receiver is evaluated
            Declared(access.Hole);
            Value(access.Recv);
            Value(access.WhenNotNull);
            return;
        }
        if (e is BoundObjectInit created)
        {
            // The hole is its own, as the local of a sequence is: only its statements write it, before its value is read
            var held = new List<LocalSym>();
            held.Add(created.Hole);
            Declared(created.Hole);
            Value(created.Source);
            Stats(created.Inits, held);
            return;
        }
        // An expression with no operand writes nothing: every write is to a place the expression has as an operand
        var ops = BoundNodes.Operands(e);
        if (ops.Count == 0) return;
        Written(e, true, null);
        foreach (var x in ops) Value(x);
    }

    private void Operands(BoundExpr e)
    {
        foreach (var x in BoundNodes.Operands(e)) Value(x);
    }

    // A case declares its variable, which the pattern pass writes inside the test when it is of a value type (a type parameter may be one)
    private void Case(BoundCase c, BoundExpr input)
    {
        if (c.Local != null)
        {
            Declared(c.Local);
            if (c.Local.Type.IsValueType || c.Local.Type.Kind == TypeKind.TypeParam) WrittenLocal(c.Local, true, null);
        }
        Pattern(c.Pattern, input);
        if (c.When != null) Value(c.When);
    }

    // A get accessor that can change a struct, which a property pattern on input calls, writes the variable input is in
    private void Pattern(BoundPattern p, BoundExpr input)
    {
        if (MayBeValue(input.Type) && input.Type.Kind != TypeKind.Nullable && Changes(p)) WrittenPlace(input, true, null);
    }

    // Whether a pattern calls a get accessor that can change the struct it is called on, of its input or of a member of a struct it reads
    private static bool Changes(BoundPattern p)
    {
        if (p is BoundNotPattern not) return Changes(not.Pattern);
        if (p is BoundAndPattern both) return Changes(both.Left) || Changes(both.Right);
        if (p is BoundOrPattern either) return Changes(either.Left) || Changes(either.Right);
        if (p is BoundPropertyPattern property)
        {
            foreach (var m in property.Members)
            {
                if (m.Accessed && Mutates(m.Member)) return true;
                if (MayBeValue(m.Type) && Changes(m.Pattern)) return true;
            }
        }
        return false;
    }

    // ---- Writes ----

    // The locals e writes itself
    private void Written(BoundExpr e, bool inExpression, List<LocalSym>? own)
    {
        if (e is BoundAssign assign) WrittenPlace(assign.Target, inExpression, own);
        else if (e is BoundCompoundAssign compound) WrittenPlace(compound.Target, inExpression, own);
        else if (e is BoundOutCall call)
        {
            foreach (var place in call.Outs) WrittenPlace(place, inExpression, own);
        }
        // A method or an accessor called on a variable of a struct can write the variable
        else if (e is BoundCall called && called.Recv != null && MayBeValue(called.Recv.Type) && Mutates(called.Method)) WrittenPlace(called.Recv, inExpression, own);
        else if (e is PropertyPlace read && read.Recv != null && MayBeValue(read.Recv.Type) && Mutates(read.Property)) WrittenPlace(read.Recv, inExpression, own);
        // A built-in method called on a value of a type parameter, and the text of one (`x.ToString()`, `"" + x`), is for a struct argument a call of the method the struct declares
        else if (e is BoundBuiltinCall builtin && builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.TypeParam) WrittenPlace(builtin.Recv, inExpression, own);
        else if (e is BoundConversion text && text.Kind == BoundConversionKind.HeldToText)
        {
            var value = text.E is BoundNonNull marked ? marked.E : text.E;
            if (value.Type.Kind == TypeKind.TypeParam) WrittenPlace(value, inExpression, own);
        }
        // The text desugar makes of a hole of an interpolated string is the text of its value
        else if (e is BoundInterpHole hole && hole.Format == "" && hole.Value.Type.Kind == TypeKind.TypeParam) WrittenPlace(hole.Value, inExpression, own);
    }

    private void WrittenPlace(BoundExpr place, bool inExpression, List<LocalSym>? own)
    {
        if (inExpression && InThis(place)) _thisWritten = true;
        var root = Root(place);
        if (root != null) WrittenLocal(root, inExpression, own);
    }

    // A local is written by the function being walked: inside an expression (and not by the sequence that declares it), or by a function value that does not declare it
    private void WrittenLocal(LocalSym local, bool inExpression, List<LocalSym>? own)
    {
        if (local.Function != _function) local.CapturedAndWritten = true;
        if (inExpression && (own == null || !own.Contains(local))) local.WrittenInExpression = true;
    }

    // Whether a value of the type may be a struct: a value type, or a type parameter, which a generic body is closed with a struct for
    private static bool MayBeValue(TypeSym t) => t.IsValueType || t.Kind == TypeKind.TypeParam;

    // The local a variable is in (the local itself, or a local a field of a struct is part of), or null
    private static LocalSym? Root(BoundExpr e)
    {
        if (e is LocalPlace local) return local.Local;
        if (e is FieldPlace field && MayBeValue(field.Recv.Type)) return Root(field.Recv);
        if (e is PropertyPlace property && property.Recv != null && MayBeValue(property.Recv.Type)) return Root(property.Recv);
        return null;
    }

    // Whether a variable is in `this` of a struct
    private static bool InThis(BoundExpr e)
    {
        if (e is ThisPlace) return true;
        if (e is FieldPlace field && MayBeValue(field.Recv.Type)) return InThis(field.Recv);
        if (e is PropertyPlace property && property.Recv != null && MayBeValue(property.Recv.Type)) return InThis(property.Recv);
        return false;
    }

    /// <summary>member (method、property、field) が、呼ばれた struct を書きうるか。readonly と宣言したもの、書けない struct のものは書かない。</summary>
    public static bool Mutates(Symbol member)
    {
        if (member.IsStatic) return false;
        if (member.Kind != SymKind.Field && (member.Modifiers & Mods.Readonly) != 0) return false;
        var owner = member.Owner;
        return owner == null || !(owner.IsImmutable || (owner.Modifiers & Mods.Readonly) != 0);
    }
}
