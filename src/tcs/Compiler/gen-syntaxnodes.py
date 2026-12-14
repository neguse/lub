"""Generates Compiler/SyntaxNodes.cs from the records in Compiler/Syntax.cs, which are the definition of the syntax tree:
- every child of a node, in the order of its fields (SyntaxNodes.Each);
- the token a node is reported at (SyntaxNodes.At), from the `// At: <field>` line a record has before it: an int field is the token,
  a node field is where that node is reported (the node's First when it is null), and a record without the line is reported at its First;
- the check that the tokens of each child are inside those of its parent (SyntaxVerifier).
Usage: python3 -I Compiler/gen-syntaxnodes.py (run it after changing the records in Syntax.cs)
       python3 -I Compiler/gen-syntaxnodes.py --check (writes nothing; fails when the generated file is not what Syntax.cs gives)"""
import os
import re
import sys

here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, 'Syntax.cs'), encoding='utf-8').read()

FAMILIES = set(re.findall(r'^public interface (\w+) : Syntax\b', src, re.M)) | {'Syntax'}
records = []
for m in re.finditer(r'^public sealed record (\w+)\((.*?)\) : ([\w, ]+);', src, re.M | re.S):
    name, params = m.group(1), ' '.join(m.group(2).split())
    before = src[:m.start()].rstrip('\n').rsplit('\n', 1)[-1]
    at = re.match(r'// At: (\w+)$', before)
    fields = []
    depth, start = 0, 0
    for i, ch in enumerate(params + ','):
        depth += (ch == '<') - (ch == '>')
        if ch == ',' and depth == 0:
            typ, fname = params[start:i].strip().rsplit(' ', 1)
            fields.append((typ, fname))
            start = i + 1
    if fields[:2] != [('int', 'First'), ('int', 'Last')]:
        raise SystemExit(f'{name}: the first fields are not int First, int Last')
    records.append({'name': name, 'fields': fields, 'at': at.group(1) if at else None, 'bases': m.group(3)})
NAMES = {r['name'] for r in records}
BY_NAME = {r['name']: r for r in records}


def base(typ):
    t = typ.rstrip('?')
    m = re.match(r'List<(\w+)\??>$', t)
    return m.group(1) if m else t


def is_child(typ):
    return base(typ) in NAMES or base(typ) in FAMILIES


# The records in the order of how often they are in tcs itself (the program the selfbench compiles), the most frequent first:
# a node is found by testing one record after another. The records not named here come after them, in the order of Syntax.cs
COMMON = ['NameSyntax', 'MemberAccessSyntax', 'ArgSyntax', 'TypeNameSyntax', 'BinarySyntax', 'CallSyntax', 'ExprStmtSyntax', 'StringLiteralSyntax',
          'IfSyntax', 'VarDeclaratorSyntax', 'ReturnSyntax', 'BlockSyntax', 'LocalDeclSyntax', 'PredefTypeSyntax', 'ParamSyntax', 'NullLiteralSyntax',
          'AssignSyntax', 'IntLiteralSyntax', 'NewSyntax', 'BodySyntax', 'IndexSyntax', 'MethodSyntax', 'CaseLabelSyntax', 'IsSyntax',
          'TypePatternSyntax', 'BoolLiteralSyntax', 'DeclPatternSyntax', 'SwitchSectionSyntax', 'NullableTypeSyntax', 'UnarySyntax', 'FieldSyntax',
          'ConditionalSyntax', 'ForeachSyntax', 'InterpTextSyntax', 'InterpHoleSyntax', 'EnumMemberSyntax', 'PostfixSyntax', 'ParenSyntax',
          'ConstPatternSyntax', 'CharLiteralSyntax', 'InterpolatedSyntax', 'BreakSyntax', 'ForSyntax', 'TypeDeclSyntax', 'MemberInitSyntax',
          'ContinueSyntax', 'WithSyntax', 'ObjectInitSyntax', 'WhileSyntax', 'SwitchSyntax']
ORDER = [n for n in COMMON if n in NAMES] + [r['name'] for r in records if r['name'] not in COMMON]


def var(name):
    return name[:-len('Syntax')].lower() + 'Node'


