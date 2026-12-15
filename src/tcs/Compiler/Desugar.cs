using System.Collections.Generic;

namespace Tcs;

// The desugar pass: bound tree of the stage Closed → bound tree of the stage Core. Each construct that C# defines by other statements and expressions
// becomes those, and no later pass or emitter knows the construct.
// A pattern becomes a test that is an ordinary expression (==, <, a type test, && and ||), a switch statement a chain of ifs, and a switch expression
// a chain of ifs that write a temporary, in a sequence (BoundSequence) whose value is that temporary. `?.` becomes its receiver in its hole and a conditional
// on that (an if, as a statement), an object initializer the object in its hole and the writes of its members, and an interpolated string the concatenation
// of the text of each part.
//
// This runs before the order pass. A decision is evaluated lazily (a case is tested only when the ones before it failed, a `when` only when its pattern matched,
// an arm only when it is chosen) and writes variables (the pattern variables). Lowered first, all of that is in forms the order pass already orders:
// &&, ||, if, and the statements of a sequence. So the order pass has no rule about patterns, and the temporaries and the null checks it adds for a `when`
// or for a member a property pattern reads land inside the branch that evaluates them.
// A rule makes the locals that hold the state of its construct (the input of a decision), and never puts the value of an operation in a temporary
// to fix an order: that is the order pass's. It declares them at the top of the sequence, scope, labeled statement or loop it makes, and reads them only inside it (Violation).
//
// The input is evaluated once: into the pattern variable, or into a temporary, or in place when the test reads it once.
// A local is read in place by `is` however many times the test reads it: nothing between two reads of one test can write it.
// A switch always takes its input into a temporary, because a `when` between two tests can write the local.
// A type is tested once, where the decision reaches it: a pattern that reads the input as an object of a narrower type (its variable, its members,
// the right side of an `and`) takes it as that type (BoundConversionKind.As, the one test of the type) and then tests that it is not null,
// and a case tests nothing before the cases ahead of it failed.
public sealed class Desugar : BoundRewriter, TempSource
{
    // The types the text of a value names a member of (Conversions.TextFor)
    private readonly TypeTable _types;
    private int _temps;
    // The temporaries this pass made
    private readonly List<LocalSym> _made = new List<LocalSym>();

    public Desugar(TypeTable types)
    {
        _types = types;
    }

    public BoundBlock Body(BoundBlock body)
    {
        _temps = 0;
        return Block(body);
    }

    // ---- Statements ----

    public BoundBlock Block(BoundBlock block)
    {
        var acc = new List<BoundStat>();
        foreach (var s in block.Stats) Stat(s, acc);
        return new BoundBlock(acc);
    }

    // A switch and a loop are the statements that decide and repeat, and a break and a continue a leave of the statement they go out of;
    // any other statement is one statement, with its children lowered (BoundRewrite)
    private void Stat(BoundStat s, List<BoundStat> acc)
    {
        if (s is BoundSwitch choice) Switch(choice, acc);
        else if (s is BoundWhile loop) While(loop, acc);
        else if (s is BoundDoWhile repeat) DoWhile(repeat, acc);
        else if (s is BoundForeach each) Foreach(each, acc);
        else if (s is BoundBreak) acc.Add(Break(s.Pos));
        else if (s is BoundContinue) acc.Add(Continue(s.Pos));
        else if (s is BoundExprStat run && run.E is BoundConditionalAccess access && access.Type.Kind == TypeKind.Void) ConditionalStatement(access, run.Pos, acc);
        else acc.Add(Stat(s));
    }

    public BoundStat Stat(BoundStat s) => BoundRewrite.Stat(s, this);

    public Place Place(Place p) => BoundRewrite.Place(p, this);

    // A pattern is lowered with the decision it is in (Is, SwitchValue, Switch)
    public BoundPattern Pattern(BoundPattern p) => BoundRewrite.Pattern(p, this);

    // ---- Jumps ----

    // A statement a break inside it goes out of: a loop, which a continue also goes round, or a switch. A body is entered with none:
    // C# has no break or continue out of a function value
    private sealed class Jumps
    {
        // What a break leaves (a switch makes it only when a break needs it)
        public BoundLabel? Break;
        // What a continue leaves: the labeled statement around the body of a loop, made when a continue needs it (null for a switch, which a continue goes through)
        public BoundLabel? Continue;
        public readonly bool Loop;

        public Jumps(BoundLabel? breaks, bool loop)
        {
            Break = breaks;
            Loop = loop;
        }
    }

    private List<Jumps> _jumps = new List<Jumps>();

    private BoundStat Break(int origin)
    {
        var top = _jumps[_jumps.Count - 1];
        if (top.Break == null) top.Break = new BoundLabel();
        return new BoundLeave(top.Break, origin);
    }

    // A continue leaves the body of the innermost loop (a switch around it is not a loop: C# has a continue only in a loop)
    private BoundStat Continue(int origin)
    {
        int i = _jumps.Count - 1;
        while (!_jumps[i].Loop) i--;
        var loop = _jumps[i];
        if (loop.Continue == null) loop.Continue = new BoundLabel();
        return new BoundLeave(loop.Continue, origin);
    }

    // ---- Loops ----

    // `while (cond) body` and `for (...; cond; step) body`: a loop that first leaves unless cond holds, then runs the body and the step.
    // A continue leaves the body, so the step runs after it as after the end of the body
    private void While(BoundWhile loop, List<BoundStat> acc)
    {
        var label = new BoundLabel();
        var stats = new List<BoundStat>();
        if (!IsTrue(loop.Cond)) stats.Add(LeaveUnless(Expr(loop.Cond), label, loop.Pos));
        Body(loop.Body, label, stats, loop.Pos);
        if (loop.Step != null)
        {
            // The step has a scope of its own: the body is not in it
            var step = Block(loop.Step);
            if (Declares(step)) stats.Add(new BoundScope(step, loop.Pos));
            else
            {
                foreach (var x in step.Stats) stats.Add(x);
            }
        }
        acc.Add(new BoundLoop(label, new BoundBlock(stats), loop.Pos));
    }

    // `do body while (cond)`: a loop that runs the body, then leaves unless cond holds. A continue leaves the body, so it goes to the test
    private void DoWhile(BoundDoWhile repeat, List<BoundStat> acc)
    {
        var label = new BoundLabel();
        var stats = new List<BoundStat>();
        Body(repeat.Body, label, stats, repeat.Pos);
        if (!IsTrue(repeat.Cond)) stats.Add(LeaveUnless(Expr(repeat.Cond), label, repeat.Cond.Pos));
        acc.Add(new BoundLoop(label, new BoundBlock(stats), repeat.Pos));
    }

