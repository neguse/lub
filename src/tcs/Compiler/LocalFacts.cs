using System.Collections.Generic;

namespace Tcs;

// What the binder says of the locals of a body when its bind ends: the number of each local in the function that declares it, the function value
// that declares it, the number of each function value, and what writes each local (LocalSym, LambdaSym, BoundBody). The order pass reads these facts
// and does not look through the tree for them.
//
// A local is written after its initialization (WrittenAfterInit) when anything but the initializer of its declaration writes it: a statement, an assignment or
// a call with an out argument in the position of a value, the target of a deconstruction, a method that can change a struct called on it, the test of a pattern.
// A local that is not keeps the value it is declared with: whatever an operand does, the value another operand read of it does not change. The order pass
// asks which operation can write a local only of the locals that are.
// A method that is called cannot write a local of its caller, but by a function value (below).
//
// Function values. The body of a function value has the variables of the bodies around it, not their values. So a call can write a local of its caller
// after all: any call may run a function value, whoever holds it, and that one may write a local it has from a body around it. A local written inside
// a function value other than the one that declares it (by a statement or inside an expression, at any depth of nesting) is CapturedAndWritten.
// A local that function values only read is not: its writes are statements of the function that declares it, and no statement of that activation runs
// while one of its expressions, or a function value called from it, is evaluated.
//
// Patterns. The pattern pass writes the variable of `is` and of a case: it is declared with no value, and takes it in the test (a variable of a reference type
// whose type is that of the input takes the input before the first test). A get accessor that can change a struct, called by a property pattern, is a write
// of the variable it is called on.
//
// `this` of a struct is written inside an expression (BoundBody.ThisWrittenInExpression) when an assignment or a call with an out argument in the position of a value,
// a statement of a sequence, the target of a deconstruction, or a method that can change a struct called on it, writes it or a field of it.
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
        facts.Stats(body.Block.Stats, false);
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

    // inExpression: the statements are those of a sequence, which run inside an expression
    private void Stats(List<BoundStat> stats, bool inExpression)
    {
        foreach (var s in stats) Stat(s, inExpression);
    }

    private void Stat(BoundStat s, bool inExpression)
    {
        if (s is BoundLocalDecl decl)
        {
            Declared(decl.Local);
            if (decl.Init != null) Value(decl.Init);
        }
        else if (s is BoundExprStat stat) Run(stat.E, inExpression);
        else if (s is BoundIf branch)
        {
            Value(branch.Cond);
            Stats(branch.Then.Stats, inExpression);
            if (branch.Else != null) Stats(branch.Else.Stats, inExpression);
        }
        else if (s is BoundWhile loop)
        {
            Value(loop.Cond);
            Stats(loop.Body.Stats, inExpression);
            if (loop.Step != null) Stats(loop.Step.Stats, inExpression);
        }
        else if (s is BoundDoWhile repeat)
        {
            Stats(repeat.Body.Stats, inExpression);
            Value(repeat.Cond);
        }
        else if (s is BoundScope scope) Stats(scope.Body.Stats, inExpression);
        else if (s is BoundLabeled labeled) Stats(labeled.Body.Stats, inExpression);
        else if (s is BoundForeach each)
        {
            Declared(each.Local);
            Value(each.Collection);
            Stats(each.Body.Stats, inExpression);
        }
        else if (s is BoundReturn ret)
        {
            if (ret.Value != null) Value(ret.Value);
        }
        else if (s is BoundDeconstruct multi)
        {
            // The writes run after the operands of every target are evaluated: `this` one target writes and another reads to find its place is written inside an expression
            foreach (var target in multi.Targets)
            {
                WrittenPlace(target, true);
                Operands(target);
            }
            Stats(multi.Before.Stats, inExpression);
            foreach (var v in multi.Values) Value(v);
        }
        else if (s is BoundSwitch choice)
        {
            // The input, then the cases of each section and its statements, which the pattern pass makes a chain of ifs in the place of the switch
            Value(choice.Input);
            foreach (var section in choice.Sections)
            {
                foreach (var c in section.Cases) Case(c, choice.Input);
                Stats(section.Body.Stats, inExpression);
            }
        }
    }

    // An expression that is a statement. The write of an assignment or of a call that is a statement runs after everything else of the statement:
    // it is a write inside an expression only when the statement is one of a sequence. `a?.M();` declares its hole, evaluates a into it, and runs M as a statement
    private void Run(BoundExpr e, bool inExpression)
    {
        if (e is BoundConditionalAccess access && access.Type.Kind == TypeKind.Void)
        {
            Declared(access.Hole);
            Value(access.Recv);
            Run(access.WhenNotNull, inExpression);
        }
        else if (e is BoundAssign || e is BoundCompoundAssign || e is BoundOutCall || e is BoundCall)
        {
            Written(e, inExpression);
            Operands(e);
        }
        else Value(e);
    }

    // ---- Expressions ----

    // e is in the position of a value: `this` it writes is written inside an expression
    private void Value(BoundExpr e)
    {
        // The most frequent nodes have no operand, and write nothing
        if (e is LocalPlace || e is BoundConst) return;
        if (e is BoundSequence seq)
        {
            Stats(seq.Before, true);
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
            Stats(made.Body.Stats, false);
            _function = outer;
            _nested = outerNested + 1;
            return;
        }
        if (e is BoundIsPattern test)
        {
            // The pattern pass writes the variable inside the test
            Value(test.Input);
            if (test.Local != null) WrittenLocal(test.Local);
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
            // The hole is declared with the object: its statements write members of it inside the expression
            Declared(created.Hole);
            Value(created.Source);
            Stats(created.Inits, true);
            return;
        }
        // An expression with no operand writes nothing: every write is to a place the expression has as an operand
        var ops = BoundNodes.Operands(e);
        if (ops.Count == 0) return;
        Written(e, true);
        foreach (var x in ops) Value(x);
    }

    private void Operands(BoundExpr e)
    {
        foreach (var x in BoundNodes.Operands(e)) Value(x);
    }

    // A case declares its variable, which the pattern pass writes in the test
    private void Case(BoundCase c, BoundExpr input)
    {
        if (c.Local != null)
        {
            Declared(c.Local);
            WrittenLocal(c.Local);
        }
        Pattern(c.Pattern, input);
        if (c.When != null) Value(c.When);
    }

    // A get accessor that can change a struct, which a property pattern on input calls, writes the variable input is in
    private void Pattern(BoundPattern p, BoundExpr input)
    {
        if (MayBeValue(input.Type) && input.Type.Kind != TypeKind.Nullable && Changes(p)) WrittenPlace(input, true);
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
    private void Written(BoundExpr e, bool inExpression)
    {
        if (e is BoundAssign assign) WrittenPlace(assign.Target, inExpression);
        else if (e is BoundCompoundAssign compound) WrittenPlace(compound.Target, inExpression);
        else if (e is BoundOutCall call)
        {
            foreach (var place in call.Outs) WrittenPlace(place, inExpression);
        }
        // A method or an accessor called on a variable of a struct can write the variable
        else if (e is BoundCall called && called.Recv != null && MayBeValue(called.Recv.Type) && Mutates(called.Method)) WrittenPlace(called.Recv, inExpression);
        else if (e is PropertyPlace read && read.Recv != null && MayBeValue(read.Recv.Type) && Mutates(read.Property)) WrittenPlace(read.Recv, inExpression);
        // A built-in method called on a value of a type parameter, and the text of one (`x.ToString()`, `"" + x`), is for a struct argument a call of the method the struct declares
        else if (e is BoundBuiltinCall builtin && builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.TypeParam) WrittenPlace(builtin.Recv, inExpression);
        else if (e is BoundConversion text && text.Kind == BoundConversionKind.HeldToText)
        {
            var value = text.E is BoundNonNull marked ? marked.E : text.E;
            if (value.Type.Kind == TypeKind.TypeParam) WrittenPlace(value, inExpression);
        }
        // The text desugar makes of a hole of an interpolated string is the text of its value
        else if (e is BoundInterpHole hole && hole.Format == "" && hole.Value.Type.Kind == TypeKind.TypeParam) WrittenPlace(hole.Value, inExpression);
    }

    private void WrittenPlace(BoundExpr place, bool inExpression)
    {
        if (inExpression && InThis(place)) _thisWritten = true;
        var root = Root(place);
        if (root != null) WrittenLocal(root);
    }

    // A local is written by the function being walked, and by a function value that does not declare it when that is the function being walked
    private void WrittenLocal(LocalSym local)
    {
        if (local.Function != _function) local.CapturedAndWritten = true;
        local.WrittenAfterInit = true;
    }

    // Whether a value of the type may be a struct: a value type, or a type parameter, which a generic body is closed with a struct for
    private static bool MayBeValue(TypeSym t) => t.IsValueType || t.Kind == TypeKind.TypeParam;

    // The local a variable is in (the local itself, or a local a field of a struct is part of), or null
    private static LocalSym? Root(BoundExpr e)
    {
        if (e is LocalPlace local) return local.Local;
        if (e is PlaceArg arg) return Root(arg.Place);
        if (e is StructFieldPlace part) return Root(part.Recv);
        if (e is PropertyPlace property && property.Recv != null && MayBeValue(property.Recv.Type)) return Root(property.Recv);
        return null;
    }

    // Whether a variable is in `this` of a struct
    private static bool InThis(BoundExpr e)
    {
        if (e is ThisPlace) return true;
        if (e is PlaceArg arg) return InThis(arg.Place);
        if (e is StructFieldPlace part) return InThis(part.Recv);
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
