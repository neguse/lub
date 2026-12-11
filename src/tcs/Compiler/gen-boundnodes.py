"""Generates Compiler/BoundNodes.cs from the records in Compiler/Bound.cs: the child expressions of each bound node, in the order they are evaluated (the order of the record members).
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
first = True
for m in re.finditer(r'^public record (\w+)\((.*)\) : BoundExpr;', src, re.M):
    name, params = m.group(1), m.group(2)
    v = name[len('Bound'):].lower() + 'Node'
    code = []
    for p in [x.strip() for x in params.split(',') if x.strip()]:
        typ, fname = p.rsplit(' ', 1)
        if typ == 'BoundExpr':
            code.append(f'            r.Add({v}.{fname});')
        elif typ == 'BoundExpr?':
            code.append(f'            if ({v}.{fname} != null) r.Add({v}.{fname});')
        elif typ == 'List<BoundExpr>':
            code.append(f'            foreach (var x in {v}.{fname}) r.Add(x);')
        elif 'Bound' in typ and not typ.endswith('Op') and not typ.endswith('Kind'):
            raise SystemExit(f'unknown child type {typ} {fname} in {name}')
    if not code:
        continue
    lines.append(f'        {"if" if first else "else if"} (node is {name} {v})')
    first = False
    lines.append('        {')
    lines.extend(code)
    lines.append('        }')
lines.append('        return r;')
lines.append('    }')
lines.append('}')
text = '\n'.join(lines) + '\n'

path = os.path.join(here, 'BoundNodes.cs')
if '--check' in sys.argv:
    if open(path, encoding='utf-8').read() != text:
        raise SystemExit('Compiler/BoundNodes.cs is not what Compiler/Bound.cs gives: run python3 -I Compiler/gen-boundnodes.py')
else:
    open(path, 'w', encoding='utf-8').write(text)