    // The body of the loop of label into stats: in a labeled statement that a continue leaves, when one does
    private void Body(BoundBlock body, BoundLabel label, List<BoundStat> stats, int origin)
    {
        var jumps = new Jumps(label, true);
        Body(body, jumps, new List<BoundStat>(), stats, origin);
    }

    // The statements first, then the body, of the loop of jumps into stats: in a labeled statement that a continue leaves, when one does (or when jumps has its label already)
    private void Body(BoundBlock body, Jumps jumps, List<BoundStat> first, List<BoundStat> stats, int origin)
    {
        _jumps.Add(jumps);
        var lowered = Block(body);
        _jumps.RemoveAt(_jumps.Count - 1);
        foreach (var x in lowered.Stats) first.Add(x);
        if (jumps.Continue != null)
        {
            stats.Add(new BoundLabeled(jumps.Continue, new BoundBlock(first), origin));
            return;
        }
        foreach (var x in first) stats.Add(x);
    }

    // ---- foreach ----

    // `foreach (x in c) body`: the collection evaluated once into a temporary, and a loop over its elements in which x is declared, so each time round it is
    // a new variable that takes the element where the body starts. An array, a List, a Queue, the Keys or the Values of a Dictionary (a copy the runtime makes),
    // and a HashSet (the List of the elements it has when the loop starts) are walked by index: the count is read at the start, and a List and a Queue
    // check at each step that their version and count are still those (the first step of .NET's enumerator cannot find a change, so there is no check before it).
    // A Dictionary is walked by the slots of its keys in the order they were added, skipping a removed one, and checks its version at each step.
    // A string is walked by its runes, each decoded with the position after it
    private void Foreach(BoundForeach each, List<BoundStat> acc)
    {
        var origin = each.Pos;
        var collection = Expr(each.Collection);
        var stats = new List<BoundStat>();
        var label = new BoundLabel();
        var loop = new List<BoundStat>();
        var first = new List<BoundStat>();
        var jumps = new Jumps(label, true);
        var type = collection.Type;
        if (type.Kind == TypeKind.String)
        {
            var text = Temp(collection, stats);
            var count = Temp(Op(BuiltinOp.StringByteLength, TypeSym.IntType, origin, text), stats);
            var at = Zero(origin, stats);
            loop.Add(LeaveUnless(Less(at, count, origin), label, origin));
            var outs = new List<Place>();
            outs.Add((Place)at);
            first.Add(new BoundLocalDecl(each.Local, new BoundOutCall(Op(BuiltinOp.RuneNext, each.Local.Type, origin, text, at), outs, each.Local.Type, origin), each.Local.Type, origin));
            Body(each.Body, jumps, first, loop, origin);
        }
        else if (type.Kind == TypeKind.Dict)
        {
            var dict = Temp(collection, stats);
            var version = Temp(Op(BuiltinOp.DictVersion, TypeSym.IntType, origin, dict), stats);
            var count = Temp(Op(BuiltinOp.DictUsed, TypeSym.IntType, origin, dict), stats);
            var at = Zero(origin, stats);
            loop.Add(LeaveUnless(Less(at, count, origin), label, origin));
            // A slot whose key was removed is skipped as a continue is: the labeled statement around the body is left
            jumps.Continue = new BoundLabel();
            first.Add(LeaveUnless(Op(BuiltinOp.DictLive, TypeSym.BoolType, origin, dict, at), jumps.Continue, origin));
            first.Add(new BoundLocalDecl(each.Local, Op(BuiltinOp.DictPair, each.Local.Type, origin, dict, at), each.Local.Type, origin));
            Body(each.Body, jumps, first, loop, origin);
            loop.Add(Next(at, origin));
            loop.Add(new BoundExprStat(Op(BuiltinOp.DictCheck, TypeSym.VoidType, origin, dict, version), origin));
        }
        else
        {
            var elements = type.Kind == TypeKind.HashSet ? Op(BuiltinOp.HashSetToList, type.Table!.ListOf(type.Elem), origin, collection) : collection;
            var items = Temp(elements, stats);
            var count = Temp(Count(items, origin), stats);
            BoundExpr? version = null;
            if (type.Kind == TypeKind.List) version = Temp(Op(BuiltinOp.ListVersion, TypeSym.IntType, origin, items), stats);
            if (type.Kind == TypeKind.Queue) version = Temp(Op(BuiltinOp.QueueVersion, TypeSym.IntType, origin, items), stats);
            var at = Zero(origin, stats);
            loop.Add(LeaveUnless(Less(at, count, origin), label, origin));
            var elem = each.Local.Type;
            BoundExpr element = type.Kind == TypeKind.Array ? new ElementPlace(items, at, elem, origin)
                : type.Kind == TypeKind.Queue ? Op(BuiltinOp.QueueAt, elem, origin, items, at) : new IndexerPlace(items, at, elem, origin);
            first.Add(new BoundLocalDecl(each.Local, element, elem, origin));
            Body(each.Body, jumps, first, loop, origin);
            loop.Add(Next(at, origin));
            if (version != null) loop.Add(new BoundExprStat(Op(type.Kind == TypeKind.List ? BuiltinOp.ListCheck : BuiltinOp.QueueCheck, TypeSym.VoidType, origin, items, version, count), origin));
        }
        stats.Add(new BoundLoop(label, new BoundBlock(loop), origin));
        acc.Add(new BoundScope(new BoundBlock(stats), origin));
    }

