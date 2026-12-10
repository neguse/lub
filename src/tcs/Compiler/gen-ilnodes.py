"""Generates Compiler/IlNodes.cs from the records in Compiler/Il.cs.
Writes the children of IL nodes (Children) and the text for diagnostics (Dump) in the order of the record members (excluding Origin).
The Dump form is the same as the old C# version (IlDump.Node in tcsvm/Emitter, which wrote records via reflection): it is used for the fingerprint of lambda bodies.
Also generates Compiler/IlTyped.cs: the copies of a node with its type (Ty), its position (Origin) or its child expressions replaced.
Usage: python3 -I Compiler/gen-ilnodes.py (run it after changing the records in Il.cs)
       python3 -I Compiler/gen-ilnodes.py --check (writes nothing; fails when the generated files are not what Il.cs gives)"""
import os
import re
import sys

here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, 'Il.cs'), encoding='utf-8').read()

records = []
exprs = []
stats = []
for m in re.finditer(r'^public record (\w+)\((.*)\)(?: : (\w+))?;', src, re.M):
    name, params = m.group(1), m.group(2)
    if m.group(3) == 'IlExpr':
        exprs.append(name)
    if m.group(3) == 'IlStat':
        stats.append(name)
    fields = []
    for p in [x.strip() for x in params.split(',') if x.strip()]:
        typ, fname = p.rsplit(' ', 1)
        # Ty is not part of the text (the fingerprint of a lambda body does not change with it) and is not a child.
        # Free follows from the body, so it is not part of the text either
        if fname == 'Origin' or fname == 'Ty' or fname == 'Free':
            continue
        fields.append((typ, fname))
    records.append((name, fields))

enums = {}
for m in re.finditer(r'^public enum (\w+)\s*\{(.*?)\}', src, re.M | re.S):
    body = re.sub(r'//.*', '', m.group(2))
    enums[m.group(1)] = [x.strip() for x in body.replace('\n', ' ').split(',') if x.strip()]

NODE = {'IlExpr', 'IlStat', 'IlBlock', 'IlTableEntry'}


def base(t):
    return t.rstrip('?')


def children_code(fields):
    out = []
    for typ, f in fields:
        b = base(typ)
        if b in NODE:
            out.append(f'            if (n.{f} != null) r.Add(n.{f});')
        elif b in ('List<IlExpr>', 'List<IlStat>', 'List<IlTableEntry>'):
            out.append(f'            foreach (var x in n.{f}) r.Add(x);')
        elif b == 'List<IlArm>':
            out.append(f'            foreach (var x in n.{f})\n            {{\n                r.Add(x.Cond);\n                r.Add(x.Body);\n            }}')
        elif b == 'List<IlOverride>':
            out.append(f'            foreach (var x in n.{f}) r.Add(x.Value);')
    return out


def dump_expr(typ, f):
    b = base(typ)
    v = f'n.{f}'
    if b in NODE:
        return f'Dump({v})'
    if b == 'string':
        return f'Str({v})'
    if b == 'IlType':
        return f'TypeStr({v})'
    if b == 'bool':
        return f'({v} ? "True" : "False")'
    if b == 'int':
        return f'("" + {v})'
    if b == 'float':
        return f'IlLiterals.FormatDoubleOfFloat({v})'
    if b in enums:
        return f'{b}Name({v})'
    if b in ('List<IlExpr>', 'List<IlStat>', 'List<IlTableEntry>'):
        return f'Nodes({v})'
    if b == 'List<string>':
        return f'Strs({v})'
    if b == 'List<string?>':
        return f'NullableStrs({v})'
    if b == 'List<IlArm>':
        return f'Arms({v})'
    if b == 'List<IlOverride>':
        return f'Overrides({v})'
    raise SystemExit(f'unknown field type {typ} {f}')


