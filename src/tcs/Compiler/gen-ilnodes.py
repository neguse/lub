"""Generates Compiler/IlNodes.cs from the records in Compiler/Il.cs.
Writes the children of IL nodes (Children, Each), the text for diagnostics (Dump) in the order of the record members (excluding Origin),
and the hash of a tree (IlHash).
The Dump form is the same as the old C# version (IlDump.Node in tcsvm/Emitter, which wrote records via reflection): it is used for the fingerprint of lambda bodies.
Also generates Compiler/IlTyped.cs: the copies of a node with its type (Ty) or its position (Origin) replaced, and the child expressions of an expression.
Usage: python3 -I Compiler/gen-ilnodes.py (run it after changing the records in Il.cs)
       python3 -I Compiler/gen-ilnodes.py --check (writes nothing; fails when the generated files are not what Il.cs gives)"""
import os
import re
import sys
import zlib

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
        # Free follows from the body, so it is not part of the text either. Ordinal is where a closure is among those of its body, not what it is:
        # the fingerprint of a closure, and of a closure around it, stays the same when another closure is written before it
        if fname == 'Origin' or fname == 'Ty' or fname == 'Free' or fname == 'Ordinal':
            continue
        fields.append((typ, fname))
    records.append((name, fields))

enums = {}
for m in re.finditer(r'^public enum (\w+)\s*\{(.*?)\}', src, re.M | re.S):
    body = re.sub(r'//.*', '', m.group(2))
    enums[m.group(1)] = [x.strip() for x in body.replace('\n', ' ').split(',') if x.strip()]

NODE = {'IlExpr', 'IlStat', 'IlBlock'}
# The records a body is mostly made of. Children tests these first, in this order, and then the others in the order they are declared:
# a node is found by testing one record after another, and most nodes are one of these
COMMON = ['IlVar', 'IlLit', 'IlBin', 'IlField', 'IlNonNull', 'IlBlock', 'IlLocal', 'IlInvoke', 'IlCall', 'IlReturn', 'IlIf', 'IlAssign', 'IlCallStat', 'IlStaticCall']


def common_first(names):
    return [n for n in COMMON if n in names] + [n for n in names if n not in COMMON]


def base(t):
    return t.rstrip('?')


def children_code(fields):
    out = []
    for typ, f in fields:
        b = base(typ)
        if b in NODE:
            out.append(f'            if (n.{f} != null) r.Add(n.{f});')
        elif b in ('List<IlExpr>', 'List<IlStat>'):
            out.append(f'            foreach (var x in n.{f}) r.Add(x);')
        elif b == 'List<IlPair>':
            out.append(f'            foreach (var x in n.{f})\n            {{\n                r.Add(x.Key);\n                r.Add(x.Value);\n            }}')
        elif b == 'List<IlArm>':
            out.append(f'            foreach (var x in n.{f})\n            {{\n                r.Add(x.Cond);\n                r.Add(x.Body);\n            }}')
        elif b == 'List<IlOverride>':
            out.append(f'            foreach (var x in n.{f}) r.Add(x.Value);')
    return out