lines = []
w = lines.append
w('// Generated from Compiler/Syntax.cs by Compiler/gen-syntaxnodes.py. Do not edit by hand.')
w('using System.Collections.Generic;')
w('')
w('namespace Tcs;')
w('')
w('public static class SyntaxNodes')
w('{')
w('    /// <summary>Gives each child of a node to f, in the order of the record fields. A walk of every node uses this: it makes no list for a node.</summary>')
w('    public static void Each(Syntax node, System.Action<Syntax> f)')
w('    {')
# Each only finds the record, and the children of each record are given by a function of its own: a walk calls Each for every node,
# and a function that held the locals of every record would have that many to clear on each call
first = True
with_children = []
for name in ORDER:
    r = BY_NAME[name]
    children = [(t, f) for t, f in r['fields'] if is_child(t)]
    # A record with no child is tested in its place too: a node of a frequent one is answered by its test instead of failing the test of every record
    if not children:
        if name in COMMON:
            w(f'        {"if" if first else "else if"} (node is {name}) {{ }}')
            first = False
        continue
    w(f'        {"if" if first else "else if"} (node is {name}) Each{name[:-len("Syntax")]}(({name})node, f);')
    first = False
    with_children.append((name, children))
w('    }')
for name, children in with_children:
    w('')
    w(f'    private static void Each{name[:-len("Syntax")]}({name} node, System.Action<Syntax> f)')
    w('    {')
    for typ, fname in children:
        if typ.startswith('List<'):
            if typ.endswith('?'):
                w(f'        if (node.{fname} != null)')
                w('        {')
                w(f'            foreach (var x in node.{fname}) f(x);')
                w('        }')
            else:
                w(f'        foreach (var x in node.{fname}) f(x);')
        elif typ.endswith('?'):
            w(f'        if (node.{fname} != null) f(node.{fname});')
        else:
            w(f'        f(node.{fname});')
    w('    }')
w('')
w('    /// <summary>The index of the token a node is reported at.</summary>')
w('    public static int At(Syntax node)')
w('    {')


def at_line(r):
    typ = dict((f, t) for t, f in r['fields']).get(r['at'])
    if typ is None:
        raise SystemExit(f'{r["name"]}: no field {r["at"]} to be reported at')
    v = var(r['name'])
    if typ == 'int':
        return f'        if (node is {r["name"]} {v}) return {v}.{r["at"]};'
    if typ.endswith('?'):
        return f'        if (node is {r["name"]} {v}) return {v}.{r["at"]} != null ? At({v}.{r["at"]}) : {v}.First;'
    return f'        if (node is {r["name"]} {v}) return At({v}.{r["at"]});'


# The most frequent records first, each read as the record (a field of a record is read without the call a property of an interface is);
# then the rest of the expressions and statements, after the few of their records reported elsewhere, by one test of the family
done = set()
for name in COMMON[:16]:
    r = BY_NAME[name]
    v = var(name)
    w(at_line(r) if r['at'] else f'        if (node is {name} {v}) return {v}.First;')
    done.add(name)
for fam in ['ExprSyntax', 'StmtSyntax']:
    for name in ORDER:
        r = BY_NAME[name]
        if r['at'] and name not in done and re.search(r'\b' + fam + r'\b', r['bases']):
            w(at_line(r))
            done.add(name)
    w(f'        if (node is {fam}) return node.First;')
for name in ORDER:
    r = BY_NAME[name]
    if r['at'] and name not in done:
        w(at_line(r))
w('        return node.First;')
w('    }')
w('')
w('    /// <summary>The record name of a node.</summary>')
w('    public static string Name(Syntax node)')
w('    {')
for name in ORDER:
    w(f'        if (node is {name}) return "{name}";')
w('        return "?";')
w('    }')
w('}')
w('')
w('/// <summary>The check that a tree has the shape the parser gives: the tokens of each child are inside those of its parent.')
w('/// A child without tokens (Last = First - 1) is at a place inside its parent.</summary>')
w('public static class SyntaxVerifier')
w('{')
w('    /// <summary>The first node of the tree whose child is outside it, as text, or "" when there is none.</summary>')
w('    public static string Violation(Syntax root)')
w('    {')
w('        var found = new List<string>();')
w('        Check(root, found);')
w('        return found.Count > 0 ? found[0] : "";')
w('    }')
w('')
w('    private static void Check(Syntax node, List<string> found)')
w('    {')
w('        SyntaxNodes.Each(node, c =>')
w('        {')
w('            bool inside = c.Last >= c.First ? node.First <= c.First && c.Last <= node.Last : node.First <= c.First && c.First <= node.Last + 1;')
w('            if (!inside) found.Add(SyntaxNodes.Name(c) + " " + c.First + ".." + c.Last + " is outside " + SyntaxNodes.Name(node) + " " + node.First + ".." + node.Last);')
w('            Check(c, found);')
w('        });')
w('    }')
w('}')

text = '\n'.join(lines) + '\n'
path = os.path.join(here, 'SyntaxNodes.cs')
if '--check' in sys.argv:
    if not os.path.exists(path) or open(path, encoding='utf-8').read() != text:
        raise SystemExit('Compiler/SyntaxNodes.cs is not what Compiler/Syntax.cs gives: run python3 -I Compiler/gen-syntaxnodes.py')
else:
    open(path, 'w', encoding='utf-8').write(text)