    private static BoundExpr Op(BuiltinOp op, TypeSym type, int origin, BoundExpr a)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        return new BoundOp(op, args, type, origin);
    }

    private static BoundExpr Op(BuiltinOp op, TypeSym type, int origin, BoundExpr a, BoundExpr b)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        args.Add(b);
        return new BoundOp(op, args, type, origin);
    }

    private static BoundExpr Op(BuiltinOp op, TypeSym type, int origin, BoundExpr a, BoundExpr b, BoundExpr c)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        args.Add(b);
        args.Add(c);
        return new BoundOp(op, args, type, origin);
    }

    // The position of a foreach, from 0. Each step writes it
    private BoundExpr Zero(int origin, List<BoundStat> stats)
    {
        var at = Temp(new BoundConst(ConstValue.OfInt(0), TypeSym.IntType, origin), stats);
        ((LocalPlace)at).Local.WrittenAfterInit = true;
        return at;
    }

    private static BoundExpr Less(BoundExpr a, BoundExpr b, int origin)
    {
        return new BoundBinary(BoundBinaryOp.IntLt, a, b, TypeSym.BoolType, origin);
    }

    // `at = at + 1`
    private static BoundStat Next(BoundExpr at, int origin)
    {
        var next = new BoundBinary(BoundBinaryOp.IntAdd, at, new BoundConst(ConstValue.OfInt(1), TypeSym.IntType, origin), TypeSym.IntType, origin);
        return new BoundExprStat(new BoundAssign((Place)at, next, TypeSym.IntType, origin), origin);
    }

    // The count of the elements of an array, a List, a Queue, or the Keys or the Values of a Dictionary
    private static BoundExpr Count(BoundExpr items, int origin)
    {
        if (items.Type.Kind == TypeKind.Queue) return Op(BuiltinOp.QueueCount, TypeSym.IntType, origin, items);
        return new BoundCount(items, TypeSym.IntType, origin);
    }

    // `if (!cond) leave label`
    private static BoundStat LeaveUnless(BoundExpr cond, BoundLabel label, int origin)
    {
        var leave = new List<BoundStat>();
        leave.Add(new BoundLeave(label, origin));
        BoundExpr not = cond is BoundUnary negated && negated.Op == BoundUnaryOp.BoolNot ? negated.E : new BoundUnary(BoundUnaryOp.BoolNot, cond, TypeSym.BoolType, cond.Pos);
        return new BoundIf(not, new BoundBlock(leave), null, origin);
    }

    private static bool IsTrue(BoundExpr cond)
    {
        return cond is BoundConst lit && lit.Value.Kind == ConstKind.Bool && lit.Value.B;
    }

    private static bool Declares(BoundBlock block)
    {
        foreach (var s in block.Stats)
        {
            if (s is BoundLocalDecl) return true;
        }
        return false;
    }

    // ---- Switch ----

    // A switch statement: the input in a temporary, the variables of the cases, then one if for each section in order, and the default section as the last else.
    // When a section has a break left (one that is not its end), the whole is a labeled statement that the break leaves
    private void Switch(BoundSwitch choice, List<BoundStat> acc)
    {
        var stats = new List<BoundStat>();
        var input = Temp(Expr(choice.Input), stats);
        var conds = new List<BoundExpr>();
        var bodies = new List<BoundBlock>();
        BoundBlock? otherwise = null;
        var jumps = new Jumps(null, false);
        foreach (var section in choice.Sections)
        {
            BoundExpr? cond = null;
            foreach (var c in section.Cases)
            {
                var one = Case(c, input, stats);
                cond = cond == null ? one : new BoundBinary(BoundBinaryOp.BoolOr, cond, one, TypeSym.BoolType, one.Pos);
            }
            // The break that ends a section leaves the chain of ifs by reaching the end of its branch
            _jumps.Add(jumps);
            var body = Block(WithoutLastBreak(section.Body));
            _jumps.RemoveAt(_jumps.Count - 1);
            if (section.Default) otherwise = body;
            if (cond == null) continue;
            conds.Add(cond);
            bodies.Add(body);
        }
        if (conds.Count > 0) stats.Add(Chain(conds, bodies, otherwise, choice.Pos));
        else if (otherwise != null) stats.Add(new BoundScope(otherwise, choice.Pos));
        // The temporaries and the variables of the cases are those of the switch: they end with it
        var scoped = new BoundScope(new BoundBlock(stats), choice.Pos);
        if (jumps.Break == null)
        {
            acc.Add(scoped);
            return;
        }
        var scope = new List<BoundStat>();
        scope.Add(scoped);
        acc.Add(new BoundLabeled(jumps.Break, new BoundBlock(scope), choice.Pos));
    }

    // `if (conds[0]) bodies[0] else if (conds[1]) bodies[1] ... else otherwise`
    private static BoundStat Chain(List<BoundExpr> conds, List<BoundBlock> bodies, BoundBlock? otherwise, int origin)
    {
        var rest = otherwise;
        for (int i = conds.Count - 1; i > 0; i--)
        {
            var one = new List<BoundStat>();
            one.Add(new BoundIf(conds[i], bodies[i], rest, origin));
            rest = new BoundBlock(one);
        }
        return new BoundIf(conds[0], bodies[0], rest, origin);
    }

    private static BoundBlock WithoutLastBreak(BoundBlock body)
    {
        int n = body.Stats.Count;
        if (n == 0 || !(body.Stats[n - 1] is BoundBreak)) return body;
        var stats = new List<BoundStat>();
        for (int i = 0; i < n - 1; i++) stats.Add(body.Stats[i]);
        return new BoundBlock(stats);
    }

    // ---- Expressions ----

    public BoundExpr Expr(BoundExpr e)
    {
        // The most frequent nodes have no child: each construct is not tested on them
        if (e is LocalPlace || e is BoundConst) return e;
        if (e is BoundIsPattern test) return Is(test);
        if (e is BoundSwitchExpr choice) return SwitchValue(choice);
        if (e is BoundCoalesce either) return Coalesce(either);
        if (e is BoundConditionalAccess access) return ConditionalAccess(access);
        if (e is BoundWith copied) return With(copied);
        if (e is BoundItems items) return Items(items);
        if (e is BoundEntries pairs) return Entries(pairs);
        if (e is BoundRecord record) return Record(record);
        if (e is BoundObjectInit created) return ObjectInit(created);
        if (e is BoundInterpolation text) return Interpolation(text);
        if (e is BoundSequence seq)
        {
            var before = new List<BoundStat>();
            foreach (var s in seq.Before) Stat(s, before);
            return seq with { Before = before, Value = Expr(seq.Value) };
        }
        return BoundRewrite.Expr(e, this);
    }

    // ---- Initializers and `with` ----
    // Each is `Seq(t = created, the member stores and the Add calls on t in order, t)`: what is created is evaluated before the values, which are evaluated in order

    // `src with { M = v, ... }`: the copy of a record object (which finds a null one), or the value of a record struct, then each member written in order.
    // The copy is taken before the first value is evaluated: a value that changes the source does not change the copy
    private BoundExpr With(BoundWith copied)
    {
        var origin = copied.Pos;
        var src = Expr(copied.Src);
        var before = new List<BoundStat>();
        var made = Temp(copied.Type.IsValueType ? src : new BoundClone(src, copied.Type, origin), before);
        for (int i = 0; i < copied.Members.Count; i++)
        {
            var value = Expr(copied.Values[i]);
            Store(before, Field(made, copied.Members[i], value), value);
        }
        return new BoundSequence(before, made, copied.Type, origin);
    }

    // `new List<T> { a, b }`, `new HashSet<T> { a, b }`, `new T[] { a, b }`: the new collection, then each element added with Add (a HashSet drops one it has),
    // or the new array of the count of the elements, then each element stored at its index
    private BoundExpr Items(BoundItems items)
    {
        var origin = items.Pos;
        var type = items.Type;
        var before = new List<BoundStat>();
        if (type.Kind == TypeKind.Array)
        {
            var array = Temp(new BoundNewArray(Int(items.Items.Count, origin), type, origin), before);
            for (int i = 0; i < items.Items.Count; i++)
            {
                var value = Expr(items.Items[i]);
                Store(before, new ElementPlace(array, Int(i, origin), type.Elem, value.Pos), value);
            }
            return new BoundSequence(before, array, type, origin);
        }
        var collection = Temp(new BoundNewCollection(type, origin), before);
        var add = type.Kind == TypeKind.HashSet ? BuiltinOp.HashSetAdd : BuiltinOp.ListAdd;
        var added = type.Kind == TypeKind.HashSet ? TypeSym.BoolType : TypeSym.VoidType;
        foreach (var item in items.Items) before.Add(new BoundExprStat(Op(add, added, item.Pos, collection, Expr(item)), item.Pos));
        return new BoundSequence(before, collection, type, origin);
    }

    // `new Dictionary<K, V> { { k, v }, ... }`: the new Dictionary, then each pair added with Add (the same key twice faults)
    private BoundExpr Entries(BoundEntries pairs)
    {
        var origin = pairs.Pos;
        var before = new List<BoundStat>();
        var dict = Temp(new BoundNewCollection(pairs.Type, origin), before);
        for (int i = 0; i + 1 < pairs.Pairs.Count; i += 2)
        {
            var at = pairs.Pairs[i].Pos;
            before.Add(new BoundExprStat(Op(BuiltinOp.DictAdd, TypeSym.VoidType, at, dict, Expr(pairs.Pairs[i]), Expr(pairs.Pairs[i + 1])), at));
        }
        return new BoundSequence(before, dict, pairs.Type, origin);
    }

    // `new H { M = v, ... }` of a type of the host: a new object of a data class (its field initializers run) or the zero value of a struct, then each member written in order
    private BoundExpr Record(BoundRecord record)
    {
        var origin = record.Pos;
        var before = new List<BoundStat>();
        BoundExpr created = record.Type.IsValueType ? new BoundDefault(record.Type, origin) : new BoundNew(null, new List<BoundExpr>(), record.Type, origin);
        var made = Temp(created, before);
        for (int i = 0; i < record.Members.Count; i++)
        {
            var value = Expr(record.Values[i]);
            Store(before, Field(made, record.Members[i], value), value);
        }
        return new BoundSequence(before, made, record.Type, origin);
    }

    // `new T(...) { ... }` of a type of the program: the new object in its hole, then each member of the hole written and each element added in order
    private BoundExpr ObjectInit(BoundObjectInit created)
    {
        var source = Expr(created.Source);
        var before = new List<BoundStat>();
        before.Add(new BoundLocalDecl(created.Hole, source, created.Hole.Type, source.Pos));
        foreach (var s in created.Inits) Stat(s, before);
        return new BoundSequence(before, new LocalPlace(created.Hole, created.Hole.Type, source.Pos), created.Type, created.Pos);
    }

    // The field member of the new value in the temporary made, which value is written to: of an object, or a part of a struct
    private static Place Field(BoundExpr made, Symbol member, BoundExpr value)
    {
        if (made.Type.IsValueType) return new StructFieldPlace(made, member, value.Type, value.Pos);
        return new FieldPlace(made, member, value.Type, value.Pos);
    }

    private static void Store(List<BoundStat> acc, Place target, BoundExpr value)
    {
        acc.Add(new BoundExprStat(new BoundAssign(target, value, target.Type, value.Pos), value.Pos));
    }

    private static BoundExpr Int(int value, int origin)
    {
        return new BoundConst(ConstValue.OfInt(value), TypeSym.IntType, origin);
    }

    // `l ?? r`: l evaluated once, and its value when it is not null (a `T?`: the value it has, or itself when the result is a `T?`), and else r
    private BoundExpr Coalesce(BoundCoalesce either)
    {
        var left = Expr(either.L);
        var right = Expr(either.R);
        var origin = either.Pos;
        var before = new List<BoundStat>();
        var held = Simple(left) ? left : Temp(left, before);
        var type = TypeSym.BoolType;
        BoundExpr test;
        BoundExpr value = held;
        if (held.Type.Kind == TypeKind.Nullable)
        {
            test = new BoundUnary(BoundUnaryOp.HasValue, held, type, origin);
            if (either.Type.Kind != TypeKind.Nullable) value = new BoundConversion(BoundConversionKind.FromNullable, held, either.Type, origin);
        }
        else test = NotNull(held, origin);
        BoundExpr chosen = new BoundConditional(test, value, right, either.Type, origin);
        return before.Count == 0 ? chosen : new BoundSequence(before, chosen, either.Type, origin);
    }

    // ---- Interpolation ----

    // `$"a{x}b"`: the text of each part, concatenated in order. A hole that is a string alone is concatenated with the empty text: a null string is the empty text
    private BoundExpr Interpolation(BoundInterpolation text)
    {
        var origin = text.Pos;
        BoundExpr? result = null;
        foreach (var part in text.Parts)
        {
            var piece = part is BoundInterpHole hole ? Text(hole) : Expr(part);
            result = result == null ? piece : new BoundBinary(BoundBinaryOp.StringConcat, result, piece, TypeSym.StringType, origin);
        }
        var empty = new BoundConst(ConstValue.OfString(""), TypeSym.StringType, origin);
        if (result == null) return empty;
        if (text.Parts.Count == 1 && text.Parts[0] is BoundInterpHole only && only.Format == "" && !only.Aligned && only.Value.Type.Kind == TypeKind.String)
            return new BoundBinary(BoundBinaryOp.StringConcat, empty, result, TypeSym.StringType, origin);
        return result;
    }

    // The text of a hole: its value in its format (a number or an enum), or the text the type gives it (Conversions.TextFor: a call of the ToString() it declares,
    // a conversion), with spaces added to make it its width
    private BoundExpr Text(BoundInterpHole hole)
    {
        var origin = hole.Pos;
        BoundExpr text = hole.Format != "" ? new BoundFormat(hole.Value, hole.Format, TypeSym.StringType, origin) : Conversions.TextFor(_types, hole.Value, origin, this)!;
        if (hole.Aligned) text = new BoundPad(text, hole.Width, TypeSym.StringType, origin);
        return Expr(text);
    }

    // ---- `?.` ----

    // `r?.rest`: r evaluated once into the hole, and when that is not null (a `T?`: has a value) the value of rest, and else null
    private BoundExpr ConditionalAccess(BoundConditionalAccess access)
    {
        var origin = access.Pos;
        var before = new List<BoundStat>();
        before.Add(Hold(access));
        var none = new BoundConst(new ConstValue(ConstKind.Null), access.Type, origin);
        return new BoundSequence(before, new BoundConditional(Present(access), Expr(access.WhenNotNull), none, access.Type, origin), access.Type, origin);
    }

    // `r?.M();`: r evaluated once into the hole, declared in a scope of its own, and M called when that is not null
    private void ConditionalStatement(BoundConditionalAccess access, int origin, List<BoundStat> acc)
    {
        var stats = new List<BoundStat>();
        stats.Add(Hold(access));
        var then = new List<BoundStat>();
        if (access.WhenNotNull is BoundConditionalAccess inner) ConditionalStatement(inner, access.Pos, then);
        else then.Add(new BoundExprStat(Expr(access.WhenNotNull), access.Pos));
        stats.Add(new BoundIf(Present(access), new BoundBlock(then), null, access.Pos));
        acc.Add(new BoundScope(new BoundBlock(stats), origin));
    }

    // The hole of a `?.` takes its receiver
    private BoundStat Hold(BoundConditionalAccess access)
    {
        var recv = Expr(access.Recv);
        return new BoundLocalDecl(access.Hole, recv, access.Hole.Type, recv.Pos);
    }

    // The hole of a `?.` is not null (a `T?`: has a value)
    private static BoundExpr Present(BoundConditionalAccess access)
    {
        var held = new LocalPlace(access.Hole, access.Hole.Type, access.Recv.Pos);
        if (held.Type.Kind == TypeKind.Nullable) return new BoundUnary(BoundUnaryOp.HasValue, held, TypeSym.BoolType, access.Pos);
        return NotNull(held, access.Pos);
    }

    // `input is pattern`
    private BoundExpr Is(BoundIsPattern test)
    {
        var input = Expr(test.Input);
        var before = new List<BoundStat>();
        BoundExpr subject;
        if (test.Local != null && Takes(test.Local, input))
        {
            // The variable has the type of the input: it takes the input before the test, and the test reads it
            var variable = new LocalPlace(test.Local, test.Local.Type, test.Pos);
            before.Add(new BoundExprStat(new BoundAssign(variable, input, test.Local.Type, test.Pos), test.Pos));
            subject = variable;
        }
        // An input the test does not read is still evaluated
        else if (test.Local != null || Reads(test.Pattern, input.Type) != 1) subject = Simple(input) ? input : Temp(input, before);
        else subject = input;
        var value = test.Local != null && !Takes(test.Local, input) ? Matched(subject, test.Pattern, test.Local, test.Pos) : Test(subject, test.Pattern);
        return before.Count == 0 ? value : new BoundSequence(before, value, test.Type, test.Pos);
    }

    // An expression that can be read any number of times with nothing to evaluate
    private static bool Simple(BoundExpr e)
    {
        return e is LocalPlace || e is ThisValue || e is ThisPlace || e is BoundConst;
    }

    // Whether the variable of a pattern takes the input as it is, before the test: a variable of a reference type that is the type of the input
    private static bool Takes(LocalSym local, BoundExpr input)
    {
        return !local.Type.IsValueType && local.Type.Canon == input.Type.Canon;
    }

    // The test of a root pattern whose variable takes the input only when it matches: a variable of a value type takes the value (of a `T?`: the value it has),
    // and one of a narrower reference type (the pattern tests that type: `T v`, `T { ... } v`) takes the input as that type, which tests the type once
    private BoundExpr Matched(BoundExpr subject, BoundPattern p, LocalSym local, int origin)
    {
        if (local.Type.IsValueType) return Bound(Test(subject, p), local, subject, origin);
        var variable = new LocalPlace(local, local.Type, origin);
        var write = new List<BoundStat>();
        write.Add(new BoundExprStat(new BoundAssign(variable, As(subject, local.Type, origin), local.Type, origin), origin));
        var taken = new BoundSequence(write, NotNull(variable, origin), TypeSym.BoolType, origin);
        return p is BoundPropertyPattern property ? Both(taken, Members(variable, property), origin) : taken;
    }

    // The input as an object of the type, or null when it is not one: the one test of its type, which also gives it as that type
    private static BoundExpr As(BoundExpr input, TypeSym type, int origin)
    {
        if (input.Type.Canon == type.Canon) return input;
        return new BoundConversion(BoundConversionKind.As, input, type, origin);
    }

    // `e != null` of an object
    private static BoundExpr NotNull(BoundExpr e, int origin)
    {
        var none = new BoundConst(new ConstValue(ConstKind.Null), e.Type, origin);
        return new BoundBinary(e.Type.Kind == TypeKind.String ? BoundBinaryOp.StringNe : BoundBinaryOp.RefNe, e, none, TypeSym.BoolType, origin);
    }

    // The input taken once as an object of the type into a temporary (the test of its type), declared in before: the temporary
    private BoundExpr Narrowing(BoundExpr subject, TypeSym type, int origin, List<BoundStat> before)
    {
        return Temp(As(subject, type, origin), before);
    }

    // The test on the object the temporary held holds (Narrowing): it is one, and then rest. The temporary is read only inside the sequence
    private static BoundExpr WhenNarrowed(List<BoundStat> before, BoundExpr held, BoundExpr rest, int origin)
    {
        return new BoundSequence(before, Both(NotNull(held, origin), rest, origin), TypeSym.BoolType, origin);
    }
    private static BoundExpr True(int origin)
    {
        return new BoundConst(ConstValue.OfBool(true), TypeSym.BoolType, origin);
    }

    // matched, and then the variable of a value type takes the value of the input (of a `T?`: the value it has)
    private static BoundExpr Bound(BoundExpr matched, LocalSym local, BoundExpr subject, int origin)
    {
        BoundExpr value = subject.Type.Kind == TypeKind.Nullable ? new BoundConversion(BoundConversionKind.FromNullable, subject, local.Type, origin) : subject;
        var write = new List<BoundStat>();
        write.Add(new BoundExprStat(new BoundAssign(new LocalPlace(local, local.Type, origin), value, local.Type, origin), origin));
        BoundExpr taken = new BoundSequence(write, True(origin), TypeSym.BoolType, origin);
        if (matched is BoundConst always && always.Value.Kind == ConstKind.Bool && always.Value.B) return taken;
        return new BoundBinary(BoundBinaryOp.BoolAnd, matched, taken, TypeSym.BoolType, origin);
    }

    // A switch expression: the input in a temporary, the variables of the cases, then a chain of ifs where the first arm that matches writes its value to a temporary.
    // An arm that matches everything is the last else, and without one the last else is the fault
    private BoundExpr SwitchValue(BoundSwitchExpr choice)
    {
        var before = new List<BoundStat>();
        var input = Temp(Expr(choice.Input), before);
        var result = new LocalPlace(NewLocal(choice.Type), choice.Type, choice.Pos);
        // The arm that matches writes it
        result.Local.WrittenAfterInit = true;
        var conds = new List<BoundExpr>();
        var bodies = new List<BoundBlock>();
        BoundBlock? otherwise = null;
        foreach (var arm in choice.Arms)
        {
            var c = arm.Case;
            var write = new List<BoundStat>();
            write.Add(new BoundExprStat(new BoundAssign(result, Expr(arm.Value), choice.Type, arm.Value.Pos), arm.Value.Pos));
            if (c.Pattern is BoundDiscardPattern && c.Local == null && c.When == null)
            {
                // The arms after one that matches everything are never chosen
                otherwise = new BoundBlock(write);
                break;
            }
            conds.Add(Case(c, input, before));
            bodies.Add(new BoundBlock(write));
        }
        if (otherwise == null)
        {
            var fault = new List<BoundStat>();
            fault.Add(new BoundNoMatch(choice.Pos));
            otherwise = new BoundBlock(fault);
        }
        before.Add(new BoundLocalDecl(result.Local, null, choice.Type, choice.Pos));
        if (conds.Count > 0) before.Add(Chain(conds, bodies, otherwise, choice.Pos));
        else
        {
            foreach (var s in otherwise.Stats) before.Add(s);
        }
        return new BoundSequence(before, result, choice.Type, choice.Pos);
    }

    // The test of one case on the input of its switch. A variable of the type of the input takes it before the first test (bound): taking it is not a test and cannot fault.
    // Any other variable is declared there, and takes the input when its case matches
    private BoundExpr Case(BoundCase c, BoundExpr input, List<BoundStat> bound)
    {
        var origin = c.Pattern.Pos;
        BoundExpr test;
        if (c.Local != null && Takes(c.Local, input))
        {
            bound.Add(new BoundLocalDecl(c.Local, input, c.Local.Type, origin));
            test = Test(new LocalPlace(c.Local, c.Local.Type, origin), c.Pattern);
        }
        else if (c.Local != null)
        {
            bound.Add(new BoundLocalDecl(c.Local, null, c.Local.Type, origin));
            test = Matched(input, c.Pattern, c.Local, origin);
        }
        else test = Test(input, c.Pattern);
        if (c.When == null) return test;
        return new BoundBinary(BoundBinaryOp.BoolAnd, test, Expr(c.When), TypeSym.BoolType, origin);
    }

    // ---- Patterns ----

    // How many times the test of a pattern reads its input, of the type given
    private static int Reads(BoundPattern p, TypeSym input)
    {
        bool none = input.Kind == TypeKind.Nullable;
        if (p is BoundConstPattern constant)
        {
            var c = constant.Value.Value;
            return c.Kind == ConstKind.Float && c.IsNaN() ? (none ? 3 : 2) : 1;
        }
        if (p is BoundNotPattern negated) return Reads(negated.Pattern, input);
        // A left side that narrows an object takes it once as that type, and the right side reads that
        if (p is BoundAndPattern both) return NarrowsObject(input, both.Narrowed) ? 1 : Reads(both.Left, input) + Reads(both.Right, both.Narrowed != null ? both.Narrowed : input);
        if (p is BoundOrPattern either) return Reads(either.Left, input) + Reads(either.Right, input);
        if (p is BoundDiscardPattern) return 0;
        // A value is always of its own type: the test does not read it
        if (p is BoundTypePattern type) return type.Target.IsValueType && type.Target.Kind != TypeKind.Nullable && type.Target.Canon == input.Canon ? 0 : 1;
        if (p is BoundPropertyPattern property)
        {
            // A property pattern with another type of object takes the input once, as an object of that type
            if (property.Target != null && NarrowsObject(input, property.Target)) return 1;
            // A member is read only when its pattern reads it (a member whose pattern always matches is not read: a get accessor is not called for it)
            int reads = input.IsValueType && !none ? 0 : 1;
            foreach (var m in property.Members)
            {
                if (Reads(m.Pattern, m.Type) > 0) reads++;
            }
            return reads;
        }
        return 1;
    }

    // The test of a pattern on subject, an expression that can be read any number of times with nothing to evaluate (a local, a literal), or once
    private BoundExpr Test(BoundExpr subject, BoundPattern p)
    {
        var origin = p.Pos;
        var type = TypeSym.BoolType;
        bool none = subject.Type.Kind == TypeKind.Nullable;
        if (p is BoundConstPattern constant)
        {
            var c = constant.Value;
            if (c.Value.Kind == ConstKind.Null)
            {
                if (none) return new BoundUnary(BoundUnaryOp.BoolNot, new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin), type, origin);
                return new BoundBinary(subject.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, subject, c, type, origin);
            }
            // C# compares a constant with Equals: a NaN constant matches a NaN, the one value that is not equal to itself
            if (c.Value.Kind == ConstKind.Float && c.Value.IsNaN())
            {
                if (!none) return new BoundBinary(BoundBinaryOp.FloatNe, subject, subject, type, origin);
                BoundExpr held = new BoundConversion(BoundConversionKind.FromNullable, subject, subject.Type.Elem, origin);
                return new BoundBinary(BoundBinaryOp.BoolAnd, new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin), new BoundBinary(BoundBinaryOp.FloatNe, held, held, type, origin), type, origin);
            }
            // A `T?` that has the value: the lifted comparison, which no value does not match
            if (none) return new BoundLifted(Equal(c.Type), subject, new BoundConversion(BoundConversionKind.ToNullable, c, subject.Type, origin), type, origin);
            // A string constant on an object: the object is a string of that text (null when it is not a string)
            if (c.Type.Kind == TypeKind.String && subject.Type.Kind != TypeKind.String)
                return new BoundBinary(BoundBinaryOp.StringEq, As(subject, c.Type, origin), c, type, origin);
            return new BoundBinary(Equal(c.Type), subject, c, type, origin);
        }
        if (p is BoundRelationalPattern relation)
        {
            if (none) return new BoundLifted(relation.Op, subject, new BoundConversion(BoundConversionKind.ToNullable, relation.Value, subject.Type, origin), type, origin);
            return new BoundBinary(relation.Op, subject, relation.Value, type, origin);
        }
        if (p is BoundTypePattern test)
        {
            // `is T?` tests what `is T` tests: a `T?` that has no value is not one
            var target = test.Target.Kind == TypeKind.Nullable ? test.Target.Elem : test.Target;
            if (target.IsValueType && target.Canon == subject.Type.Canon) return new BoundConst(ConstValue.OfBool(true), type, origin);
            if (none && target.Canon == subject.Type.Elem.Canon) return new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin);
            return new BoundTypeTest(subject, target, type, origin);
        }
        if (p is BoundNotPattern negated) return new BoundUnary(BoundUnaryOp.BoolNot, Test(subject, negated.Pattern), type, origin);
        if (p is BoundAndPattern both)
        {
            // A left side that tests a narrower type of object gives the right side the object as that type: the type is tested once
            if (NarrowsObject(subject.Type, both.Narrowed))
            {
                var before = new List<BoundStat>();
                var held = Narrowing(subject, both.Narrowed!, origin, before);
                var right = Test(held, both.Right);
                return WhenNarrowed(before, held, both.Left is BoundPropertyPattern typed ? Both(Members(held, typed), right, origin) : right, origin);
            }
            return new BoundBinary(BoundBinaryOp.BoolAnd, Test(subject, both.Left), Test(Narrowed(subject, both.Narrowed, origin), both.Right), type, origin);
        }
        if (p is BoundOrPattern either) return new BoundBinary(BoundBinaryOp.BoolOr, Test(subject, either.Left), Test(subject, either.Right), type, origin);
        if (p is BoundPropertyPattern property) return Property(subject, property);
        return new BoundConst(ConstValue.OfBool(true), type, origin);
    }

    // The input as a value of the type a pattern that matched narrowed it to: the value a `T?` has (a narrower object is NarrowsObject's)
    private static BoundExpr Narrowed(BoundExpr subject, TypeSym? narrowed, int origin)
    {
        if (narrowed == null || narrowed.Canon == subject.Type.Canon) return subject;
        return new BoundConversion(BoundConversionKind.FromNullable, subject, narrowed, origin);
    }

    // Whether a pattern that matched narrows an object of the input type to an object of another type
    private static bool NarrowsObject(TypeSym input, TypeSym? narrowed)
    {
        return narrowed != null && !narrowed.IsValueType && input.Kind != TypeKind.Nullable && narrowed.Canon != input.Canon;
    }

    private static BoundBinaryOp Equal(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Float:
            case TypeKind.Double:
                return BoundBinaryOp.FloatEq;
            case TypeKind.Bool: return BoundBinaryOp.BoolEq;
            case TypeKind.Enum: return BoundBinaryOp.EnumEq;
            case TypeKind.String: return BoundBinaryOp.StringEq;
        }
        return BoundBinaryOp.IntEq;
    }

    // A property pattern: the object is not null (with a type: it is of that type; a `T?`: it has a value), then its members in order.
    // A struct is never null. An object of another type is taken once as that type (the test of its type), and its members are read from that
    private BoundExpr Property(BoundExpr subject, BoundPropertyPattern p)
    {
        var origin = p.Pos;
        var type = TypeSym.BoolType;
        if (subject.Type.Kind == TypeKind.Nullable)
        {
            var has = new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin);
            return Both(has, Members(new BoundConversion(BoundConversionKind.FromNullable, subject, subject.Type.Elem, origin), p), origin);
        }
        if (subject.Type.IsValueType) return Members(subject, p);
        if (p.Target == null || !NarrowsObject(subject.Type, p.Target))
        {
            BoundExpr present = p.Target != null ? new BoundTypeTest(subject, p.Target, type, origin)
                : new BoundBinary(subject.Type.Kind == TypeKind.String ? BoundBinaryOp.StringNe : BoundBinaryOp.RefNe, subject, new BoundConst(new ConstValue(ConstKind.Null), subject.Type, origin), type, origin);
            return Both(present, Members(subject, p), origin);
        }
        var taken = new List<BoundStat>();
        var holder = Narrowing(subject, p.Target, origin, taken);
        return WhenNarrowed(taken, holder, Members(holder, p), origin);
    }

    // `test && rest`, or test alone when rest always holds
    private static BoundExpr Both(BoundExpr test, BoundExpr rest, int origin)
    {
        if (rest is BoundConst always && always.Value.Kind == ConstKind.Bool && always.Value.B) return test;
        return new BoundBinary(BoundBinaryOp.BoolAnd, test, rest, TypeSym.BoolType, origin);
    }

    // The members of a property pattern in order, on holder, an object that is not null and is of the type the pattern tests (or a struct).
    // A member is read once: into a temporary when its pattern reads it more than once.
    // A pattern tests a value: an accessor of a struct runs on the local the input is in, or else on a copy of the struct in a temporary (a field, an element,
    // a member the pattern around it reads), so that what it writes is not seen in the place the value was read from
    private BoundExpr Members(BoundExpr holder, BoundPropertyPattern p)
    {
        var origin = p.Pos;
        var type = TypeSym.BoolType;
        if (holder.Type.IsValueType && !Simple(holder) && CallsAccessor(p))
        {
            var held = new List<BoundStat>();
            var copy = Temp(holder, held);
            return new BoundSequence(held, Members(copy, p), type, origin);
        }
        BoundExpr? test = null;
        foreach (var m in p.Members)
        {
            if (Reads(m.Pattern, m.Type) == 0) continue;
            BoundExpr value;
            if (m.Member.Builtin != "") value = new BoundBuiltinMember(holder, m.Member, m.Type, origin);
            // The accessor of a struct runs on the local the struct is in (above)
            else if (m.Accessed) value = new PropertyPlace(holder.Type.IsValueType ? new PlaceArg((Place)holder, holder.Type, holder.Pos) : holder, m.Member, null, m.Type, origin);
            else if (holder.Type.IsValueType) value = new StructFieldPlace(holder, m.Member, m.Type, origin);
            else value = new FieldPlace(holder, m.Member, m.Type, origin);
            if (m.Accessed && holder.Type.IsValueType && LocalFacts.Mutates(m.Member)) Changed(holder);
            BoundExpr matched;
            if (Reads(m.Pattern, m.Type) <= 1) matched = Test(value, m.Pattern);
            else
            {
                var read = new List<BoundStat>();
                var member = Temp(value, read);
                matched = new BoundSequence(read, Test(member, m.Pattern), type, origin);
            }
            test = test == null ? matched : new BoundBinary(BoundBinaryOp.BoolAnd, test, matched, type, origin);
        }
        return test != null ? test : True(origin);
    }

    // Whether a property pattern calls the get accessor of a member it reads
    private static bool CallsAccessor(BoundPropertyPattern p)
    {
        foreach (var m in p.Members)
        {
            if (m.Accessed && m.Member.Builtin == "" && Reads(m.Pattern, m.Type) > 0) return true;
        }
        return false;
    }

    // ---- Temporaries ----

    private LocalSym NewLocal(TypeSym type)
    {
        var local = new LocalSym(Names.Temp("p" + _temps), type);
        _temps++;
        _made.Add(local);
        return local;
    }

    // A get accessor that can change a struct is called on holder, inside a test. When holder is in a temporary of this pass, that temporary is written
    // after its declaration (LocalSym.WrittenAfterInit): the binder says so of its own locals, and the order pass reads it
    private void Changed(BoundExpr holder)
    {
        var root = holder;
        while (true)
        {
            if (root is StructFieldPlace part) root = part.Recv;
            else if (root is PlaceArg variable) root = variable.Place;
            else if (root is PropertyPlace property && property.Recv != null && property.Recv.Type.IsValueType) root = property.Recv;
            else break;
        }
        if (root is LocalPlace local && _made.Contains(local.Local)) local.Local.WrittenAfterInit = true;
    }

    /// <summary>この pass の新しい temporary に value を置く。宣言は acc に足す。</summary>
    public BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = NewLocal(value.Type);
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Pos));
        return new LocalPlace(local, value.Type, value.Pos);
    }

    // ---- Check of the exit form ----

    /// <summary>desugar の出口の検査: rule が足した local (core が宣言し、closed が宣言しない local) は、それを宣言する sequence、scope、labeled statement、loop の中でだけ読まれる。
    /// rule はそれらの node の直下で local を宣言し、その node の外に local を読む式を置かない。違反した所の説明を返す (無ければ "")。
    /// stage Core に無い kind は BoundVerifier が確かめる。</summary>
    public static string Violation(BoundBlock closed, BoundBlock core)
    {
        var walk = new RuleLocals(closed, core);
        walk.Walk(core);
        return walk.Found;
    }
}