lines = []
lines.append('// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.')
lines.append('using System.Collections.Generic;')
lines.append('')
lines.append('namespace Tcs;')
lines.append('')
lines.append('/// <summary>Child lists (Children) and diagnostic text (Dump) of IL nodes. Members follow the record declaration order (excluding Origin).')
lines.append('/// Dump is used as the fingerprint of a lambda body (the key that maps live closures to the new version on reload).</summary>')
lines.append('public static class IlNodes')
lines.append('{')
lines.append('    /// <summary>Children of a node (IL expressions and statements, IlBlock, IlTableEntry). For an if arm, the condition and the body; for a with override, the value.</summary>')
lines.append('    public static List<object> Children(object node)')
lines.append('    {')
lines.append('        var r = new List<object>();')
first = True
for name, fields in records:
    if name in ('IlArm', 'IlOverride'):
        continue
    code = children_code(fields)
    kw = 'if' if first else 'else if'
    first = False
    lines.append(f'        {kw} (node is {name} n{name})')
    lines.append('        {')
    lines.append(f'            var n = n{name};')
    lines.extend(code)
    lines.append('        }')
lines.append('        return r;')
lines.append('    }')
lines.append('')
lines.append('    /// <summary>The record name of a node (GetType().Name in C#).</summary>')
lines.append('    public static string Name(object node)')
lines.append('    {')
for name, fields in records:
    lines.append(f'        if (node is {name}) return "{name}";')
lines.append('        return "?";')
lines.append('    }')
lines.append('')
lines.append('    public static string Dump(object? node)')
lines.append('    {')
lines.append('        if (node == null) return "null";')
for name, fields in records:
    if name in ('IlArm', 'IlOverride'):
        continue
    lines.append(f'        if (node is {name} n{name})')
    lines.append('        {')
    lines.append(f'            var n = n{name};')
    if name == 'IlLit':
        # A literal writes only its kind and display value (IlLiterals.Display)
        lines.append('            return "IlLit(" + IlLitKindName(n.Kind) + ", " + IlLiterals.Display(n) + ")";')
    elif name == 'IlBlock':
        lines.append('            var stats = new List<string>();')
        lines.append('            foreach (var s in n.Stats) stats.Add(Dump(s));')
        lines.append('            return "{ " + string.Join("; ", stats) + " }";')
    else:
        parts = ' + ", " + '.join(dump_expr(t, f) for t, f in fields) if fields else '""'
        lines.append(f'            return "{name}(" + {parts} + ")";')
    lines.append('        }')
lines.append('        return "?";')
lines.append('    }')
lines.append('')
lines.append('    private static string Str(string? s) => s == null ? "null" : "\\"" + s + "\\"";')
lines.append('')
lines.append('    // A type is written as its display name')
lines.append('    private static string TypeStr(IlType? t) => t == null ? "null" : Str(t.Text);')
lines.append('')
for name, elem in (('Strs', 'string'), ('NullableStrs', 'string?')):
    lines.append(f'    private static string {name}(List<{elem}> items)')
    lines.append('    {')
    lines.append('        var parts = new List<string>();')
    lines.append('        foreach (var s in items) parts.Add(Str(s));')
    lines.append('        return "[" + string.Join(", ", parts) + "]";')
    lines.append('    }')
    lines.append('')
for kind in ('IlExpr', 'IlStat', 'IlTableEntry'):
    lines.append(f'    private static string Nodes(List<{kind}> items)')
    lines.append('    {')
    lines.append('        var parts = new List<string>();')
    lines.append('        foreach (var x in items) parts.Add(Dump(x));')
    lines.append('        return "[" + string.Join(", ", parts) + "]";')
    lines.append('    }')
    lines.append('')
