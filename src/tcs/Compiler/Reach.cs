using System.Collections.Generic;

namespace Tcs;

// What control reaches in a body, as C# decides it (§13.2): from the statements and from conditions that are constants, not from what a condition computes.
// A bound body has no throw and no goto, so control leaves a statement before its end only by a return, a break or a continue.
// It reads the bound tree the binder gives, before any lowering. The body of a lambda in the body is a body of its own, which the walk does not enter.
// This is the one place that decides what control reaches: the binder asks it for a lambda body whose return type it infers, and the flow analysis for every body.
public sealed class Reach
{
    // The switch sections whose end control reaches, in the order the walk meets them (null: none). C# reports each (CS0163)
    private List<BoundSwitchSection>? _fallThrough;
    // For each loop or switch the walk is inside: whether a break to it is reached, and (a loop) whether a continue to it is reached
    private readonly List<bool> _broke = new List<bool>();
    private readonly List<bool> _continued = new List<bool>();
    private readonly List<bool> _isLoop = new List<bool>();

    // Whether control reaches the end of a body whose start it reaches
    public static bool EndReachable(BoundBlock body) => new Reach().Block(body);

    // Whether control reaches the end of a body whose start it reaches, and the switch sections in it whose end control reaches (null: none)
    public static bool EndReachable(BoundBlock body, out List<BoundSwitchSection>? fallThrough)
    {
        var r = new Reach();
        bool end = r.Block(body);
        fallThrough = r._fallThrough;
        return end;
    }

    // The statements after one whose end control does not reach are not reached, nor are the jumps in them
    private bool Block(BoundBlock block)
    {
        foreach (var s in block.Stats)
        {
            if (!Stat(s)) return false;
        }
        return true;
    }

    private bool Stat(BoundStat s)
    {
        if (s is BoundIf branch)
        {
            bool then = !IsConstant(branch.Cond, false) && Block(branch.Then);
            bool otherwise = !IsConstant(branch.Cond, true) && (branch.Else == null || Block(branch.Else));
            return then || otherwise;
        }
        if (s is BoundWhile loop)
        {
            Push(true);
            if (!IsConstant(loop.Cond, false)) Block(loop.Body);
            return Pop() || !IsConstant(loop.Cond, true);
        }
        if (s is BoundDoWhile repeat)
        {
            Push(true);
            bool end = Block(repeat.Body);
            // A continue goes to the test
            end = end || _continued[_continued.Count - 1];
            return Pop() || end && !IsConstant(repeat.Cond, true);
        }
        if (s is BoundCount count) return Loop(count.Body);
        if (s is BoundForeach each) return Loop(each.Body);
        if (s is BoundScope scope) return Block(scope.Body);
        if (s is BoundSwitch choice) return Switch(choice);
        if (s is BoundBreak)
        {
            Jump(false);
            return false;
        }
        if (s is BoundContinue)
        {
            Jump(true);
            return false;
        }
        // The fault of a switch expression none of whose arms matched (after the patterns are lowered) does not return either
        return !(s is BoundReturn || s is BoundNoMatch);
    }

    // A loop whose condition is not a constant: its end is reached
    private bool Loop(BoundBlock body)
    {
        Push(true);
        Block(body);
        Pop();
        return true;
    }

    private bool Switch(BoundSwitch choice)
    {
        Push(false);
        // Whether some section always runs: then control leaves the switch only by a break
        bool always = false;
        var constant = ConstantOf(choice.Input);
        foreach (var section in choice.Sections)
        {
            bool reached = true;
            if (constant != null)
            {
                int match = SectionMatch(section, constant);
                if (match == 0) reached = false;
                else if (match == 2) always = true;
            }
            if (section.Default || AlwaysRuns(section, choice.Input.Type)) always = true;
            // Control must not reach the end of a section, so only the breaks in it lead out of the switch
            if (reached && Block(section.Body))
            {
                if (_fallThrough == null) _fallThrough = new List<BoundSwitchSection>();
                _fallThrough.Add(section);
            }
        }
        return Pop() || !always;
    }

    private void Push(bool isLoop)
    {
        _broke.Add(false);
        _continued.Add(false);
        _isLoop.Add(isLoop);
    }

    // Leaves the innermost target, and gives whether a break to it is reached
    private bool Pop()
    {
        int top = _broke.Count - 1;
        bool b = _broke[top];
        _broke.RemoveAt(top);
        _continued.RemoveAt(top);
        _isLoop.RemoveAt(top);
        return b;
    }

    // A break goes to the innermost loop or switch, a continue to the innermost loop
    private void Jump(bool loopOnly)
    {
        int i = _broke.Count - 1;
        if (loopOnly)
        {
            while (i >= 0 && !_isLoop[i]) i--;
        }
        if (i < 0) return;
        if (loopOnly) _continued[i] = true;
        else _broke[i] = true;
    }

    // ---- What C# takes as constant where it decides what control reaches ----

    // The value of an expression C# takes as a constant where it decides what is reachable: a literal, or a const local. Null for any other expression
    public static ConstValue? ConstantOf(BoundExpr e)
    {
        if (e is BoundConst lit) return lit.Value;
        if (e is LocalPlace local && local.Local.IsConst) return local.Local.ConstVal;
        return null;
    }

    public static bool IsConstant(BoundExpr e, bool value)
    {
        var c = ConstantOf(e);
        return c != null && c.Kind == ConstKind.Bool && c.B == value;
    }

    // Whether a case of the section with no `when` matches every input of the type
    public static bool AlwaysRuns(BoundSwitchSection section, TypeSym input)
    {
        foreach (var c in section.Cases)
        {
            if (c.When == null && AlwaysMatches(c.Pattern, input)) return true;
        }
        return false;
    }

    // Whether a pattern matches every input of the type: `var x` and `_`, a value type on an input of that type, and `{ }` on an input of a value type that is not a `T?`
    public static bool AlwaysMatches(BoundPattern pattern, TypeSym input)
    {
        if (pattern is BoundDiscardPattern) return true;
        bool value = input.IsValueType && !input.IsNullable;
        if (pattern is BoundTypePattern type) return value && type.Target.Canon == input.Canon;
        if (pattern is BoundPropertyPattern property) return value && property.Members.Count == 0 && (property.Target == null || property.Target.Canon == input.Canon);
        return false;
    }

    // The cases of a section against the constant input v: 0 when none is v, 1 when one may match, 2 when one is v with no `when`
    public static int SectionMatch(BoundSwitchSection section, ConstValue v)
    {
        if (section.Default) return 1;
        int result = 0;
        foreach (var c in section.Cases)
        {
            var value = c.Pattern is BoundConstPattern constant ? constant.Value.Value : null;
            if (value == null || value.Kind == ConstKind.Null) return 1;
            if (SameConst(value, v)) result = c.When == null ? 2 : 1;
        }
        return result;
    }

    private static bool SameConst(ConstValue a, ConstValue b)
    {
        if (a.Kind != b.Kind) return false;
        switch (a.Kind)
        {
            case ConstKind.Int: return a.I == b.I;
            case ConstKind.Bool: return a.B == b.B;
            case ConstKind.String: return a.S == b.S;
            // A constant pattern compares as object.Equals does: NaN is NaN
            case ConstKind.Float: return a.F == b.F || a.IsNaN() && b.IsNaN();
        }
        return false;
    }
}
