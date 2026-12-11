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
    if children:
        records.append((name, name[len('Bound'):].lower() + 'Node', children))
first = True
for name, v, children in records:
    lines.append(f'        {"if" if first else "else if"} (node is {name} {v})')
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
lines.append('    /// <summary>The expression with each child expression replaced by what f gives for it, in the order they are evaluated.</summary>')
lines.append('    public static BoundExpr MapOperands(BoundExpr node, System.Func<BoundExpr, BoundExpr> f)')
lines.append('    {')
for name, v, children in records:
    lines.append(f'        if (node is {name} {v})')
    lines.append('        {')
    sets = []
    for typ, fname in children:
        local = 'new' + fname
        if typ == 'BoundExpr':
            lines.append(f'            var {local} = f({v}.{fname});')
        elif typ == 'BoundExpr?':
            lines.append(f'            var {local} = {v}.{fname} != null ? f({v}.{fname}) : null;')
        else:
            lines.append(f'            var {local} = new List<BoundExpr>();')
            lines.append(f'            foreach (var x in {v}.{fname}) {local}.Add(f(x));')
        sets.append(f'{fname} = {local}')
    lines.append(f'            return {v} with {{ {", ".join(sets)} }};')
    lines.append('        }')
lines.append('        return node;')
lines.append('    }')
lines.append('}')
text = '\n'.join(lines) + '\n'

path = os.path.join(here, 'BoundNodes.cs')
if '--check' in sys.argv:
    if open(path, encoding='utf-8').read() != text:
        raise SystemExit('Compiler/BoundNodes.cs is not what Compiler/Bound.cs gives: run python3 -I Compiler/gen-boundnodes.py')
else:
    open(path, 'w', encoding='utf-8').write(text)