# How the reference a record holds is written: the name of the member, the owner and the name, the name of the entry of the host, or the name of the type
REF_TEXT = {'IlStaticField': 'pair', 'IlStaticCall': 'pair', 'IlMethodGroup': 'pair', 'IlHostCall': 'full', 'IlHostValue': 'full', 'IlCast': 'owner'}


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
    if b == 'IlLabel':
        return f'("L" + {v}.Number)'
    if b == 'IlRef':
        return f'Str({v}.Name)'
    if b == 'BuiltinOp':
        return f'Str(BuiltinTable.Row({v}).Name)'
    if b in enums:
        return f'{b}Name({v})'
    if b in ('List<IlExpr>', 'List<IlStat>'):
        return f'Nodes({v})'
    if b == 'List<IlPair>':
        return f'Pairs({v})'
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
lines.append('using TinySystem.Text;')
lines.append('')
lines.append('namespace Tcs;')
lines.append('')
lines.append('/// <summary>Child lists (Children) and diagnostic text (Dump) of IL nodes. Members follow the record declaration order (excluding Origin).')
lines.append('/// Dump is used as the fingerprint of a lambda body (the key that maps live closures to the new version on reload).</summary>')
lines.append('public static class IlNodes')
lines.append('{')
lines.append('    /// <summary>Children of a node (IL expressions and statements, IlBlock). For an if arm, the condition and the body; for a pair, the key and the value; for a member that is set, the value.</summary>')
lines.append('    public static List<object> Children(object node)')
lines.append('    {')
lines.append('        var r = new List<object>();')
first = True
for name in common_first([n for n, _ in records]):
    fields = dict(records)[name]
    if name in ('IlArm', 'IlOverride', 'IlPair'):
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
lines.append('    /// <summary>Gives each child of a node to f, in the order of Children. A walk of every node uses this: it makes no list for a node.</summary>')
lines.append('    public static void Each(object node, System.Action<object> f)')
lines.append('    {')
first = True
for name in common_first([n for n, _ in records]):
    fields = dict(records)[name]
    if name in ('IlArm', 'IlOverride', 'IlPair'):
        continue
    code = [c.replace('r.Add(', 'f(') for c in children_code(fields)]
    kw = 'if' if first else 'else if'
    first = False
    if not code:
        lines.append(f'        {kw} (node is {name})')
        lines.append('        {')
        lines.append('        }')
        continue
    lines.append(f'        {kw} (node is {name} n{name})')
    lines.append('        {')
    lines.append(f'            var n = n{name};')
    lines.extend(code)
    lines.append('        }')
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
    if name in ('IlArm', 'IlOverride', 'IlPair'):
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
    elif name == 'IlNewObj':
        # The type, the arguments, the constructor
        lines.append('            return "IlNewObj(" + Str(n.Ctor.Owner) + ", " + Nodes(n.Args) + ", " + Str(n.Ctor.Name) + ")";')
    else:
        texts = []
        for t, f in fields:
            how = REF_TEXT.get(name) if base(t) == 'IlRef' else None
            if how == 'pair':
                texts.append(f'Str(n.{f}.Owner) + ", " + Str(n.{f}.Name)')
            elif how == 'full':
                texts.append(f'Str(n.{f}.Full)')
            elif how == 'owner':
                texts.append(f'Str(n.{f}.Owner)')
            else:
                texts.append(dump_expr(t, f))
        parts = ' + ", " + '.join(texts) if texts else '""'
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
for kind in ('IlExpr', 'IlStat'):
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
lines.append('    private static string Pairs(List<IlPair> items)')
lines.append('    {')
lines.append('        var parts = new List<string>();')
lines.append('        foreach (var x in items) parts.Add("(" + Dump(x.Key) + ", " + Dump(x.Value) + ")");')
lines.append('        return "[" + string.Join(", ", parts) + "]";')
lines.append('    }')
lines.append('')
lines.append('    private static string Overrides(List<IlOverride> items)')
lines.append('    {')
lines.append('        var parts = new List<string>();')
lines.append('        foreach (var x in items) parts.Add("(" + Str(x.Member.Name) + ", " + Dump(x.Value) + ")");')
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