// The walk of Desugar.Violation over a tree of the stage Core
internal sealed class RuleLocals
{
    // The locals the tree declares that the tree before desugar does not: the locals a rule added
    private readonly HashSet<LocalSym> _added = new HashSet<LocalSym>();
    // The node (its number) that declares each local a rule added, and the numbers of the nodes the walk is inside
    private readonly Dictionary<LocalSym, int> _home = new Dictionary<LocalSym, int>();
    private readonly List<int> _inside = new List<int>();
    private int _nodes;
    // The locals the tree before desugar declares, and where Collect puts what it finds
    private readonly HashSet<LocalSym> _before = new HashSet<LocalSym>();
    private HashSet<LocalSym> _into;
    // The walks of one child, made once: BoundNodes.Each gives them each child of a node
    private readonly System.Action<object> _collect;
    private readonly System.Action<object> _walk;
    public string Found = "";

    public RuleLocals(BoundBlock closed, BoundBlock core)
    {
        _collect = x => Collect(x);
        _walk = x => Walk(x);
        _into = _before;
        Collect(closed);
        _into = _added;
        Collect(core);
    }

    private void Collect(object node)
    {
        if (node is BoundLocalDecl decl && !_before.Contains(decl.Local)) _into.Add(decl.Local);
        BoundNodes.Each(node, _collect);
    }

