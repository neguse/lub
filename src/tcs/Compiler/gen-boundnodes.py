"""Generates Compiler/BoundNodes.cs from the records in Compiler/Bound.cs, which are the definition of the bound tree:
- the child expressions of an expression in the order they are evaluated (Operands), and every child of a node (Each), which makes no list;
- the rewriter (BoundRewrite) that gives a node with its children replaced, and the node itself when no child changed;
- the hash of a tree (BoundHash);
- the verifier of each stage (BoundVerifier), from the `// Stages:` line a record has before it.
Usage: python3 -I Compiler/gen-boundnodes.py (run it after changing the records in Bound.cs)
       python3 -I Compiler/gen-boundnodes.py --check (writes nothing; fails when the generated file is not what Bound.cs gives)"""
import os
import re
import sys
import zlib

here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, 'Bound.cs'), encoding='utf-8').read()

# The families: a node of one is a value of the interface, and a record with no interface (a part of a node: an arm, a case, a section, a member of a property pattern,
# the block of statements) is a node of its own
FAMILIES = ('BoundExpr', 'BoundStat', 'BoundPattern')
# A place is an expression too: a family inside BoundExpr, with a rewriter method of its own so a place stays a place
PLACE = 'Place'
ENUMS = set(re.findall(r'^public enum (\w+)', src, re.M))
STAGES = [x.strip() for x in re.sub(r'//.*', '', re.search(r'^public enum BoundStage\s*\{(.*?)\}', src, re.M | re.S).group(1)).split(',') if x.strip()]

records = []
for m in re.finditer(r'^public record (\w+)\((.*)\)(?: : (\w+))?;', src, re.M):
    name, params, family = m.group(1), m.group(2), m.group(3)
    before = src[:m.start()].rstrip('\n').rsplit('\n', 1)[-1]
    stages = STAGES
    st = re.match(r'// Stages: (?:(\w+) to (\w+)|to (\w+)|from (\w+))$', before)
    if before.startswith('// Stages:') and not st:
        raise SystemExit(f'cannot read {before!r} before {name}')
    if st:
        first, last = (st.group(1), st.group(2)) if st.group(1) else (STAGES[0], st.group(3)) if st.group(3) else (st.group(4), STAGES[-1])
        stages = STAGES[STAGES.index(first):STAGES.index(last) + 1]
    fields = []
    for p in [x.strip() for x in params.split(',') if x.strip()]:
        typ, fname = p.rsplit(' ', 1)
        fields.append((typ, fname))
    records.append({'name': name, 'family': family, 'fields': fields, 'stages': stages})
NAMES = {r['name'] for r in records}
BY_NAME = {r['name']: r for r in records}
NODE_TYPES = set(FAMILIES) | NAMES | {PLACE}
EXPRS = ('BoundExpr', PLACE)


def base(typ):
    t = typ.rstrip('?')
    m = re.match(r'List<(\w+)\??>$', t)
    return m.group(1) if m else t


def is_list(typ):
    return typ.startswith('List<')


def nullable(typ):
    return typ.endswith('?')


def is_child(typ):
    return base(typ) in NODE_TYPES


# The records in the order of how often they are in the bodies of tcs itself (the program the selfbench compiles), the most frequent first:
# a node is found by testing one record after another. The records not named here come after them, in the order of Bound.cs
COMMON = ['LocalPlace', 'BoundConst', 'FieldPlace', 'BoundBinary', 'BoundBlock', 'BoundCall', 'ThisValue', 'BoundExprStat', 'BoundReturn', 'BoundIf',
          'BoundLocalDecl', 'BoundAssign', 'BoundNonNull', 'PropertyPlace', 'BoundBuiltinCall', 'ElementPlace', 'BoundConversion', 'BoundCase',
          'BoundTypePattern', 'BoundNew', 'BoundConstPattern', 'BoundIsPattern', 'BoundSwitchSection', 'BoundUnary', 'BoundBuiltinMember', 'BoundConditional',
          'BoundForeach', 'BoundNewCollection', 'StaticPlace', 'BoundCompoundAssign', 'BoundWhile', 'BoundBreak', 'BoundScope', 'BoundContinue',
          'BoundWith', 'BoundSwitch', 'BoundOutCall', 'BoundInvoke', 'ThisPlace', 'IndexerPlace']