lines.append('    // In the C# version, if arms and with overrides are tuples')
lines.append('    private static string Arms(List<IlArm> items)')
lines.append('    {')
lines.append('        var parts = new List<string>();')
lines.append('        foreach (var x in items) parts.Add("(" + Dump(x.Cond) + ", " + Dump(x.Body) + ")");')
lines.append('        return "[" + string.Join(", ", parts) + "]";')
lines.append('    }')
lines.append('')
lines.append('    private static string Overrides(List<IlOverride> items)')
lines.append('    {')
lines.append('        var parts = new List<string>();')
lines.append('        foreach (var x in items) parts.Add("(" + Str(x.Name) + ", " + Dump(x.Value) + ")");')
lines.append('        return "[" + string.Join(", ", parts) + "]";')
lines.append('    }')
for ename, members in enums.items():
    lines.append('')
    lines.append(f'    public static string {ename}Name({ename} v)')
    lines.append('    {')
    for mbr in members:
        mname = mbr.split('=')[0].strip()
        lines.append(f'        if (v == {ename}.{mname}) return "{mname}";')
    lines.append('        return "" + (int)v;')
    lines.append('    }')
lines.append('}')
outputs = {'IlNodes.cs': '\n'.join(lines) + '\n'}

fields_of = dict(records)
EXPR_HOLDERS = ('IlExpr', 'List<IlExpr>', 'List<IlTableEntry>', 'List<IlOverride>')
STAT_HOLDERS = ('IlBlock', 'IlStat', 'List<IlStat>', 'List<IlArm>')


def holds_statements(name):
    return any(base(t) in STAT_HOLDERS for t, _ in fields_of[name])


def map_fields(name):
    """The lines that build the copy of n with every child mapped, or None when the record has no child."""
    code = []
    sets = []
    for typ, f in fields_of[name]:
        b = base(typ)
        v = 'c' + f
        opt = typ.endswith('?')
        if b == 'IlExpr':
            code.append(f'            var {v} = n.{f} != null ? m.Expr(n.{f}) : null;' if opt else f'            var {v} = m.Expr(n.{f});')
        elif b == 'IlBlock':
            code.append(f'            var {v} = n.{f} != null ? MapBlock(n.{f}, m) : null;' if opt else f'            var {v} = MapBlock(n.{f}, m);')
        elif b == 'List<IlStat>':
            code.append(f'            var {v} = m.Stats(n.{f});')
        elif b == 'List<IlExpr>':
            code.append(f'            var {v} = MapList(n.{f}, m);')
        elif b == 'List<IlTableEntry>':
            code.append(f'            var {v} = new List<IlTableEntry>();')
            code.append(f'            foreach (var x in n.{f})\n            {{\n                var key = x.Key != null ? m.Expr(x.Key) : null;\n                {v}.Add(x with {{ Key = key, Value = m.Expr(x.Value) }});\n            }}')
        elif b == 'List<IlOverride>':
            code.append(f'            var {v} = new List<IlOverride>();')
            code.append(f'            foreach (var x in n.{f}) {v}.Add(x with {{ Value = m.Expr(x.Value) }});')
        elif b == 'List<IlArm>':
            code.append(f'            var {v} = new List<IlArm>();')
            code.append(f'            foreach (var x in n.{f})\n            {{\n                var cond = m.Expr(x.Cond);\n                {v}.Add(new IlArm(cond, MapBlock(x.Body, m)));\n            }}')
        else:
            continue
        sets.append(f'{f} = {v}')
    if not code:
        return None
    code.insert(0, '            int before = m.Changes();')
    code.append('            if (m.Changes() == before) return n;')
    code.append(f'            return n with {{ {", ".join(sets)} }};')
    return code


typed = []
typed.append('// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.')
typed.append('using System.Collections.Generic;')
typed.append('')
typed.append('namespace Tcs;')
typed.append('')
typed.append('// Copies of a node with one thing replaced (the records are immutable)')
typed.append('public static class IlTyped')
typed.append('{')
typed.append('    // The expression with its type set')
typed.append('    public static IlExpr With(IlExpr e, IlType ty)')
typed.append('    {')
for name in exprs:
    typed.append(f'        if (e is {name} n{name}) return n{name} with {{ Ty = ty }};')