# ---- The hash ----
# Each node is its record (its number in Il.cs), then its members in order. A child is not in the members (the walk gives it after the node, in the order of Each):
# a list of children is its count, an optional child whether it is there. A part of a node (an arm, a pair, a member that is set) gives its children to the walk in its place,
# and what else it has (the member of an override) is a member of the node
PART_CHILDREN = {'IlArm': 2, 'IlPair': 2, 'IlOverride': 1}
SCALAR = {
    'string': 'Str({})', 'int': '_h.Int({})', 'float': '_h.Float({})', 'bool': '_h.Int({} ? 1 : 0)',
    'IlType': 'Type({})', 'IlType?': 'Type({})', 'IlRef': 'Ref({})', 'IlLabel': 'Label({})', 'IlPos?': 'Pos({})',
    'List<string>': 'Strs({})', 'List<string?>': 'NullableStrs({})', 'List<IlOverride>': 'Overrides({})',
    # The operation of a built-in call: its number in the table (BuiltinTable.cs), which the table's hash pins
    'BuiltinOp': '_h.Int((int){})',
}
all_fields = {}
for m in re.finditer(r'^public record (\w+)\((.*)\)(?: : (\w+))?;', src, re.M):
    all_fields[m.group(1)] = [tuple(p.strip().rsplit(' ', 1)) for p in m.group(2).split(',') if p.strip()]


def il_hash_field(typ, value):
    b = base(typ)
    if b in NODE:
        return f'_h.Int({value} != null ? 1 : 0);' if typ.endswith('?') else None
    if b in ('List<IlExpr>', 'List<IlStat>', 'List<IlArm>', 'List<IlPair>'):
        return f'_h.Int({value}.Count);'
    if b in enums:
        return f'_h.Int((int){value});'
    if typ not in SCALAR:
        raise SystemExit(f'no hash for the member type {typ}')
    return SCALAR[typ].format(value) + ';'


form = '\n'.join(n + '(' + ', '.join(t for t, f in fs) + ')' for n, fs in all_fields.items()) + '\n' + open(os.path.abspath(__file__), encoding='utf-8').read().replace('\r\n', '\n')
FORMAT = zlib.crc32(form.encode('utf-8')) & 0x7fffffff
names = list(all_fields)
lines.append('')
lines.append('/// <summary>')
lines.append('/// IL の木の hash。node ごとに record の番号と member を入れ、子は IlNodes.Each の順に続けて入れるので、hash が等しい 2 つの木は同じ木である。')
lines.append('/// 型は表示の text、entity の参照は identity (組み込みの member は持ち主と名前)、label は木の中で初めて現れた順の番号、位置は body の先頭 (anchor) からの byte 数で入れる。')
lines.append('/// 1 つの木は Tree で入れる。木を歩く pass は、歩くときに node ごとに Members を呼んでもよい (IlNodes.Each の順に歩くなら Tree と同じ hash になる)。')
lines.append('/// </summary>')
lines.append('public sealed class IlHash')
lines.append('{')
lines.append('    // The format of the hash: gen-ilnodes.py derives it from the records and from how it hashes them, so a change of either changes every hash')
lines.append(f'    public const int Format = {FORMAT};')
lines.append('    private readonly Hasher _h = new Hasher(Format);')
lines.append('    private readonly int _anchor;')
lines.append('    private readonly Dictionary<IlLabel, int> _labels = new Dictionary<IlLabel, int>();')
lines.append('    // The walk of one child, made once: IlNodes.Each gives it each child of a node')
lines.append('    private readonly System.Action<object> _tree;')
lines.append('')
lines.append('    /// <summary>anchor は body の先頭の byte offset。</summary>')
lines.append('    public IlHash(int anchor)')
lines.append('    {')
lines.append('        _anchor = anchor;')
lines.append('        _tree = x => Tree(x);')
lines.append('    }')
lines.append('')
lines.append('    /// <summary>node と、その下の木を入れる。</summary>')
lines.append('    public void Tree(object node)')
lines.append('    {')
lines.append('        Members(node);')
lines.append('        IlNodes.Each(node, _tree);')
lines.append('    }')
lines.append('')
lines.append('    public Hash128 Finish() => _h.Finish();')
lines.append('')
lines.append('    /// <summary>node の record と member を入れる (子は入れない)。</summary>')
lines.append('    public void Members(object node)')
lines.append('    {')
for name in common_first(names):
    if name in PART_CHILDREN:
        continue
    stmts = [x for x in (il_hash_field(t, f'n{name}.{f}') for t, f in all_fields[name]) if x]
    lines.append(f'        if (node is {name}{" n" + name if stmts else ""})')
    lines.append('        {')
    lines.append(f'            _h.Int({names.index(name)});')
    for s in stmts:
        lines.append(f'            {s}')
    lines.append('            return;')
    lines.append('        }')