ORDER = [n for n in COMMON if n in NAMES] + [r['name'] for r in records if r['name'] not in COMMON]


def short(name):
    return name[len('Bound'):] if name.startswith('Bound') else name


def var(name):
    return short(name).lower() + 'Node'


lines = []
w = lines.append
w('// Generated from Compiler/Bound.cs by Compiler/gen-boundnodes.py. Do not edit by hand.')
w('using System.Collections.Generic;')
w('using TinySystem.Text;')
w('')
w('namespace Tcs;')
w('')
w('public static class BoundNodes')
w('{')

# ---- Operands: the child expressions of an expression, which a pass evaluates ----
w('    /// <summary>The child expressions of an expression, in the order they are evaluated.</summary>')
w('    public static List<BoundExpr> Operands(BoundExpr node)')
w('    {')
w('        var r = new List<BoundExpr>();')
# The children of these types are not operands: a pattern is not an expression, and the statements of a sequence run before its value.
# Desugar removes the nodes that have them before any pass asks for the operands of one.
# The body of a function value is not an operand either: it runs when the value is called, and each pass goes into it as a body of its own
first = True
for name in ORDER:
    r = BY_NAME[name]
    if r['family'] not in EXPRS:
        continue
    children = [(t, f) for t, f in r['fields'] if base(t) in EXPRS]
    # A record with no operand is tested in its place too: a node of a frequent one is answered by its test instead of failing the test of every record
    v = var(name)
    w(f'        {"if" if first else "else if"} (node is {r["name"]}{" " + v if children else ""})')
    first = False
    w('        {')
    for typ, fname in children:
        if is_list(typ):
            w(f'            foreach (var x in {v}.{fname}) r.Add(x);')
        elif nullable(typ):
            w(f'            if ({v}.{fname} != null) r.Add({v}.{fname});')
        else:
            w(f'            r.Add({v}.{fname});')
    w('        }')
w('        return r;')
w('    }')
w('')

# ---- Each: every child of a node ----
w('    /// <summary>Gives each child of a node to f, in the order of the record members: the expressions, statements, patterns and blocks it has,')
w('    /// and its parts (an arm, a case, a section, a member of a property pattern). The body of a function value is a child. A walk of every node uses this: it makes no list for a node.</summary>')
w('    public static void Each(object node, System.Action<object> f)')
w('    {')
first = True
for name in ORDER:
    r = BY_NAME[name]
    children = [(t, f) for t, f in r['fields'] if is_child(t)]
    v = var(name)
    w(f'        {"if" if first else "else if"} (node is {name}{" " + v if children else ""})')
    first = False
    w('        {')
    for typ, fname in children:
        if is_list(typ):
            w(f'            foreach (var x in {v}.{fname}) f(x);')
        elif nullable(typ):
            w(f'            if ({v}.{fname} != null) f({v}.{fname});')
        else:
            w(f'            f({v}.{fname});')
    w('        }')
w('    }')
w('')
w('    /// <summary>The record name of a node.</summary>')
w('    public static string Name(object node)')
w('    {')
for name in ORDER:
    w(f'        if (node is {name}) return "{name}";')
w('        return "?";')
w('    }')
w('}')
w('')

# ---- The rewriter ----
w('/// <summary>A pass that rewrites a tree: BoundRewrite gives it each child of a node, and makes the node again from what it gives back.</summary>')
w('public interface BoundRewriter')
w('{')
w('    BoundExpr Expr(BoundExpr e);')
w('    Place Place(Place p);')
w('    BoundStat Stat(BoundStat s);')
w('    BoundBlock Block(BoundBlock b);')
w('    BoundPattern Pattern(BoundPattern p);')
w('}')
w('')
w('/// <summary>A node with each child replaced by what the rewriter gives for it, in the order of the record members. The node itself when the rewriter gives every child back,')
w('/// so a pass that changes nothing in a part of a tree makes nothing for that part. The constant of a pattern is not given to the rewriter (it has no child).</summary>')
w('public static class BoundRewrite')
w('{')