typed.append('        return e;')
typed.append('    }')
typed.append('')
typed.append('    // The expression with only its position replaced')
typed.append('    public static IlExpr WithOrigin(IlExpr e, IlPos? origin)')
typed.append('    {')
for name in exprs:
    typed.append(f'        if (e is {name} n{name}) return n{name} with {{ Origin = origin }};')
typed.append('        return e;')
typed.append('    }')
typed.append('')
typed.append('    // The statement with only its position replaced')
typed.append('    public static IlStat WithOrigin(IlStat s, IlPos? origin)')
typed.append('    {')
for name in stats:
    typed.append(f'        if (s is {name} n{name}) return n{name} with {{ Origin = origin }};')
typed.append('        return s;')
typed.append('    }')
typed.append('')
typed.append('    // The child expressions of an expression, in the order of the record members (a table entry gives its key, if any, and its value).')
typed.append('    // An expression that holds statements (an IIFE, a closure) gives none: its inside is not a list of expressions')
typed.append('    public static List<IlExpr> Children(IlExpr e)')
typed.append('    {')
typed.append('        var r = new List<IlExpr>();')
for name in exprs:
    if holds_statements(name):
        continue
    code = []
    for typ, f in fields_of[name]:
        b = base(typ)
        if b == 'IlExpr' and typ.endswith('?'):
            code.append(f'            if (n.{f} != null) r.Add(n.{f});')
        elif b == 'IlExpr':
            code.append(f'            r.Add(n.{f});')
        elif b == 'List<IlExpr>':
            code.append(f'            foreach (var x in n.{f}) r.Add(x);')
        elif b == 'List<IlTableEntry>':
            code.append(f'            foreach (var x in n.{f})\n            {{\n                if (x.Key != null) r.Add(x.Key);\n                r.Add(x.Value);\n            }}')
        elif b == 'List<IlOverride>':
            code.append(f'            foreach (var x in n.{f}) r.Add(x.Value);')
    if not code:
        continue
    typed.append(f'        if (e is {name} n{name})')
    typed.append('        {')
    typed.append(f'            var n = n{name};')
    typed.extend(code)
    typed.append('            return r;')
    typed.append('        }')
typed.append('        return r;')
typed.append('    }')
typed.append('')
typed.append('    // The expression with its child expressions replaced by k (as many and in the same order as Children gives)')
typed.append('    public static IlExpr WithChildren(IlExpr e, List<IlExpr> k)')
typed.append('    {')
for name in exprs:
    if holds_statements(name):
        continue
    code = []
    sets = []
    for typ, f in fields_of[name]:
        b = base(typ)
        v = 'c' + f
        if b == 'IlExpr' and typ.endswith('?'):
            code.append(f'            IlExpr? {v} = null;')
            code.append(f'            if (n.{f} != null)\n            {{\n                {v} = k[at];\n                at++;\n            }}')
        elif b == 'IlExpr':
            code.append(f'            var {v} = k[at];')
            code.append('            at++;')
        elif b == 'List<IlExpr>':
            code.append(f'            var {v} = new List<IlExpr>();')
            code.append(f'            for (int i = 0; i < n.{f}.Count; i++)\n            {{\n                {v}.Add(k[at]);\n                at++;\n            }}')
        elif b == 'List<IlTableEntry>':
            code.append(f'            var {v} = new List<IlTableEntry>();')
            code.append(f'            foreach (var x in n.{f})\n            {{\n                IlExpr? key = null;\n                if (x.Key != null)\n                {{\n                    key = k[at];\n                    at++;\n                }}\n                {v}.Add(x with {{ Key = key, Value = k[at] }});\n                at++;\n            }}')
        elif b == 'List<IlOverride>':
            code.append(f'            var {v} = new List<IlOverride>();')
            code.append(f'            foreach (var x in n.{f})\n            {{\n                {v}.Add(x with {{ Value = k[at] }});\n                at++;\n            }}')
        else:
            continue
        sets.append(f'{f} = {v}')
    if not code:
        continue
    typed.append(f'        if (e is {name} n{name})')
    typed.append('        {')
    typed.append(f'            var n = n{name};')
    typed.append('            int at = 0;')
    typed.extend(code)
    typed.append(f'            return n with {{ {", ".join(sets)} }};')
    typed.append('        }')
