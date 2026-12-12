"""Generates Compiler/BoundNodes.cs from the records in Compiler/Bound.cs: the child expressions of each bound node, in the order they are evaluated (the order of the record members),
and the node with its child expressions replaced.
Usage: python3 -I Compiler/gen-boundnodes.py (run it after changing the records in Bound.cs)
       python3 -I Compiler/gen-boundnodes.py --check (writes nothing; fails when the generated file is not what Bound.cs gives)"""
import os
import re
import sys

here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, 'Bound.cs'), encoding='utf-8').read()

lines = []
lines.append('// Generated from Compiler/Bound.cs by Compiler/gen-boundnodes.py. Do not edit by hand.')
lines.append('using System.Collections.Generic;')
lines.append('')
lines.append('namespace Tcs;')
lines.append('')
lines.append('public static class BoundNodes')
lines.append('{')
lines.append('    /// <summary>The child expressions of an expression, in the order they are evaluated.</summary>')
lines.append('    public static List<BoundExpr> Operands(BoundExpr node)')
lines.append('    {')
lines.append('        var r = new List<BoundExpr>();')
# The children of these types are not operands: a pattern is not an expression, and the statements of a sequence run before its value.
# LowerPatterns removes the nodes that have them before any pass asks for the operands of one.
# The body of a function value is not an operand either: it runs when the value is called, and each pass goes into it as a body of its own
NOT_OPERANDS = ('BoundPattern', 'List<BoundSwitchArm>', 'List<BoundStat>', 'BoundBlock')
records = []
for m in re.finditer(r'^public record (\w+)\((.*)\) : BoundExpr;', src, re.M):
    name, params = m.group(1), m.group(2)
    children = []
    for p in [x.strip() for x in params.split(',') if x.strip()]:
        typ, fname = p.rsplit(' ', 1)
        if typ in ('BoundExpr', 'BoundExpr?', 'List<BoundExpr>'):
            children.append((typ, fname))
        elif typ in NOT_OPERANDS:
            continue
        elif 'Bound' in typ and not typ.endswith('Op') and not typ.endswith('Kind'):
            raise SystemExit(f'unknown child type {typ} {fname} in {name}')
    # A record with no operand is tested in its place too: the tests run in the order of the records, and a body is mostly made of
    # the ones declared first (a literal, a local). A node of one is answered by the first tests instead of failing the test of every record
    records.append((name, name[len('Bound'):].lower() + 'Node', children))
first = True
for name, v, children in records:
    lines.append(f'        {"if" if first else "else if"} (node is {name}{" " + v if children else ""})')
    first = False
    lines.append('        {')
    for typ, fname in children:
        if typ == 'BoundExpr':
            lines.append(f'            r.Add({v}.{fname});')
        elif typ == 'BoundExpr?':
            lines.append(f'            if ({v}.{fname} != null) r.Add({v}.{fname});')
        else:
            lines.append(f'            foreach (var x in {v}.{fname}) r.Add(x);')
    lines.append('        }')
lines.append('        return r;')
lines.append('    }')
lines.append('')
lines.append('    /// <summary>The expression with each child expression replaced by what f gives for it, in the order they are evaluated. The expression itself when f gives every child back.</summary>')
lines.append('    public static BoundExpr MapOperands(BoundExpr node, System.Func<BoundExpr, BoundExpr> f)')
lines.append('    {')
for name, v, children in records:
    if not children:
        lines.append(f'        if (node is {name}) return node;')
        continue
    lines.append(f'        if (node is {name} {v})')
    lines.append('        {')
    sets = []
    same = []
    for typ, fname in children:
        local = 'new' + fname
        if typ == 'BoundExpr':
            lines.append(f'            var {local} = f({v}.{fname});')
        elif typ == 'BoundExpr?':
            lines.append(f'            var {local} = {v}.{fname} != null ? f({v}.{fname}) : null;')
        else:
            lines.append(f'            var {local} = Map({v}.{fname}, f);')
        sets.append(f'{fname} = {local}')
        same.append(f'{local} == {v}.{fname}')
    lines.append(f'            if ({" && ".join(same)}) return node;')
    lines.append(f'            return {v} with {{ {", ".join(sets)} }};')
    lines.append('        }')
lines.append('        return node;')
lines.append('    }')
lines.append('')
lines.append('    /// <summary>The list with each expression replaced by what f gives for it. The list itself when f gives every expression back.</summary>')
lines.append('    public static List<BoundExpr> Map(List<BoundExpr> list, System.Func<BoundExpr, BoundExpr> f)')
lines.append('    {')
lines.append('        List<BoundExpr>? r = null;')
lines.append('        for (int i = 0; i < list.Count; i++)')
lines.append('        {')
lines.append('            var x = f(list[i]);')
lines.append('            if (r == null)')
lines.append('            {')
lines.append('                if (x == list[i]) continue;')
lines.append('                r = new List<BoundExpr>();')
lines.append('                for (int j = 0; j < i; j++) r.Add(list[j]);')
lines.append('            }')
lines.append('            r.Add(x);')
lines.append('        }')
lines.append('        return r != null ? r : list;')
lines.append('    }')
lines.append('}')
text = '\n'.join(lines) + '\n'

path = os.path.join(here, 'BoundNodes.cs')
if '--check' in sys.argv:
    if open(path, encoding='utf-8').read() != text:
        raise SystemExit('Compiler/BoundNodes.cs is not what Compiler/Bound.cs gives: run python3 -I Compiler/gen-boundnodes.py')
else:
    open(path, 'w', encoding='utf-8').write(text)