# A part of a node (an arm, a case, a section, a member of a property pattern) is rewritten by a function of its own, which gives null when it is the part itself
PARTS = [r['name'] for r in records if r['family'] is None and r['name'] != 'BoundBlock']


def rewrite_call(b, value):
    """The rewritten child of the type b: the method of the rewriter for a family and for a block, the function of a part"""
    if b in FAMILIES or b == 'BoundBlock' or b == PLACE:
        return f'r.{short(b)}({value})'
    return f'{short(b)}({value}, r)'


def rewrite_body(r, v, out):
    """Lines that rewrite the children of v (a value of record r) into locals; the members the node is made again with; the conditions that it is the node itself"""
    sets, sames = [], []
    for typ, fname in r['fields']:
        b = base(typ)
        # The constant of a pattern has no child: the rewriter is not given it
        if not is_child(typ) or b == 'BoundConst':
            continue
        local, old = 'new' + fname, f'{v}.{fname}'
        if is_list(typ):
            call = f'{short(b)}s({old}, r)'
        elif nullable(typ):
            call = f'{old} != null ? {rewrite_call(b, old)} : null'
        else:
            call = rewrite_call(b, old)
        out.append(f'            var {local} = {call};')
        if b in PARTS and not is_list(typ):
            # A part is a record, which `==` compares by what it has
            sets.append(f'{fname} = {local} != null ? {local} : {old}')
            sames.append(f'{local} == null')
        elif b == 'BoundBlock':
            sets.append(f'{fname} = {local}')
            sames.append(f'SameBlock({local}, {old})' if nullable(typ) else f'{local}.Stats == {old}.Stats')
        else:
            sets.append(f'{fname} = {local}')
            sames.append(f'{local} == {old}')
    return sets, sames


LIST_TYPES = []
for rec in records:
    for t, f in rec['fields']:
        if is_list(t) and is_child(t) and base(t) not in LIST_TYPES:
            LIST_TYPES.append(base(t))

for fam, method in (('BoundExpr', 'Expr'), (PLACE, 'Place'), ('BoundStat', 'Stat'), ('BoundPattern', 'Pattern')):
    var_name = {'BoundExpr': 'e', PLACE: 'p', 'BoundStat': 's', 'BoundPattern': 'p'}[fam]
    # A place is an expression: Expr rewrites it as Place does
    fams = EXPRS if fam == 'BoundExpr' else (fam,)
    w(f'    public static {fam} {method}({fam} {var_name}, BoundRewriter r)')
    w('    {')
    for name in ORDER:
        r = BY_NAME[name]
        if r['family'] not in fams:
            continue
        v = var(name)
        body = []
        sets, sames = rewrite_body(r, v, body)
        if not sets:
            # A common record with no child is answered by its test too
            if name in COMMON:
                w(f'        if ({var_name} is {name}) return {var_name};')
            continue
        w(f'        if ({var_name} is {name} {v})')
        w('        {')
        lines.extend(body)
        w(f'            if ({" && ".join(sames)}) return {v};')
        w(f'            return {v} with {{ {", ".join(sets)} }};')
        w('        }')
    w(f'        return {var_name};')
    w('    }')
    w('')

w('    public static BoundBlock Block(BoundBlock b, BoundRewriter r)')
w('    {')
w('        var stats = Stats(b.Stats, r);')
w('        return stats == b.Stats ? b : new BoundBlock(stats);')
w('    }')
w('')
w('    // Whether a is the block b itself (or both are none). A block is a record, which `==` compares by what it has')
w('    private static bool SameBlock(BoundBlock? a, BoundBlock? b)')
w('    {')
w('        if (a == null || b == null) return a == null && b == null;')
w('        return a.Stats == b.Stats;')
w('    }')
for part in PARTS:
    body = []
    sets, sames = rewrite_body(BY_NAME[part], 'part', body)
    w('')
    w('    // The part with its children replaced, or null when it is the part itself')
    w(f'    private static {part}? {short(part)}({part} part, BoundRewriter r)')
    w('    {')
    lines.extend(x[4:] for x in body)
    w(f'        if ({" && ".join(sames)}) return null;')
    w(f'        return part with {{ {", ".join(sets)} }};')
    w('    }')