typed.append('        return e;')
typed.append('    }')
typed.append('')
typed.append('    // The expression with each child expression replaced by m.Expr of it and each list of statements by m.Stats of it.')
typed.append('    // Unlike WithChildren, this reaches into an expression that holds statements (an IIFE, a closure).')
typed.append('    // When m changed nothing (m.Changes() did not grow), this is e itself: a tree that stays the same is not copied')
typed.append('    public static IlExpr MapChildren(IlExpr e, IlMap m)')
typed.append('    {')
for name in exprs:
    lines = map_fields(name)
    if lines is None:
        continue
    typed.append(f'        if (e is {name} n{name})')
    typed.append('        {')
    typed.append(f'            var n = n{name};')
    typed.extend(lines)
    typed.append('        }')
typed.append('        return e;')
typed.append('    }')
typed.append('')
typed.append('    // The statement with each child expression replaced by m.Expr of it and each list of statements by m.Stats of it')
typed.append('    public static IlStat MapChildren(IlStat s, IlMap m)')
typed.append('    {')
for name in stats:
    lines = map_fields(name)
    if lines is None:
        continue
    typed.append(f'        if (s is {name} n{name})')
    typed.append('        {')
    typed.append(f'            var n = n{name};')
    typed.extend(lines)
    typed.append('        }')
typed.append('        return s;')
typed.append('    }')
typed.append('')
typed.append('    public static IlBlock MapBlock(IlBlock b, IlMap m)')
typed.append('    {')
typed.append('        int before = m.Changes();')
typed.append('        var stats = m.Stats(b.Stats);')
typed.append('        return m.Changes() == before ? b : new IlBlock(stats);')
typed.append('    }')
typed.append('')
typed.append('    // The list with each expression replaced by m.Expr of it; the list itself when m changed none')
typed.append('    public static List<IlExpr> MapList(List<IlExpr> list, IlMap m)')
typed.append('    {')
typed.append('        List<IlExpr>? r = null;')
typed.append('        for (int i = 0; i < list.Count; i++)')
typed.append('        {')
typed.append('            int before = m.Changes();')
typed.append('            var x = m.Expr(list[i]);')
typed.append('            if (r == null && m.Changes() != before)')
typed.append('            {')
typed.append('                r = new List<IlExpr>();')
typed.append('                for (int j = 0; j < i; j++) r.Add(list[j]);')
typed.append('            }')
typed.append('            if (r != null) r.Add(x);')
typed.append('        }')
typed.append('        return r != null ? r : list;')
typed.append('    }')
typed.append('}')
typed.append('')
typed.append('// What MapChildren puts in place of the children of a node')
typed.append('public interface IlMap')
typed.append('{')
typed.append('    IlExpr Expr(IlExpr e);')
typed.append('    List<IlStat> Stats(List<IlStat> stats);')
typed.append('    // A count that grows every time Expr or Stats gives something other than what it was given')
typed.append('    int Changes();')
typed.append('}')
outputs['IlTyped.cs'] = '\n'.join(typed) + '\n'

if sys.argv[1:] == ['--check']:
    stale = []
    for file, text in outputs.items():
        with open(os.path.join(here, file), encoding='utf-8', newline='') as f:
            if f.read() != text:
                stale.append(file)
    if stale:
        raise SystemExit('stale generated files (run python3 -I src/tcs/Compiler/gen-ilnodes.py): ' + ', '.join(stale))
else:
    for file, text in outputs.items():
        with open(os.path.join(here, file), 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
print(f'{len(records)} records, {len(enums)} enums')