    // The statements at the top of a node a rule declares its locals in: a local declared there is read inside the node
    private static List<BoundStat>? Top(object node)
    {
        if (node is BoundSequence seq) return seq.Before;
        if (node is BoundScope scope) return scope.Body.Stats;
        if (node is BoundLabeled labeled) return labeled.Body.Stats;
        if (node is BoundLoop loop) return loop.Body.Stats;
        return null;
    }

    public void Walk(object node)
    {
        if (Found != "") return;
        var top = Top(node);
        if (top != null)
        {
            int n = _nodes;
            _nodes++;
            foreach (var s in top)
            {
                if (s is BoundLocalDecl d && _added.Contains(d.Local)) _home[d.Local] = n;
            }
            _inside.Add(n);
            BoundNodes.Each(node, _walk);
            _inside.RemoveAt(_inside.Count - 1);
            return;
        }
        if (node is BoundLocalDecl decl && _added.Contains(decl.Local) && !_home.ContainsKey(decl.Local))
        {
            Found = "the local " + decl.Local.Name + " a rule added is declared outside a sequence, a scope, a labeled statement and a loop";
            return;
        }
        if (node is LocalPlace read && _added.Contains(read.Local))
        {
            int home;
            if (!_home.TryGetValue(read.Local, out home) || !_inside.Contains(home))
            {
                Found = "the local " + read.Local.Name + " a rule added is read outside the node that declares it";
                return;
            }
        }
        BoundNodes.Each(node, _walk);
    }
}