for b in LIST_TYPES:
    w('')
    w('    // The list with each element replaced, or the list itself when every element is')
    w(f'    private static List<{b}> {short(b)}s(List<{b}> list, BoundRewriter r)')
    w('    {')
    w(f'        List<{b}>? acc = null;')
    w('        for (int i = 0; i < list.Count; i++)')
    w('        {')
    if b in PARTS:
        w(f'            var x = {short(b)}(list[i], r);')
        w('            if (acc == null)')
        w('            {')
        w('                if (x == null) continue;')
        w(f'                acc = new List<{b}>();')
        w('                for (int j = 0; j < i; j++) acc.Add(list[j]);')
        w('            }')
        w('            acc.Add(x != null ? x : list[i]);')
    else:
        w(f'            var x = {rewrite_call(b, "list[i]")};')
        w('            if (acc == null)')
        w('            {')
        w('                if (x == list[i]) continue;')
        w(f'                acc = new List<{b}>();')
        w('                for (int j = 0; j < i; j++) acc.Add(list[j]);')
        w('            }')
        w('            acc.Add(x);')
    w('        }')
    w('        return acc != null ? acc : list;')
    w('    }')
w('}')
w('')

# ---- The hash ----
# Each node is its record (its number in Bound.cs), then its members in order. A child is not in the members (the walk gives it after the node):
# a list of children is its count, an optional child whether it is there. So the bytes of a walk in the order of Each read back as one tree
SCALAR = {
    'TypeSym': 'Type({})', 'TypeSym?': 'TypeOrNone({})', 'List<TypeSym>?': 'Types({})',
    'Symbol': 'Sym({})', 'Symbol?': 'SymOrNone({})', 'List<Symbol>': 'Syms({})',
    'LocalSym': 'Local({})', 'LocalSym?': 'LocalOrNone({})', 'List<LocalSym>': 'Locals({})',
    'LambdaSym': 'Function({})',
    'BoundLabel': 'Label({})', 'ConstValue': 'Const({})',
    'string': 'Str({})', 'int': '_h.Int({})', 'bool': '_h.Int({} ? 1 : 0)', 'BuiltinOp': '_h.Int((int){})',
}


def hash_field(typ, value):
    if is_child(typ):
        if is_list(typ):
            return f'_h.Int({value}.Count);'
        if nullable(typ):
            return f'_h.Int({value} != null ? 1 : 0);'
        return None
    if typ in ENUMS:
        return f'_h.Int((int){value});'
    if typ not in SCALAR:
        raise SystemExit(f'no hash for the member type {typ}')
    return SCALAR[typ].format(value) + ';'


# The format of the hash: what the records are, and how this generator hashes them. A change of either gives every tree another hash
form = '\n'.join(r['name'] + '(' + ', '.join(t for t, f in r['fields']) + ')' for r in records) + '\n' + open(os.path.abspath(__file__), encoding='utf-8').read().replace('\r\n', '\n')
FORMAT = zlib.crc32(form.encode('utf-8')) & 0x7fffffff

w('/// <summary>')
w('/// bound tree の hash。node ごとに record の番号と member を入れ、子は Each の順に続けて入れるので、hash が等しい 2 つの木は同じ木である。')
w('/// 型は identity (TypeSym.Id)、symbol は entity の identity と宣言の行の hash (Signatures。組み込みの member は catalog の名前)、local と label は body の中で初めて現れた順の番号 (local は名前、型、parameter か out かも)、')
w('/// 位置は node が持つとおり (body の anchor からの byte 数) に入れる。位置を入れるのは、この hash を key に残す結果 (flow の診断、IL) が body の中の位置を持つから。')
w('/// 1 つの木は Tree で入れる。木を歩く pass は、歩くときに node ごとに Members を呼んでもよい (Each の順に歩くなら Tree と同じ hash になる)。')
w('/// </summary>')
w('public sealed class BoundHash')
w('{')
w('    // The format of the hash: gen-boundnodes.py derives it from the records and from how it hashes them, so a change of either changes every hash')
w(f'    public const int Format = {FORMAT};')
w('    private readonly Hasher _h = new Hasher(Format);')
w('    private readonly Dictionary<LocalSym, int> _locals = new Dictionary<LocalSym, int>();')
w('    private readonly Dictionary<BoundLabel, int> _labels = new Dictionary<BoundLabel, int>();')
w('    // The Sig of each symbol hashed so far')
w('    private readonly Dictionary<Symbol, Hash128> _sigs = new Dictionary<Symbol, Hash128>();')
w('')