lines.append('    }')
lines.append('''
    // A type is its kind and its text, which names it whole
    private void Type(IlType? t)
    {
        if (t == null)
        {
            _h.Int(-1);
            return;
        }
        _h.Int((int)t.Kind);
        Str(t.Text);
    }

    // A reference is what it names in which role: the identity of the member or of the type; a member of a built-in type is its owner and its name
    private void Ref(IlRef r)
    {
        _h.Int((int)r.Kind);
        if (r.Member != null && r.Member.Id != null)
        {
            _h.Int(1);
            _h.Hash(r.Member.Id.Hash);
            return;
        }
        if (r.Member == null && r.Type != null)
        {
            _h.Int(2);
            _h.Hash(r.Type.Id.Hash);
            return;
        }
        _h.Int(3);
        Str(r.Owner);
        Str(r.Name);
    }

    private void Overrides(List<IlOverride> overrides)
    {
        _h.Int(overrides.Count);
        foreach (var o in overrides) Ref(o.Member);
    }

    private void Label(IlLabel label)
    {
        int n;
        if (!_labels.TryGetValue(label, out n))
        {
            n = _labels.Count;
            _labels[label] = n;
        }
        _h.Int(n);
    }

    // A position is where it is in the body; none is -1
    private void Pos(IlPos? p) => _h.Int(p != null ? p.Pos - _anchor : -1);

    private void Strs(List<string> items)
    {
        _h.Int(items.Count);
        foreach (var s in items) Str(s);
    }

    private void NullableStrs(List<string?> items)
    {
        _h.Int(items.Count);
        foreach (var s in items)
        {
            if (s == null) _h.Int(-1);
            else Str(s);
        }
    }

    // A text is its length and its bytes
    private void Str(string s)
    {
        var b = new Utf8Bytes(s);
        _h.Int(b.Length);
        _h.Bytes(b);
    }
}''')
outputs = {'IlNodes.cs': '\n'.join(lines) + '\n'}

fields_of = dict(records)
STAT_HOLDERS = ('IlBlock', 'IlStat', 'List<IlStat>', 'List<IlArm>')


def holds_statements(name):
    return any(base(t) in STAT_HOLDERS for t, _ in fields_of[name])


typed = []
typed.append('// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.')
typed.append('using System.Collections.Generic;')
typed.append('')
typed.append('namespace Tcs;')
typed.append('')
typed.append('// Copies of a node with its type or its position replaced (the records are immutable), and the child expressions of an expression')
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
typed.append('    // The child expressions of an expression, in the order of the record members (a pair gives its key and its value).')
typed.append('    // A closure gives none: its inside is a body of its own')
typed.append('    public static List<IlExpr> Children(IlExpr e)')
typed.append('    {')
typed.append('        var r = new List<IlExpr>();')
for name in common_first(exprs):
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
        elif b == 'List<IlPair>':
            code.append(f'            foreach (var x in n.{f})\n            {{\n                r.Add(x.Key);\n                r.Add(x.Value);\n            }}')
        elif b == 'List<IlOverride>':
            code.append(f'            foreach (var x in n.{f}) r.Add(x.Value);')
    if not code:
        # One of the common records with no child expression is answered by its test too
        if name in COMMON:
            typed.append(f'        if (e is {name}) return r;')
        continue
    typed.append(f'        if (e is {name} n{name})')
    typed.append('        {')
    typed.append(f'            var n = n{name};')
    typed.extend(code)
    typed.append('            return r;')
    typed.append('        }')
typed.append('        return r;')
typed.append('    }')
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