w('    public Hash128 Finish() => _h.Finish();')
w('')


def walk_children(r, v, fn):
    out = []
    for typ, fname in r['fields']:
        if not is_child(typ):
            continue
        if is_list(typ):
            out.append(f'foreach (var x in {v}.{fname}) {fn}(x);')
        elif nullable(typ):
            out.append(f'if ({v}.{fname} != null) {fn}({v}.{fname});')
        else:
            out.append(f'{fn}({v}.{fname});')
    return out


def hash_node(name, children):
    """The test of one record in Members (children False) or in Tree (children True)"""
    r = BY_NAME[name]
    v = var(name)
    stmts = [x for x in (hash_field(t, f'{v}.{f}') for t, f in r['fields']) if x]
    if children:
        stmts += walk_children(r, v, 'Tree')
    w(f'        if (node is {name}{" " + v if stmts and (children or any(v in x for x in stmts)) else ""})')
    w('        {')
    w(f'            _h.Int({records.index(r)});')
    for x in stmts:
        w(f'            {x}')
    w('            return;')
    w('        }')


w('    /// <summary>node と、その下の木を入れる。</summary>')
w('    public void Tree(object node)')
w('    {')
for name in ORDER:
    hash_node(name, True)
w('    }')
w('')
w('    /// <summary>node の record と member を入れる (子は入れない)。BoundNodes.Each の順に歩いて node ごとに呼べば、Tree と同じ hash になる。</summary>')
w('    public void Members(object node)')
w('    {')
for name in ORDER:
    hash_node(name, False)
w('    }')
w('''
    private void Type(TypeSym t) => _h.Hash(t.Id);

    private void TypeOrNone(TypeSym? t)
    {
        if (t == null)
        {
            _h.Int(0);
            return;
        }
        _h.Int(1);
        _h.Hash(t.Id);
    }

    private void Types(List<TypeSym>? ts)
    {
        if (ts == null)
        {
            _h.Int(-1);
            return;
        }
        _h.Int(ts.Count);
        foreach (var t in ts) _h.Hash(t.Id);
    }

    // A member the program declares is its entity and the row of its declaration (Signatures: what the tree depends on of it); a member of a built-in type is the row of its catalog
    private void Sym(Symbol s)
    {
        if (s.Id != null)
        {
            _h.Int(1);
            _h.Hash(s.Id.Hash);
            Hash128 sig;
            if (!_sigs.TryGetValue(s, out sig))
            {
                sig = Signatures.Of(s);
                _sigs[s] = sig;
            }
            _h.Hash(sig);
            return;
        }
        _h.Int(2);
        Str(s.BuiltinOwner);
        Str(s.Builtin);
        Str(s.Name);
    }

    private void SymOrNone(Symbol? s)
    {
        if (s == null) _h.Int(0);
        else Sym(s);
    }

    private void Syms(List<Symbol> ss)
    {
        _h.Int(ss.Count);
        foreach (var s in ss) Sym(s);
    }

    // A local is the number of its first use in the tree; that use also gives what the local is
    private void Local(LocalSym l)
    {
        int n;
        if (_locals.TryGetValue(l, out n))
        {
            _h.Int(n);
            return;
        }
        n = _locals.Count;
        _locals[l] = n;
        _h.Int(n);
        Str(l.Name);
        _h.Hash(l.Type.Id);
        _h.Int((l.IsParam ? 1 : 0) | (l.IsOut ? 2 : 0));
    }

    private void LocalOrNone(LocalSym? l)
    {
        if (l == null) _h.Int(-1);
        else Local(l);
    }

    // A function value is its number in the function around it (where it is in the tree says which function that is)
    private void Function(LambdaSym f) => _h.Int(f.Ordinal);

    private void Locals(List<LocalSym> ls)
    {
        _h.Int(ls.Count);
        foreach (var l in ls) Local(l);
    }

    private void Label(BoundLabel label)
    {
        int n;
        if (!_labels.TryGetValue(label, out n))
        {
            n = _labels.Count;
            _labels[label] = n;
        }
        _h.Int(n);
    }

    private void Const(ConstValue c)
    {
        _h.Int((int)c.Kind);
        if (c.Kind == ConstKind.Int) _h.Int(c.I);
        else if (c.Kind == ConstKind.Float) _h.Float(c.F);
        else if (c.Kind == ConstKind.Bool) _h.Int(c.B ? 1 : 0);
        else if (c.Kind == ConstKind.String) Str(c.S);
    }

    // A text is its length and its bytes
    private void Str(string s)
    {
        var b = new Utf8Bytes(s);
        _h.Int(b.Length);
        _h.Bytes(b);
    }
}
''')

# ---- The verifier of each stage ----
w('/// <summary>stage の木に、その stage に無い kind の node が無いかを確かめる。kind ごとの stage は Bound.cs の record の前の行 (`// Stages:`) にある。</summary>')
w('public sealed class BoundVerifier')
w('{')
w('    private readonly BoundStage _stage;')
w('    // The first node the stage does not have')
w('    private object? _found;')
w('')
w('    private BoundVerifier(BoundStage stage)')
w('    {')
w('        _stage = stage;')
w('    }')
w('')
w('    /// <summary>stage の木 root の、最初の stage に無い node の説明。全部の node がその stage にあれば ""。</summary>')
w('    public static string Violation(BoundStage stage, BoundBlock root)')
w('    {')
w('        var v = new BoundVerifier(stage);')
w('        v.Walk(root);')
w('        return v._found != null ? BoundNodes.Name(v._found) + " is not in a tree of the stage " + StageName(stage) : "";')
w('    }')
w('')
w('    private void Found(object node)')
w('    {')
w('        if (_found == null) _found = node;')
w('    }')
w('')
w('    private void Walk(object node)')
w('    {')
for name in ORDER:
    r = BY_NAME[name]
    v = var(name)
    stmts = walk_children(r, v, 'Walk')
    if r['stages'] != STAGES:
        cond = ' || '.join(f'_stage == BoundStage.{x}' for x in r['stages'])
        stmts.insert(0, f'if (!({cond})) Found(node);')
    if not stmts:
        # A common record with no child in every stage is answered by its test too
        if name in COMMON:
            w(f'        if (node is {name}) return;')
        continue
    w(f'        if (node is {name}{" " + v if any(v + "." in x for x in stmts) else ""})')
    w('        {')
    for x in stmts:
        w(f'            {x}')
    w('            return;')
    w('        }')
w('    }')
w('')
w('    /// <summary>stage from の木が持ちうる kind を、stage to の木も全部持ちうるか。そうなら from の木はそのまま to の木でもある。</summary>')
w('    public static bool Keeps(BoundStage from, BoundStage to)')
w('    {')
for a in STAGES:
    tos = [b for b in STAGES if all(b in r['stages'] for r in records if a in r['stages'])]
    w(f'        if (from == BoundStage.{a}) return {" || ".join(f"to == BoundStage.{b}" for b in tos)};')
w('        return false;')
w('    }')
w('')
w('    public static string StageName(BoundStage stage)')
w('    {')
for x in STAGES:
    w(f'        if (stage == BoundStage.{x}) return "{x}";')
w('        return "?";')
w('    }')
w('}')

text = '\n'.join(lines) + '\n'
path = os.path.join(here, 'BoundNodes.cs')
if '--check' in sys.argv:
    if open(path, encoding='utf-8').read() != text:
        raise SystemExit('Compiler/BoundNodes.cs is not what Compiler/Bound.cs gives: run python3 -I Compiler/gen-boundnodes.py')
else:
    open(path, 'w', encoding='utf-8').write(text)
