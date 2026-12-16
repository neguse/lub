"""The shape the compiler is meant to have (docs/tcs/self-hosting-design.md), as predicates on its source.

Each predicate reads the source and returns what breaks it. A predicate is static (it reads code) or a test
(it names the test that shows the property; CI runs the test). A named test is a method with a test attribute in a file
a test project compiles, and a predicate can also name what the test's code has to do, so that a weaker test of the same
name does not meet it. A predicate is enforced once the code meets it:
then a violation fails --check. A predicate the code meets but that is not marked enforced also fails --check,
so a change that meets one has to say so here.

    python3 -I src/tcs/shape.py          what holds and what does not
    python3 -I src/tcs/shape.py --check  fails on a broken enforced predicate, or on a met one not marked enforced
"""

import collections
import functools
import os
import re
import sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
COMPILER = "src/tcs/Compiler"


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf-8") as f:
        return f.read()


def exists(path):
    return os.path.exists(os.path.join(ROOT, path))


def files(directory, ext):
    out = []
    for name in sorted(os.listdir(os.path.join(ROOT, directory))):
        if name.endswith(ext):
            out.append(directory + "/" + name)
    return out


STRING = r'\$*(?P<raw>"{3,})[\s\S]*?(?P=raw)|@"(?:[^"]|"")*"|\$?"(?:[^"\\\n]|\\.)*"|\'(?:[^\'\\\n]|\\.)\''
COMMENT = r"/\*.*?\*/|//[^\n]*"
TOKEN = re.compile(STRING + "|" + COMMENT, re.S)
_CODE = {}


def code(path, strings=False):
    """The source without comments, and without string literals unless strings, line numbers kept."""
    if (path, strings) in _CODE:
        return _CODE[(path, strings)]

    def blank(m):
        t = m.group(0)
        if t.startswith("/"):
            return "\n" * t.count("\n")
        return t if strings else '""' + "\n" * t.count("\n")
    _CODE[(path, strings)] = TOKEN.sub(blank, read(path))
    return _CODE[(path, strings)]


def find(paths, pattern, strings=False):
    """file:line for each line of the code of paths that matches pattern."""
    rx = re.compile(pattern)
    hits = []
    for p in paths:
        if not exists(p):
            hits.append(f"{p}: no such file")
            continue
        for i, line in enumerate(code(p, strings).split("\n"), 1):
            if rx.search(line):
                hits.append(f"{p}:{i}: {line.strip()[:120]}")
    return hits


def find_text(paths, pattern):
    """file:line for each line of the text of paths, comments and strings included, that matches pattern."""
    rx = re.compile(pattern)
    hits = []
    for p in paths:
        for i, line in enumerate(read(p).split("\n"), 1):
            if rx.search(line):
                hits.append(f"{p}:{i}: {line.strip()[:120]}")
    return hits


# ---- the members of the types of a file ----

TYPE_DECL = re.compile(r"\b(class|struct|record|interface|enum)\s+(?:struct\s+|class\s+)?([A-Za-z_]\w*)")
# A member of a type: its file, the type that declares it, what it is (type, field, const, property, method, ctor, operator, indexer),
# its name, whether it is static, the lines it spans, and its code (from code(path): no comments, strings blanked)
Member = collections.namedtuple("Member", "path owner kind name static line end text")


def closing(text, i):
    """The index after the bracket that closes the one at i, in code that has no strings or comments."""
    o = text[i]
    c = {"{": "}", "(": ")", "[": "]"}[o]
    depth = 0
    for j in range(i, len(text)):
        if text[j] == o:
            depth += 1
        elif text[j] == c:
            depth -= 1
            if depth == 0:
                return j + 1
    return len(text)


def flat(head):
    """head with its bracketed parts (parameter lists, attributes, type arguments) removed: what is at its own depth."""
    prev = None
    while prev != head:
        prev = head
        head = re.sub(r"\([^()]*\)|\[[^\[\]]*\]|<[^<>()=;{}]*>", " ", head)
    return head


@functools.lru_cache(None)
def outline(path):
    """The members of each type declared in path (nested types too), in their order."""
    text = code(path)
    out = []

    def line(i):
        return text.count("\n", 0, i) + 1

    def member(owner, start, end):
        body = text[start:end]
        start += len(body) - len(body.lstrip())
        body = body.strip()
        head = re.sub(r"^(\[[^\]]*\]\s*)+", "", re.split(r"\{|=>", body, maxsplit=1)[0])
        level = flat(head)
        static = bool(re.search(r"\b(static|const)\b", level))
        if re.search(r"\boperator\b", level):
            kind, name = "operator", "operator"
        elif re.search(r"\bthis\s*\[", head):
            kind, name = "indexer", "this"
        elif "(" in head.split("=")[0] and not re.search(r"(?<![=!<>])=(?![=>])", flat(head.split("(")[0])):
            m = re.search(r"([A-Za-z_~]\w*)\s*(?:<[^()]*>)?\s*\($", head[:head.index("(") + 1])
            name = m.group(1) if m else "?"
            before = re.sub(r"\b(public|private|internal|protected|static|unsafe|extern|partial|new)\b", "", head[:m.start()] if m else "")
            kind = "ctor" if name == owner and not before.strip() else "method"
        else:
            names = re.findall(r"([A-Za-z_]\w*)\s*$", re.split(r"(?<![=!<>])=(?![=>])", level, maxsplit=1)[0].rstrip("; \n"))
            name = names[0] if names else "?"
            kind = "const" if re.search(r"\bconst\b", level) else "property" if re.match(r"\s*(\{|=>)", body[len(head):]) and "=" not in level.replace("=>", "") else "field"
        out.append(Member(path, owner, kind, name, static, line(start), line(end), body))

    def walk(start, end, owner):
        i = head = start
        while i < end:
            c = text[i]
            if c == ";":
                t = TYPE_DECL.search(text[head:i])
                if t and not re.search(r"[=(]", flat(text[head:head + t.start()])):
                    out.append(Member(path, owner, "type", t.group(2), False, line(head + t.start()), line(i), text[head:i + 1].strip()))
                elif owner is not None:
                    member(owner, head, i + 1)
                i += 1
                head = i
            elif c == "{":
                h = text[head:i]
                t = TYPE_DECL.search(h)
                close = closing(text, i)
                if t and not re.search(r"[=(]", flat(h[:t.start()])):
                    out.append(Member(path, owner, "type", t.group(2), False, line(head + t.start()), line(close), text[head:close].strip()))
                    walk(i + 1, close - 1, t.group(2))
                    i = head = close
                elif re.search(r"\bnamespace\b", h):
                    walk(i + 1, close - 1, owner)
                    i = head = close
                elif "=>" in h or re.search(r"(?<![=!<>])=(?![=>])", flat(h)):
                    i = close  # an initial value or an expression body: the member ends at its ;
                else:
                    k = close
                    while k < end and text[k] in " \t\r\n":
                        k += 1
                    if text.startswith("=", k) and not text.startswith("=>", k) and not text.startswith("==", k):
                        i = close  # a property with an initial value
                        continue
                    if owner is not None:
                        member(owner, head, close)
                    i = head = close
            elif c in "([":
                i = closing(text, i)
            else:
                i += 1

    walk(0, len(text), None)
    return out


def members(paths, kinds=None):
    return [m for p in paths for m in outline(p) if kinds is None or m.kind in kinds]


# ---- the tests ----

def test_projects():
    """The files each test project under tests/ compiles: its directory's .cs files but those its project removes, and the files it links."""
    out = []
    for directory, _, names in os.walk(os.path.join(ROOT, "tests")):
        for n in names:
            if not n.endswith(".csproj"):
                continue
            proj = read(os.path.relpath(os.path.join(directory, n), ROOT))
            if "<IsTestProject>true</IsTestProject>" not in proj:
                continue
            removed = [r.split("*")[0] for r in re.findall(r'<Compile\s+Remove="([^"]+)"', proj)]
            linked = [os.path.normpath(os.path.join(directory, f.replace("\\", "/"))) for inc in re.findall(r'<Compile\s+Include="([^"]+)"', proj)
                      for f in inc.split(";")]
            for sub, dirs, files_ in os.walk(directory):
                rel = os.path.relpath(sub, directory).replace(os.sep, "/")
                if rel.split("/")[0] in ("bin", "obj"):
                    continue
                for f in files_:
                    path = (f if rel == "." else rel + "/" + f)
                    if f.endswith(".cs") and not any(path.startswith(r) for r in removed if r):
                        out.append(os.path.relpath(os.path.join(sub, f), ROOT))
            out += [os.path.relpath(p, ROOT) for p in linked if p.endswith(".cs") and os.path.exists(p)]
    return sorted(set(out))


@functools.lru_cache(None)
def test_methods():
    """name: (file, code) of each method a test project compiles that carries [Fact], [Theory] or an attribute derived from them."""
    paths = test_projects()
    attributes = {"Fact", "Theory"}
    for p in paths:
        for m in re.finditer(r"\bclass\s+(\w+)Attribute\s*:\s*(?:Xunit\.)?(?:Fact|Theory)Attribute\b", code(p)):
            attributes.add(m.group(1))
    out = {}
    for p in paths:
        for m in outline(p):
            if m.kind == "method" and re.match(r"(\[[^\]]*\]\s*)*\[\s*(" + "|".join(sorted(attributes)) + r")\s*[\](]", m.text):
                out[m.name] = (p, m)
    return out


def test_code(path, text):
    """The code of a test and of the members of its file it calls, and they call, with its strings."""
    lines = code(path, True).split("\n")
    own = {m.name: "\n".join(lines[m.line - 1:m.end]) for m in outline(path) if m.kind in ("method", "property", "field", "const")}
    text = "\n".join(lines[text.line - 1:text.end])
    seen, todo, out = set(), [text], []
    while todo:
        t = todo.pop()
        out.append(t)
        for n in set(re.findall(r"\b([A-Za-z_]\w*)\b", t)):
            if n in own and n not in seen:
                seen.add(n)
                todo.append(own[n])
    return "\n".join(out)


def test_named(name, *needs):
    """name, if a test project compiles a test method of that name whose code (with the members of its file it calls) matches each of needs:
    (pattern, what the test does that it shows)."""
    found = test_methods().get(name)
    if not found:
        return [f"no test named {name}"]
    text = test_code(*found)
    return [f"{found[0]}: the test {name} does not {what}" for pattern, what in needs if not re.search(pattern, text)]


# ---- the layers ----

def compiler(*names):
    return [COMPILER + "/" + n for n in names]


# source → AST → symbol table → constants → bound tree → (flow analysis) → lowering → IL → image → VM emitter / C emitter.
# Each layer: its files, and the layers whose types it may name. The session drives the layers and may name every one.
LAYERS = {
    "shared": (compiler("Text.cs", "Strings.cs", "Hash.cs", "BuiltinTable.cs", "Modifiers.cs", "EntityId.cs", "Identity.cs", "Labels.cs"), []),
    "ast": (compiler("Lexer.cs", "Parser.cs", "Syntax.cs", "SyntaxNodes.cs"), ["shared"]),
    "symbols": (compiler("Types.cs", "TypeFacts.cs", "Names.cs", "Signatures.cs", "Subset.cs", "BclCatalog.cs", "Builtins.cs"), ["shared"]),
    "program": (compiler("DeclaredProgram.cs", "TypeNames.cs"), ["shared", "ast", "symbols"]),
    "declare": (compiler("Declarer.cs"), ["shared", "ast", "symbols", "program"]),
    "constants": (compiler("ConstTable.cs"), ["shared", "symbols"]),
    "bound": (compiler("Bound.cs", "BoundNodes.cs", "BoundTypes.cs", "Reach.cs", "BodySummary.cs"), ["shared", "symbols"]),
    "binder": (compiler("Binder.cs", "BinderState.cs", "BindAccess.cs", "BindCalls.cs", "BindExpressions.cs", "BindNew.cs",
                        "BindOperators.cs", "BindPatterns.cs", "BindStatements.cs", "Lookup.cs", "Overloads.cs", "Conversions.cs",
                        "Lvalues.cs", "Constants.cs", "LocalNames.cs", "LocalFacts.cs", "Bodies.cs",
                        "EntryClass.cs", "BindBody.cs", "BindConstants.cs"),
               ["shared", "ast", "symbols", "program", "constants", "bound"]),
    "flow": (compiler("Flow.cs"), ["shared", "symbols", "bound"]),
    "assemble": (compiler("Assemble.cs"), ["shared", "symbols", "bound", "binder"]),
    "lowering": (compiler("Instantiate.cs", "Desugar.cs", "Order.cs", "OrderTables.cs", "OrderCheck.cs", "ValueSemantics.cs", "CopyCheck.cs", "Equality.cs", "IlGen.cs", "IlNames.cs", "ClosureConversion.cs",
                          "LowerMemo.cs"),
                 ["shared", "symbols", "bound", "binder", "assemble", "il"]),
    "il": (compiler("Il.cs", "IlNodes.cs", "IlType.cs", "IlTyped.cs", "IlTyping.cs", "IlTypeCheck.cs", "IlOrderCheck.cs",
                    "IlLiterals.cs"), ["shared"]),
    "image": (compiler("IlExport.cs", "IlEntry.cs", "EnumSort.cs"), ["shared", "symbols", "constants", "assemble", "il"]),
    "vm": (files("src/tcs/VmBackend", ".cs"), ["shared", "image", "il"]),
    "c": (files("src/tcs/CBackend", ".cs"), ["shared", "image", "il"]),
    "session": (compiler("Session.cs", "Compiler.cs") + files("src/tcs/Api", ".cs") + files("src/tcs/Cli", ".cs"), None),
}


def layer(name):
    return LAYERS[name][0]


def unplaced():
    """Files of the compiler that are in no layer or in two, and files a layer lists that do not exist."""
    placed = {}
    out = []
    for name, (paths, _) in LAYERS.items():
        for p in paths:
            if p in placed:
                out.append(f"{p} is in {placed[p]} and {name}")
            placed[p] = name
            if not exists(p):
                out.append(f"{p}: no such file")
    for d in [COMPILER, "src/tcs/VmBackend", "src/tcs/CBackend", "src/tcs/Api", "src/tcs/Cli"]:
        for p in files(d, ".cs"):
            if p not in placed:
                out.append(f"{p} is in no layer")
    return out


DECL = re.compile(r"\b(?:class|record|struct|enum|interface)\s+([A-Z]\w*)")
WORD = re.compile(r"(?<![.\w])[A-Z]\w*\b")
# Where a name that is also a member name is a type: before a variable, a type argument list, [] or ?; as a type argument; after new, is, as
TYPE_AFTER = re.compile(r"\.[A-Z]|<|>|\[\]|\?\s+\w+\s*[;=,)]|\s+\w+\s*[;=,)(]")
TYPE_BEFORE = re.compile(r"(\bnew|\bis|\bas|<)\s*$")


@functools.lru_cache(None)
def declarations():
    """The layers that declare each type name, and the names that are also used as members."""
    declared = {}
    members = set()
    for other, (paths, _) in LAYERS.items():
        for p in paths:
            if exists(p):
                text = code(p)
                for n in DECL.findall(text):
                    declared.setdefault(n, set()).add(other)
                members |= set(re.findall(r"\.([A-Z]\w*)", text))
    return declared, members


def names_outside(name):
    """References from the files of a layer to types declared in layers it may not name."""
    declared, members = declarations()
    paths, allowed = LAYERS[name]
    ok = set(allowed) | {name}
    hits = []
    for p in paths:
        if not exists(p):
            continue
        for i, line in enumerate(code(p).split("\n"), 1):
            for m in WORD.finditer(line):
                n = m.group(0)
                if n not in declared or declared[n] & ok:
                    continue
                after, before = line[m.end():], line[:m.start()]
                if re.match(r"\s*\(", after) and not re.search(r"\bnew\s+$", before):
                    continue  # a method of the same name
                if n in members and not TYPE_AFTER.match(after) and not TYPE_BEFORE.search(before):
                    continue  # a field or property of the same name
                hits.append(f"{p}:{i}: {n} ({'/'.join(sorted(declared[n]))})")
    return hits


LOWERING = layer("lowering")
EMITTERS = layer("vm") + layer("c")

# The front end: the only code that reads syntax
FRONT = {
    "Lexer.cs", "Parser.cs", "Syntax.cs", "SyntaxNodes.cs", "DeclaredProgram.cs", "TypeNames.cs", "Declarer.cs", "Session.cs", "Types.cs",
    "Binder.cs", "BinderState.cs", "Lookup.cs", "Overloads.cs", "Conversions.cs", "Lvalues.cs", "Constants.cs",
    "LocalNames.cs",
}


def after_binder():
    out = []
    for p in files(COMPILER, ".cs"):
        name = os.path.basename(p)
        if name in FRONT or name.startswith("Bind"):
            continue
        out.append(p)
    for d in ["src/tcs/VmBackend", "src/tcs/CBackend", "src/tcs/Api", "src/tcs/Cli"]:
        out += files(d, ".cs")
    return out


# The types a field of a syntax record may have: what is written (token indices, flags, text) and other syntax
SYNTAX_SCALARS = {"int", "bool", "string"}


def binding_fields():
    """Fields of the syntax records whose type is neither a scalar of what is written nor syntax: a field binding writes."""
    paths = layer("ast")
    syntax = interfaces(paths) | {name for _, name, _, _ in records(paths)}
    hits = []
    for p, name, params, _ in records(paths):
        for t, n in params:
            base = re.sub(r"^List<(\w+)\??>$", r"\1", t.rstrip("?"))
            if base not in SYNTAX_SCALARS and base not in syntax:
                hits.append(f"{p}: {name}.{n} ({t})")
    return hits


# Text in the IL and its export entries that is not the name of an entity: a literal value, the name of a local or a parameter,
# a built-in operation, a source path, a hash, a diagnostic, and text the program shows or the host is called by
NOT_ENTITY = {
    "IlLit.S", "IlCall.Callee", "IlPos.File",
    "ExField.InitHash", "ExClass.LayoutHash", "ExStruct.LayoutHash", "ExClass.File",
    "ExMethod.Parameters", "ExMethod.OutParameters", "ExCtor.Parameters", "ExForeignParameter.Name",
    "ExClass.DisplayName", "ExStruct.DisplayName", "ExEnum.DisplayName", "ExEnum.MemberNames", "ExEnum.SortedNames",
    "ExForeignMethod.MethodName", "ExHostFunction.Method", "ExHostFunction.TypeDisplay",
    "ExportResult.Diagnostics", "ExportResult.InternalErrors",
}
# The fields of an IL node that name a local, a temporary, a cell or a label of the body
LOCAL = re.compile(r"^(Name|Names|Var|Params|Free|Label|Targets|Captures|Cells)$")


def il_string_fields():
    """Fields of the IL and its export entries that hold the name of an entity as text."""
    hits = []
    for p in [COMPILER + "/Il.cs", COMPILER + "/IlType.cs", COMPILER + "/IlExport.cs"]:
        text = code(p)
        for m in re.finditer(r"public (?:sealed )?record (\w+)\(([^)]*)\)", text):
            for param in m.group(2).split(","):
                parts = param.split()
                key = f"{m.group(1)}.{parts[-1]}" if parts else ""
                if len(parts) == 2 and parts[0] in ("string", "string?", "List<string>") and key not in NOT_ENTITY and not LOCAL.match(parts[1]):
                    hits.append(f"{p}: {key}")
        for m in re.finditer(r"public (?:sealed )?class (\w+)\s*\{(.*?)\n\}", text, re.S):
            for f in re.finditer(r"public (?:readonly )?(string\??|List<string>) (\w+)\s*[;=]", m.group(2)):
                key = f"{m.group(1)}.{f.group(2)}"
                if key not in NOT_ENTITY:
                    hits.append(f"{p}: {key}")
    return hits


# ---- reading declarations ----

def records(paths):
    """(file, name, [(type, parameter)], bases) for each positional record of paths."""
    out = []
    for p in paths:
        for m in re.finditer(r"\brecord\s+(?:struct\s+)?(\w+)\s*\(([^)]*)\)\s*(?::\s*([\w<>,.\s]+?))?\s*[;{]", code(p)):
            params = []
            depth, start, text = 0, 0, m.group(2)
            for i, ch in enumerate(text + ","):
                depth += (ch == "<") - (ch == ">")
                if ch == "," and depth == 0:
                    parts = text[start:i].split()
                    if len(parts) >= 2:
                        params.append((" ".join(parts[:-1]), parts[-1]))
                    start = i + 1
            bases = {b.strip() for b in (m.group(3) or "").split(",")}
            out.append((p, m.group(1), params, bases))
    return out


def interfaces(paths):
    return {n for p in paths for n in re.findall(r"\binterface\s+(\w+)", code(p))}


def class_body(path, name):
    text = code(path)
    m = re.search(r"\b(?:class|struct)\s+" + name + r"\b[^{;]*\{", text)
    if not m:
        return ""
    depth = 1
    for i in range(m.end(), len(text)):
        depth += (text[i] == "{") - (text[i] == "}")
        if depth == 0:
            return text[m.end():i]
    return text[m.end():]


FIELD = re.compile(r"^\s*public\s+(?!readonly\b|const\b|static\b|override\b|abstract\b|virtual\b|sealed\b|record\b|class\b|struct\b"
                   r"|enum\b|interface\b)[\w<>?,\[\]. ]+?\s+(\w+)\s*(?:;|=[^=>])", re.M)


def mutable_fields(paths):
    """name of each public field that is not readonly, and of each property with a setter."""
    out = []
    for p in paths:
        text = code(p)
        out += [f"{p}: {n}" for n in FIELD.findall(text)]
        out += [f"{p}: {n}" for n in re.findall(r"\b(\w+)\s*\{\s*get;\s*(?:private\s+)?set;", text)]
    return out


# ---- the types of what code writes ----

MODIFIERS = r"\b(public|private|internal|protected|static|readonly|const|volatile|new|override|virtual|abstract|sealed|required|unsafe|ref|partial)\b"


def member_type(m):
    """The type a field or a property is declared with, as written."""
    head = re.sub(r"^(\[[^\]]*\]\s*)+", "", re.split(r"\{|=>|(?<![=!<>])=(?![=>])|;", m.text, maxsplit=1)[0])
    head = re.sub(MODIFIERS, "", head).strip()
    at = head.rfind(m.name)
    return head[:at].strip() if at > 0 else ""


@functools.lru_cache(None)
def class_fields():
    """type name: {name: (declared type, static)} of the fields, the properties and the positional parameters of each type the compiler declares."""
    out = {}
    for p in ALL_CS:
        for m in outline(p):
            if m.kind in ("field", "property", "const"):
                out.setdefault(m.owner, {})[m.name] = (member_type(m), m.static)
            elif m.kind == "type":
                out.setdefault(m.name, {})
        for _, name, params, _ in records([p]):
            for t, n in params:
                out.setdefault(name, {})[n] = (t, False)
    return out


@functools.lru_cache(None)
def method_returns():
    """type name: {method name: the type it returns, as written} for each method the compiler declares."""
    out = {}
    for p in ALL_CS:
        for m in outline(p):
            if m.kind == "method":
                head = re.sub(r"^(\[[^\]]*\]\s*)+", "", m.text.split("(")[0])
                head = re.sub(MODIFIERS + r"|\b(async|extern)\b", "", head).strip()
                ret = head[:head.rfind(m.name)].strip() if m.name in head else ""
                if ret and ret != "void":
                    out.setdefault(m.owner, {})[m.name] = ret
    return out


def type_name(t):
    """The name of the type t is written as, without its arguments and ?: List for List<int>?."""
    m = re.match(r"\s*(?:global::)?(?:\w+\.)*(\w+)", t or "")
    return m.group(1) if m else ""


def element_type(t, each=False):
    """The type an index into a value of type t gives (a list, an array, the value of a dictionary), or with each what a foreach over it gives."""
    t = (t or "").strip().rstrip("?")
    if t.endswith("[]"):
        return t[:-2]
    m = re.match(r"(?:\w+\.)*(\w+)\s*<(.*)>$", t)
    if not m:
        return ""
    args, depth, start = [], 0, 0
    for i, ch in enumerate(m.group(2) + ","):
        depth += (ch == "<") - (ch == ">")
        if ch == "," and depth == 0:
            args.append(m.group(2)[start:i].strip())
            start = i + 1
    if not args:
        return ""  # unbalanced (a type cut short where a later `>` closes it)
    if each:
        return args[0] if m.group(1) in ("List", "IReadOnlyList", "IList", "IEnumerable", "ICollection", "IReadOnlyCollection", "HashSet", "Queue", "Stack") else ""
    return args[-1] if m.group(1) in ("List", "IReadOnlyList", "IList", "Dictionary", "IReadOnlyDictionary", "SortedDictionary") else ""


@functools.lru_cache(None)
def member_at(path):
    """For each line of path, the innermost member (not a type) whose lines hold it."""
    at = [None] * (code(path).count("\n") + 2)
    for m in outline(path):
        if m.kind != "type":
            for i in range(m.line, min(m.end, len(at) - 1) + 1):
                if at[i] is None or at[i].line <= m.line:
                    at[i] = m
    return at


def enclosing(path, line):
    """The innermost member of path (not a type) whose lines hold line."""
    at = member_at(path)
    return at[line] if 0 <= line < len(at) else None


def offset_in(member, line):
    """The offset in the code of member of the start of line."""
    i = 0
    for _ in range(line - member.line):
        i = member.text.find("\n", i) + 1
        if i == 0:
            return len(member.text)
    return i


NOT_TYPES = {"return", "new", "is", "as", "case", "out", "in", "else", "await", "throw", "yield", "goto", "using", "var", "ref", "readonly", "static", "const"}


@functools.lru_cache(None)
def declared_in(scope):
    """name: [(offset, type)] of each declaration of a local or a parameter in the code scope, in order. The type is as written, or ("call", receiver,
    method) for `var x = receiver.Method(...)`, ("path", a.b) for `var x = a.b;`, ("each", a.b) for `foreach (var x in a.b)`."""
    out = {}
    path = r"((?:[A-Za-z_]\w*(?:\[[^\]]*\])*!?\s*\.\s*)*[A-Za-z_]\w*(?:\[[^\]]*\])*)!?"
    rules = [
        (r"(?:^|[\s(,;{])(?:(?:ref|out|in|readonly|scoped)\s+)?((?:\w+\.)*[A-Za-z_]\w*(?:<[^;=(){}]*?>)?(?:\[\])?\??)\s+([A-Za-z_]\w*)\s*(?=[=;,)]|\bin\b|$)",
         lambda m: m.group(1) if m.group(1) not in NOT_TYPES else None),
        (r"\bvar\s+([A-Za-z_]\w*)\s*=\s*(?:new\s+((?:\w+\.)*\w+(?:<[^;(){}]*?>)?)|\(\s*([A-Z][\w.<>?,\s]*?)\s*\)|(" + RECEIVER + r")?([A-Za-z_]\w*)\s*\()",
         lambda m: m.group(2) or m.group(3) or ("call", m.group(5) or "", m.group(6))),
        (r"\bvar\s+([A-Za-z_]\w*)\s*=\s*" + path + r"\s*;", lambda m: ("path", m.group(2))),
        (r"\bforeach\s*\(\s*var\s+([A-Za-z_]\w*)\s+in\s+" + path + r"\s*\)", lambda m: ("each", m.group(2))),
        (r"\b(?:is|case)\s+((?:\w+\.)*[A-Z]\w*(?:<[^;(){}]*?>)?)\s+([A-Za-z_]\w*)\b", lambda m: m.group(1)),
    ]
    for i, (rule, typed) in enumerate(rules):
        for m in re.finditer(rule, scope, re.M):
            t = typed(m)
            name = m.group(2) if i in (0, 4) else m.group(1)
            if t:
                out.setdefault(name, []).append((m.start(), t))
    for v in out.values():
        v.sort(key=lambda x: x[0])
    return out


def local_type(scope, name, before):
    """The type the local or parameter name is declared with in the code scope, at its last declaration before the offset before ("" when it is not one)."""
    t = ""
    for at, typed in declared_in(scope).get(name, ()):
        if at < before:
            t = typed
    return t


@functools.lru_cache(None)
def receiver_type(path, line, receiver):
    """The type of the expression receiver, written on line of path: its first name is a local, a parameter, a field or a type, and each name after it
    a field or a property ("" when it cannot be told: a call, a member the compiler does not declare)."""
    receiver = re.sub(r"\s+", "", receiver).replace("!", "").replace("?.", ".")
    m = enclosing(path, line)
    owner = m.owner if m else None
    parts = re.findall(r"[A-Za-z_]\w*(?:\[[^\]]*\])*|\(", receiver)
    if not parts or "(" in parts:
        return ""
    fields = class_fields()
    first = re.sub(r"\[.*$", "", parts[0])
    indexed = parts[0].count("[")
    if first == "this":
        t = owner or ""
    else:
        scope = m.text if m else ""
        t = local_type(scope, first, offset_in(m, line + 1) if m else 0)
        if isinstance(t, tuple) and t[0] == "call":
            # var x = receiver.Method(...): what Method returns
            on = type_name(receiver_type(path, line, t[1])) if t[1] else owner
            t = method_returns().get(on or "", {}).get(t[2], "")
        elif isinstance(t, tuple):
            # var x = a.b; foreach (var x in a.b): the type of a.b, or of its elements
            of = receiver_type(path, line, t[1]) if t[1] != receiver else ""
            t = element_type(of, True) if t[0] == "each" else of
        if not t and owner and first in fields.get(owner, {}):
            t = fields[owner][first][0]
        if not t and first in fields:
            t = first
    for _ in range(indexed):
        t = element_type(t)
    for part in parts[1:]:
        name = re.sub(r"\[.*$", "", part)
        t = fields.get(type_name(t), {}).get(name, ("", False))[0]
        for _ in range(part.count("[")):
            t = element_type(t)
        if not t:
            return ""
    return t


MUTATORS = r"(?:Add|AddRange|Insert|InsertRange|Remove|RemoveAt|RemoveAll|RemoveRange|Clear|TryAdd|Sort|Reverse|Push|Pop|Enqueue|Dequeue|UnionWith|ExceptWith|IntersectWith|Truncate|CopyTo)"
ASSIGN = r"\s*(?:=(?![=>])|\+=|-=|\*=|/=|%=|\|=|&=|\^=|<<=|>>=|\?\?=|\+\+|--)"
RECEIVER = r"((?:[A-Za-z_]\w*(?:\[[^\]]*\])*!?\??\s*\.\s*)*[A-Za-z_]\w*(?:\[[^\]]*\])*!?)\s*\??\.\s*"


@functools.lru_cache(None)
def field_writes(path):
    """(line, member, type written, field, code) for each write in path to a field or a property: an assignment, an increment, a write of an element of it,
    a call of a method that changes a collection, a ref or out of it. The type written is the declaring type of an unqualified field of the member's own type,
    the type of the receiver of a qualified one, or "" when the receiver's type cannot be told."""
    fields = class_fields()
    out = []
    lines = code(path).split("\n")
    for i, line in enumerate(lines, 1):
        hits = []
        for m in re.finditer(RECEIVER + r"([A-Za-z_]\w*)(?:" + ASSIGN + r"|\s*\[[^\]]*\]\s*=(?![=>])|\s*\.\s*" + MUTATORS + r"\s*\()", line):
            hits.append((m.group(1), m.group(2), m.start()))
        for m in re.finditer(r"(?:\+\+|--)\s*" + RECEIVER + r"([A-Za-z_]\w*)\b|\b(?:ref|out)\s+" + RECEIVER + r"([A-Za-z_]\w*)\b", line):
            hits.append((m.group(1) or m.group(3), m.group(2) or m.group(4), m.start()))
        member = None
        for recv, name, at in hits:
            member = member or enclosing(path, i)
            t = receiver_type(path, i, recv)
            out.append((i, member, type_name(t), name, line.strip()[:120]))
        bare = re.finditer(r"(?<![\w.])([A-Za-z_]\w*)(?:" + ASSIGN + r"|\s*\[[^\]]*\]\s*=(?![=>])|\s*\.\s*" + MUTATORS + r"\s*\()"
                           r"|(?:\+\+|--)\s*(?<![\w.])([A-Za-z_]\w*)\b", line)
        for m in bare:
            name = m.group(1) or m.group(2)
            member = member or enclosing(path, i)
            if not member or name not in fields.get(member.owner, {}):
                continue
            header = member.text.split("{")[0].split("=>")[0]
            params = header[header.find("("):] if "(" in header else ""
            if re.search(r"\b" + re.escape(name) + r"\s*[=,)]", params) or local_type(member.text, name, len(member.text)) and not name.startswith("_"):
                continue  # a parameter or a local of that name
            out.append((i, member, member.owner, name, line.strip()[:120]))
    return out


@functools.lru_cache(None)
def writer_members():
    """type name: {member name: field} for each method, property or operator of a type that writes an instance field of its own object
    (a field initializer and a constructor make the object and are not writes), directly or by calling another such member of its own type."""
    out = {}
    for p in ALL_CS:
        for i, member, written, name, _ in field_writes(p):
            if member and member.kind not in ("ctor", "field", "const", "type") and written == member.owner \
                    and not class_fields().get(written, {}).get(name, ("", True))[1]:
                out.setdefault(member.owner, {}).setdefault(member.name, name)
    for _ in range(4):
        for p in ALL_CS:
            for m in outline(p):
                own = out.get(m.owner, {})
                if m.kind in ("method", "property", "indexer", "operator") and m.name not in own:
                    for w in list(own):
                        if re.search(r"(?<![\w.])(?:this\s*\.\s*)?" + re.escape(w) + r"\b", m.text.split("{", 1)[-1]):
                            out.setdefault(m.owner, {})[m.name] = own[w]
                            break
    return out


AFTER_DECLARE = ["binder", "flow", "assemble", "lowering", "il", "image", "vm", "c"]


# What a compile reports, which is not a part of the symbol table: the diagnostics (as shown, and as a kept layer remarks them), the uses of the host,
# the libraries the program uses (a set of files)
OUTPUT = re.compile(r"\b(Diagnostics|Diagnostic|Remarks|Remark|Reports|Reported|HostUse|BodyRefusal)\b|^HashSet<SourceFile>")


@functools.lru_cache(None)
def symbol_classes():
    """The types of the objects the symbol table is made of: the types of the symbols layer and the declared program that Compilation reaches through the
    types of the instance fields of what it reaches (an output of the compile it holds is not a part of it)."""
    home = {m.name for p in layer("symbols") + layer("program") for m in outline(p) if m.kind == "type"}
    seen, todo = set(), ["Compilation"]
    while todo:
        c = todo.pop()
        if c not in seen:
            seen.add(c)
            todo += [w for t, static in class_fields().get(c, {}).values() if not static and not OUTPUT.search(t)
                     for w in re.findall(r"[A-Za-z_]\w*", t) if w in home]
    return seen


def outputs_held():
    """Fields of the symbol table that hold an output of the compile: what is written after Declare, in the object Declare made."""
    return [f"{p}:{m.line}: {m.owner}.{m.name} ({member_type(m)}) is an output of the compile, held by the symbol table"
            for p in layer("symbols") + layer("program") for m in outline(p)
            if m.kind in ("field", "property") and not m.static and m.owner in symbol_classes() and OUTPUT.search(member_type(m))]


def session_tables():
    """The types the session makes once, as its own fields: an intern table of the session, which grows as it interns."""
    return set(re.findall(r"\bprivate\s+readonly\s+(\w+)\s+_\w+\s*=\s*new\s+\1\s*\(", code(COMPILER + "/Session.cs")))


@functools.lru_cache(None)
def member_owners():
    """member name: the types that declare a member of that name."""
    out = {}
    for p in ALL_CS:
        for m in outline(p):
            if m.kind != "type":
                out.setdefault(m.name, set()).add(m.owner)
    return out


@functools.lru_cache(None)
def callees(member):
    """(type, member name) of each member of a type the compiler declares that the code of member names: unqualified in its own type's code,
    through the type's name, through a receiver of that type, or through a receiver whose type cannot be told when one type alone declares the name."""
    owners = member_owners()
    text = member.text
    body = text.split("{", 1)[-1] if member.kind in ("method", "ctor", "property", "indexer", "operator") and "{" in text else text
    out = set()
    for m in re.finditer(r"(?<![\w.])([A-Za-z_]\w*)\b", body):
        if member.owner in owners.get(m.group(1), ()):
            out.add((member.owner, m.group(1)))
    for m in re.finditer(r"\bnew\s+([A-Za-z_]\w*)\s*\(", body):
        out.add((m.group(1), m.group(1)))
    for m in re.finditer(RECEIVER + r"([A-Za-z_]\w*)\b", text):
        name = m.group(2)
        if name not in owners:
            continue
        recv = re.sub(r"\s+", "", m.group(1))
        if recv in owners.get(name, ()):
            out.add((recv, name))
            continue
        if re.fullmatch(r"int|uint|float|double|long|ulong|short|ushort|byte|sbyte|char|bool|string|object|decimal|base", recv):
            continue
        line = member.line + text.count("\n", 0, m.start())
        t = type_name(receiver_type(member.path, line, m.group(1)))
        if not t and re.fullmatch(r"[A-Z]\w*", recv):
            continue  # a static member of a type the compiler does not declare (Math, Console)
        if t in owners[name]:
            out.add((t, name))
        elif not t and len(owners[name]) == 1:
            out.add((next(iter(owners[name])), name))
    return out


def symbols_written_after_declare():
    """Writes to an object of the symbol table after Declare (Declarer.cs fills it; the constructors make it):
    - in the layers after Declare, a write to a field or a property of a type of the symbol table, or to an element of it, or a call that changes the object
      it holds; a receiver whose type cannot be told is counted when the name is a field of the symbol table (a field of another type with the same name
      has to be written through a receiver of a known type);
    - a method or a property of the symbols layer or the declared program that writes an object of the symbol table (a lazy memo, a table filled on the
      first lookup, an interner that grows), and that code after Declare reaches. An intern table the session makes once may grow its own private tables."""
    classes = symbol_classes()
    fields = class_fields()
    names = {n for c in classes for n, (t, static) in fields.get(c, {}).items() if not static and not OUTPUT.search(t)}
    writers = writer_members()
    # The members of these types that write are found below, with what reaches them
    home_types = {m.name for p in layer("symbols") + layer("program") for m in outline(p) if m.kind == "type"}
    hits = []
    after = [p for name in AFTER_DECLARE for p in layer(name)]
    for p in after:
        for i, member, written, name, text in field_writes(p):
            if member and member.kind in ("field", "const") and member.owner not in classes:
                continue  # the initial value of a field of another type
            if written in classes and name in fields.get(written, {}) and not OUTPUT.search(fields[written][name][0]) or not written and name in names:
                hits.append(f"{p}:{i}: {written or '?'}.{name} is written: {text}")
        # A call, through a field of the symbol table, of a method that changes the object the field holds (one of a type outside the symbol table's layers)
        for i, line in enumerate(code(p).split("\n"), 1):
            for m in re.finditer(RECEIVER + r"([A-Za-z_]\w*)\s*\.\s*(\w+)\s*\(", line):
                owner = type_name(receiver_type(p, i, m.group(1)))
                if owner in classes and m.group(2) in fields.get(owner, {}) and not OUTPUT.search(fields[owner][m.group(2)][0]):
                    held = type_name(fields[owner][m.group(2)][0])
                    if m.group(3) in writers.get(held, {}) and not re.match(MUTATORS + "$", m.group(3)) and held not in home_types:
                        hits.append(f"{p}:{i}: {owner}.{m.group(2)} is written by {held}.{m.group(3)}: {line.strip()[:100]}")
    # Members of the symbols layer and the declared program that write the symbol table, and the code after Declare that reaches them
    exempt = session_tables()
    home = layer("symbols") + layer("program")
    direct = {}
    for p in home:
        for i, member, written, name, text in field_writes(p):
            if not member or member.kind in ("ctor", "field", "const", "type"):
                continue
            if written in exempt and written == member.owner and name.startswith("_"):
                continue
            if written in classes and name in fields.get(written, {}) and not OUTPUT.search(fields[written][name][0]) or not written and name in names:
                direct.setdefault((member.owner, member.name), (p, i, f"{written or '?'}.{name}"))
    # Who reaches each writer: the members of the symbols layer and the declared program that call it, and the members after Declare that call one of those
    callers = {}
    for p in home + [q for name in AFTER_DECLARE for q in layer(name)]:
        for m in outline(p):
            if m.kind != "type":
                for c in callees(m):
                    callers.setdefault(c, []).append(m)
    after = {p for name in AFTER_DECLARE for p in layer(name)}
    for (owner, name), (p, i, what) in sorted(direct.items(), key=lambda kv: kv[1][:2]):
        seen, todo, sites = {(owner, name)}, [((owner, name), "")], []
        while todo:
            target, via = todo.pop()
            for m in callers.get(target, []):
                if m.path in after:
                    sites.append(f"{m.path}:{m.line} {m.owner}.{m.name}" + (f" (through {via})" if via else ""))
                elif (m.owner, m.name) not in seen and m.kind in ("method", "property", "indexer", "operator"):
                    seen.add((m.owner, m.name))
                    todo.append(((m.owner, m.name), via or f"{m.owner}.{m.name}"))
        if sites:
            sites = sorted(set(sites))
            hits.append(f"{p}:{i}: {owner}.{name} writes {what}, and code after Declare reaches it in {len(sites)} members, as {'; '.join(sites[:3])}")
    return hits


# ---- what the predicates check ----

def il_ops_are_roots():
    """An operation (IlOp) and a place whose read faults (IlSlot) never sit inside an expression (IlExpr)."""
    il = layer("il")
    hits = [f"no interface {n} in the IL" for n in ["IlOp", "IlSlot"] if n not in interfaces(il)]
    recs = records(il)
    ops = {"IlOp", "IlSlot"} | {r[1] for r in recs if r[3] & {"IlOp", "IlSlot"}}
    for p, name, params, bases in recs:
        if "IlExpr" not in bases:
            continue
        if "IlOp" in bases:
            hits.append(f"{p}: {name} is both an expression and an operation")
        for t, n in params:
            if any(re.search(r"\b" + o + r"\b", t) for o in ops):
                hits.append(f"{p}: {name}.{n} holds an operation inside an expression")
    return hits


def il_kinds(pattern):
    """IL records whose name matches pattern."""
    return [f"{p}: {name}" for p, name, _, _ in records(layer("il")) if re.fullmatch(pattern, name)]


def bound_syntax_kinds():
    """Bound kinds that are syntax: a parenthesized expression, an identifier, a member access."""
    return [f"{p}: {name}" for p, name, _, bases in records(layer("bound")) if bases & {"BoundExpr", "BoundStmt"}
            and re.fullmatch(r"(Bound)?(Paren\w*|Name|Identifier|Ident|SimpleName|MemberAccess|Member)", name)]


def one_builder(type_name, builder):
    """new type_name( only in the file that declares class builder, and type_name exists."""
    src = files(COMPILER, ".cs")
    if not find(src, r"\b(class|record|struct)\s+" + type_name + r"\b"):
        return [f"no {type_name} in {COMPILER}"]
    home = [h.split(":")[0] for h in find(src, r"\bclass\s+" + builder + r"\b")]
    return find([p for p in src if p not in home], r"\bnew\s+" + type_name + r"\s*\(")


def interner_only(pattern):
    src = files(COMPILER, ".cs")
    home = [h.split(":")[0] for h in find(layer("symbols"), r"\bclass\s+TypeTable\b")]
    return ([] if home else ["no TypeTable in the symbol table"]) + find([p for p in src if p not in home], pattern)


def lvalue_entrances():
    """Two modules that judge lvalues, and lvalue judgments outside the binder."""
    src = files(COMPILER, ".cs")
    modules = find(src, r"\bclass\s+(Lvalues|Places)\b")
    after = [p for p in src if p not in layer("binder")]
    return (modules if len(modules) > 1 else []) + find(after, r"\b(Lvalues|Places)\.\w+\(")


def variables_judged():
    """A judgment of whether a struct is in a variable outside the binder's Lvalues: lowering, the IL and the emitters read PlaceArg."""
    return find(LOWERING + layer("il") + EMITTERS, r"\b(IsVariable|IsStructPlace|VariableOf)\s*\(|\bnew\s+Places\b")


def record_has(paths, name, wanted):
    """The record or class name declares each wanted member."""
    for p in paths:
        text = code(p)
        m = re.search(r"\brecord\s+" + name + r"\s*\(([^)]*)\)", text)
        body = (m.group(1) if m else "") + class_body(p, name)
        if m or body:
            return [f"{p}: {name} has no {w}" for w in wanted if not re.search(r"\b" + w + r"\b", body)]
    return [f"no {name}"]


def flow_is_a_function():
    """Flow.Analyze takes one bound body and gives what it found. The analysis (and Reach, which it asks) has no sink of diagnostics,
    names no file, has no static state, and writes no field but the state of its own walk (a field whose name starts with _)."""
    paths = layer("flow") + [COMPILER + "/Reach.cs"]
    entry = find(layer("flow"), r"\bpublic\s+static\s+FlowResult\s+Analyze\s*\(\s*BoundBody\s+\w+\s*\)")
    return (([] if entry else ["no Flow.Analyze(BoundBody) that gives a FlowResult"])
            + find(paths, r"\b(Diagnostics|Remarks|SourceFile)\??\s+\w+\s*[;,)=]|\bnew\s+(Diagnostics|Remarks)\s*\(")
            + find(paths, r"\bstatic\s+(readonly\s+)?[\w<>?,\[\]]+\s+\w+\s*(;|=(?![=>]))")
            + find(paths, r"\.(?!_)\w+\s*(=(?![=>])|\+\+|--|\+=|-=)")
            + test_named("FlowAnalysis_IsAFunctionOfOneBoundBody"))


def binder_per_body():
    """The bind of one site makes its own state (BinderState is made where a site is bound, and by the constants pass), the binder of a program holds only
    what Declare and the constants pass made (no field it writes), the binder layer has no static state and writes nothing of the compile (it reports into
    the Reports of the bind), and binding every body in another order, again and alone gives what it gave"""
    binder = layer("binder")
    home = compiler("Binder.cs", "BindConstants.cs")
    held = [f"{COMPILER}/Binder.cs: Binder.{n} is written" for n in
            re.findall(r"^\s*(?:public|private|internal)\s+(?!readonly\b|const\b|static\b)(?:[\w<>?,\[\]]+\s+)+?(\w+)\s*(?:=(?!>)[^;]*)?;\s*$",
                       class_body(COMPILER + "/Binder.cs", "Binder"), re.M)]
    return (find([p for p in binder if p not in home], r"\bnew\s+BinderState\s*\(") + held
            + find(binder, r"\bstatic\s+(readonly\s+)?[\w<>?,\[\]]+\s+\w+\s*(;|=(?![=>]))")
            + find(binder, r"\b(_c|C|c|_b\.C)\.(Diags|HostUses|UsedLibraries|Reports|Error|Refuse|UseLibrary|UseTuple)\b")
            + test_named("EveryBody_BindsTheSame_InAnyOrder_AgainAndAlone") + test_named("EveryBodyOfTcs_BindsTheSame_InAnyOrder_AndAgain_AndASpreadOfThemAlone", (r"\bFresh\(", "bind bodies alone with a binder that bound nothing before")))


def expression_entrances():
    """The public methods of the expression binder that bind an expression (an ExprSyntax to an Operand) are Synthesize and Check, and the parts call no other"""
    body = class_body(COMPILER + "/BindExpressions.cs", "ExprBinder")
    names = set(re.findall(r"\bpublic\s+Operand\s+(\w+)\s*\(\s*ExprSyntax\b", body))
    return ([f"{COMPILER}/BindExpressions.cs: ExprBinder.{n} binds an expression" for n in sorted(names - {"Synthesize", "Check"})]
            + [f"{COMPILER}/BindExpressions.cs: no ExprBinder.{n}" for n in sorted({"Synthesize", "Check"} - names)]
            + find(layer("binder"), r"\bExprs\.(Bind|BindOpen|BindCondition|Argument)\(")
            + test_named("SynthesizeTowardAType_GivesItToWhatHasNoTypeOfItsOwn_AndConvertsNothing")
            + test_named("SynthesizeOfAReceiver_LeavesItsConditionalAccessOpenForWhatGoesOn"))


ALL_CS = files(COMPILER, ".cs") + EMITTERS + files("src/tcs/Api", ".cs") + files("src/tcs/Cli", ".cs")
VM_C = files("src/tcs-vm", ".c") + files("src/tcs-vm", ".h")
MIGRATE = ["src/tcs-runtime/model/tcs_migrate.c", "src/tcs-runtime/model/tcs_migrate.h"]
HOSTS = ["src/tcs_build.c", "src/tcs_build.h", "src/vm_player.c", "web/player/main.ts"] + files("lider/src/Core", ".cs")


# ---- one place decides ----

def interner_per_session():
    """The interner of types is made once per session (a field of Session it initializes), so a type is the same object in every compile of the session."""
    return (find([p for p in ALL_CS if not p.endswith("/Session.cs")], r"\bnew\s+TypeTable\s*\(")
            + ([] if "TypeTable" in session_tables() else [f"{COMPILER}/Session.cs: no TypeTable the session makes once, as a field of its own"]))


def diagnostics_read():
    """Code that reads what was reported to decide something: the count, the items or a query of a Diagnostics, or a truncation of it. What is reported is
    added and never read back, but where the session takes the diagnostics of a part as they are (a loop that adds every one), and where it decides which
    outputs run and gives the sorted diagnostics (the member that calls Sorted)."""
    adders = {"Error", "Refuse", "Add"}
    lists = {"Diagnostics", "Remarks"}
    readers = {m.name for m in outline(COMPILER + "/Text.cs") if m.owner in lists and m.kind != "ctor"} - adders
    near = re.compile(r"\.\s*(" + "|".join(sorted(readers)) + r")\b")
    hits = []
    for p in ALL_CS:
        if p.endswith("/Text.cs"):
            continue  # Diagnostics itself
        lines = code(p).split("\n")
        for i, line in enumerate(lines, 1):
            if not near.search(line):
                continue
            for m in re.finditer(RECEIVER + r"([A-Za-z_]\w*)\b", line):
                if m.group(2) not in readers or type_name(receiver_type(p, i, m.group(1))) not in lists:
                    continue
                # Taken whole, each as it is or resolved against the parse of the compile (Compilation.Shown)
                if re.match(r"\s*foreach\s*\(\s*var\s+(\w+)\s+in\s+[\w.!]+\.Items\s*\)\s*[\w.!]+\.Add\(\s*(?:\1|[\w.!]+\.Shown\(\s*\1\s*\))\s*\)\s*;\s*$", line):
                    continue
                if m.group(2) == "Items" and re.search(r"\bnew\s+\w+\s*\([^;]*" + re.escape(m.group(1)) + r"\s*\.\s*Items\b", line):
                    continue  # what a part reported, given whole as its result
                member = enclosing(p, i)
                if p.endswith("/Session.cs") and member and ".Sorted(" in member.text and m.group(2) in ("CSharpErrorSince", "ErrorCount", "Sorted"):
                    continue
                hits.append(f"{p}:{i}: reads {m.group(2)} of the diagnostics: {line.strip()[:100]}")
                break
    return hits


def deferred_refusals():
    """A refusal kept to be reported or dropped later, by what else is reported: a type that holds a diagnostic to report later, a flag that says the
    statement has refused already, and the functions that decide it (a refusal goes to the reports where it is made)."""
    hits = []
    for p in ALL_CS:
        for m in outline(p):
            if m.kind == "type" and re.search(r"\brecord\s+\w+\s*\([^)]*\b(Diagnostic|Remark)\s+\w+", m.text):
                hits.append(f"{p}:{m.line}: {m.name} holds a diagnostic to report later")
            elif m.kind in ("field", "property") and re.search(r"\bbool\b", member_type(m)) and re.match(r"(Refused|Failed)\w*$", m.name) \
                    and p in layer("binder") + layer("program"):
                hits.append(f"{p}:{m.line}: {m.owner}.{m.name} says that something was refused already")
    return hits + find(ALL_CS, r"\b(ReportRefused|HasErrorIn|IsCascadeError|DropCSharpErrorsFrom|HasSubsetError|HasSyntaxError)\b|StartsWith\(\"CS\"\)", strings=True)


# A match by name or by text: a lookup, overload resolution, a comparison of a name or of the text Names makes, a built-in member found by its text,
# and a member chosen by its number of parameters
LOOKUP = (r"\b(Lookup|Overloads|ByName)\b|\.Name\s*[!=]=|[!=]=\s*[\w.!]*\.Name\b|\.Name\s*\)\s*[!=]=|\bNames\.\w+\([^;]*\)\s*[!=]=(?!\s*null\b)|[!=]=\s*Names\.\w+\("
          r"|\.(Builtin|BuiltinOwner)\s*[!=]=\s*\"[^\"]|\b(ParamCount|RequiredParamCount)\s*[!=<>]=?\s*\d|\.Params\.Count\s*[!=<>]=?\s*\d")


# A lookup of a member by its name: a lookup in a table of members, overload resolution, a member compared with a name written in the code
FINDS = r"\.Lookup\(|\bBuiltins\.Lookup\(|\bOverloads\b"


def lookups(paths):
    """Matches by name or by text in paths, and calls from them of a member elsewhere that looks a member up by its name."""
    hits = find(paths, LOOKUP, strings=True)
    finds = {(m.owner, m.name) for p in ALL_CS if p not in paths for m in outline(p)
             if m.kind in ("method", "property") and re.search(FINDS, m.text)}
    for p in paths:
        for m in outline(p):
            if m.kind != "type":
                for o, n in sorted(callees(m) & finds):
                    hits.append(f"{p}:{m.line}: {m.owner}.{m.name} calls {o}.{n}, which looks a member up by its name")
    return hits


def il_reaching(pattern):
    """IL expressions that hold, through the fields of the records they hold (an expression or not), a type matching pattern: what an expression holds,
    however deep, is an expression."""
    recs = {name: (p, params, bases) for p, name, params, bases in records(layer("il"))}
    hits = []
    for name, (p, params, bases) in recs.items():
        if "IlExpr" not in bases:
            continue
        for t, n in params:
            seen, todo = set(), [(t, f"{name}.{n}")]
            while todo:
                tt, path = todo.pop()
                if re.search(pattern, tt):
                    hits.append(f"{p}: {path} ({tt})")
                    break
                for w in re.findall(r"[A-Za-z_]\w*", tt):
                    if w in recs and w not in seen and "IlExpr" not in recs[w][2]:
                        seen.add(w)
                        todo += [(t2, f"{path}.{n2}") for t2, n2 in recs[w][1]]
    return hits


def names_made_outside_names():
    """Name text of an entity made outside Names: a C symbol prefix of Names (or of a lifted function, or of the host) written elsewhere, and a name
    joined from the text of names (a separator between them) outside Names."""
    prefixes = re.findall(r"\b(\w+_)\b", re.search(r"SymbolPrefixes\s*=\s*\(([^;]*)\)", read(COMPILER + "/Names.cs")).group(1)) if exists(COMPILER + "/Names.cs") else []
    alt = "|".join(sorted(set(prefixes) | {"tcs_host_", "tcs_closure", "tcs_lifted", "tcs_lambda"}, key=len, reverse=True))
    paths = [p for p in ALL_CS if not p.endswith("/Names.cs")] + files("tools/lub-gen", ".cs")
    # Two parts of a name joined by a separator: the text of Names, a full name, an owner, a namespace, an order or the body a name is made in
    joined = find([p for p in ALL_CS if not p.endswith("/Names.cs")], r'(\bNames\.\w+\([^;]*?\)|(?<![\w.])(?:[\w.]*\.)?(FullName|Owner|Namespace|Order|_body))\s*\+\s*"[._:]"\s*\+\s*'
                         r'(Names\.\w+\(|[\w.]*\b(Name|name|Names)\b)', strings=True)
    # The text of a diagnostic shows names to the reader and is not a name
    joined = [h for h in joined if not re.search(r"\b(Error|Refuse|Warning|Fail\.\w+|Internal|Limit|Report)\s*\(|\"CS\d|\"TCS\d", h)]
    return find(paths, r'"(' + alt + r')[^"]*"\s*\+|"<lambda|"_of_"', strings=True) + joined


def order_outside_order():
    """Order decided outside the order pass. The order pass makes each temporary (IlTemp is the IL of a temporary the bound tree has): the IL generator
    makes an IlTemp only from one, never one it names itself, and does not count reads to choose one. An emitter emits each IL statement where it
    stands: it holds no IL statement to emit later (a temporary is a local it emits at once), and has no function that moves, copies or reorders an
    operand because of what a later operation writes."""
    hits = find([p for p in ALL_CS if not p.endswith("/IlGen.cs") and p not in layer("il")], r"\bnew\s+IlTemp\s*\(")
    for m in members([COMPILER + "/IlGen.cs"]):
        if m.kind == "method" and re.match(r"Reads\w*$", m.name):
            hits.append(f"{m.path}:{m.line}: IlGen.{m.name} counts the reads of a temporary")
        for i, line in enumerate(m.text.split("\n")):
            if re.search(r"\bnew\s+IlTemp\s*\(", line) and (re.search(r"\bNames\.Temp\(", line) or re.search(r"\bReads\w*\(", m.text)):
                hits.append(f"{m.path}:{m.line + i}: the IL generator makes a temporary of its own: {line.strip()[:100]}")
    for p in EMITTERS:
        for m in outline(p):
            if m.kind in ("field", "property") and re.search(r"\b(List|Queue|Stack)<\s*Il(Temp|Stat|Local)\b", member_type(m)):
                hits.append(f"{p}:{m.line}: {m.owner}.{m.name} ({member_type(m)}) holds IL to emit later")
        for i, line in enumerate(code(p).split("\n"), 1):
            if re.search(r"\bIlTemp\b", line) and not re.search(r"\b(is|case)\s+IlTemp\s+\w+", line):
                hits.append(f"{p}:{i}: {line.strip()[:100]}")
    hits += find(EMITTERS, r"\b(WritesDestLast|MayRead|CSequence|IlNullChecks|Forward|FlushPending|OfVariable|PendingRead|PendingAt)\s*\(|\bvoid\s+Fill\s*\(")
    return hits


def refusals_outside_rows():
    """Refusals that are not a row of the one table: a refusal made outside the file that declares Refusal (where the rows are), a refusal of free text
    (Refuse("...") and an entrance that takes the text), and a reason or the outputs it stops left to a default."""
    home = [p for p in ALL_CS if find([p], r"\brecord\s+Refusal\b")]
    others = [p for p in ALL_CS if p not in home]
    return (find(others, r"\bnew\s+Refusal\s*\(|\bRefusal\.\w+\s*\(")
            + find(ALL_CS, r"\bRefuse\s*\(\s*\"", strings=True)
            + find(ALL_CS, r"\bvoid\s+(Refuse|Fail)\w*\s*\(\s*string\s+\w+")
            + find(ALL_CS, r"\b(Reason|Outputs)\s+\w+\s*=\s*(Reason|Outputs)\."))


def check_passes():
    """A check that runs apart from binding a form: a member of the binder that walks what the bind collected (Facts) and refuses, and one that refuses
    a form by reading its syntax again (a Refuse* member that tests syntax kinds)."""
    hits = []
    for p in layer("binder"):
        for m in outline(p):
            if m.kind != "method":
                continue
            body = m.text
            own = {mm.name: mm.text for mm in outline(p) if mm.owner == m.owner and mm.kind == "method"}
            refuses = re.search(r"\bRefuse\w*\(|\.Error\(", body) or any(re.search(r"(?<![\w.])" + n + r"\s*\(", body) and re.search(r"\bRefuse\w*\(", t)
                                                                         for n, t in own.items() if n != m.name)
            if re.search(r"\bforeach\s*\([^)]*\bin\s+[\w.]*Facts\.\w+", body) and refuses:
                hits.append(f"{p}:{m.line}: {m.owner}.{m.name} refuses what the bind collected, after it")
            elif re.match(r"Refuse\w+$", m.name) and re.search(r"\bis\s+\w+Syntax\b", body):
                hits.append(f"{p}:{m.line}: {m.owner}.{m.name} refuses by reading the syntax again")
    return hits


# The exits of the passes after the binder: a call of a failure of the emitters, a list of what a pass could not do, an exception
EXIT = r"\b_?[Ff]ail\.(Limit|Internal|Report)\s*\(|\b(Broken|Missed|_internal|InternalErrors)\.Add\s*\(|\bthrow\s+new\b"
# The exits an emitter may have, each with why it is not "this IL cannot be emitted": (pattern on the call and its message, why)
EMITTER_EXITS = [
    (r"Limit\(.*(too many (types|functions|registers)|operand out of range|jump too far|struct nesting too deep)",
     "a limit of the format of the VM module"),
    (r"Limit\((entryError|\"no class for export|\"--digest-f32 requires)|Internal\(error\)",
     "the command names an entry, an export or an option that the program does not have"),
    (r"Internal\(.*(no entry for the type|no type (index|entry) for|no leaves for|no leaf|\"no field|\"no enum|\"no static|unknown (field|method|struct|static field"
     r"|call target class|class|constructor|base class|host function|host value)|\bno (constructor|method|static method|host function|host value|host method"
     r"|host interface method)\b|no static initializer|type table: no fields for|\"fields of|no enum \{|duplicate (class|struct|enum|field)|metadata mismatch"
     r"|The given key|Sequence contains more than one matching element|no IL body|has no body|invalid layout hash|missing runtime/)",
     "the image is made from the IL and the emitter's tables from the image: an entity the IL names that they lack, or have twice, is a bug of the export"),
    (r"Internal\(.*(has no type|without a (target )?type|local has no initializer/type|type has no storage layout)",
     "IlTypeCheck gives every value expression and every local a type"),
    (r"Internal\(.*(unknown name|unbound IL variable|is not a cell|\"not a cell|expression is not a place)",
     "the IL reads only the locals, parameters and cells its function declares (the stage verifiers of closure conversion check the cells)"),
    (r"Internal\(.*(without a conversion|: null as|: lambda as|: method group as|on non-(List|Dictionary)|: invoke on|non-delegate|not a delegate|arity|receiver is not"
     r"|operands are not numeric|IlAs to|operand is not Nullable|target is static|target is not static|null compared with null|missing (its )?receiver|needs argument"
     r"|missing argument|arguments without a constructor|does not end with its value|lifted outside a body|unknown comparator mode|number format: spec is not one of"
     r"|invalid unary operator|only \(found, value\) built-in calls write places)",
     "IlTypeCheck checks the types of the operands of each node and the arguments of each call, and the binder takes only constant standard formats"),
    (r"Internal\(.*(struct dependency cycle|cannot emit a program with TinyC# diagnostics|cannot instantiate interface)",
     "the binder refuses a cycle of struct fields (CS0523) and new of an interface (CS0144), and an emitter runs only on a program without errors"),
]
# The exits of the image and of lowering that are asserts: a stage verifier finding that a pass broke its exit form
IMAGE_EXITS = [
    (r"_internal\.Add\((broken|pass \+|\"value semantics: \" \+ broken|\"desugar: \" \+ held|\"instantiate: a body whose summary)",
     "a stage verifier (TCS_VERIFY) found a pass whose output breaks its exit form: a bug of that pass"),
    (r"InternalErrors\.Add\(ie\)", "the export hands on what it found"),
]


def exits(paths, allowed):
    """The exits in paths that are not allowed: file:line and the call."""
    hits = []
    for p in paths:
        text = code(p, True)
        for m in re.finditer(EXIT, text):
            end = text.find(";", m.end())
            call = re.sub(r"\s+", " ", text[m.start():end if end > 0 else m.end() + 200])
            if not any(re.search(pattern, call) for pattern, _ in allowed):
                hits.append(f"{p}:{text.count(chr(10), 0, m.start()) + 1}: {call[:110]}")
    return hits


@functools.lru_cache(None)
def syntax_readers():
    """(type, member) of the members of the front end that read syntax: that name a type of the AST, or call such a member, and a member of an interface
    that such a member implements."""
    front = layer("shared") + layer("symbols") + layer("program") + layer("ast") + layer("declare")
    ast = re.compile(r"\b(\w+Syntax|SyntaxFile|SyntaxNodes|TokenList|Parser|Lexer)\b")
    readers = {(m.owner, m.name) for p in front for m in outline(p) if m.kind in ("method", "property", "indexer") and ast.search(m.text)}
    for _ in range(4):
        for p in front:
            for m in outline(p):
                if m.kind in ("method", "property", "indexer") and (m.owner, m.name) not in readers and callees(m) & readers:
                    readers.add((m.owner, m.name))
    implements = {}
    for p in front:
        for m in re.finditer(r"\bclass\s+(\w+)\s*:\s*([\w\s,<>]+?)\s*\{", code(p)):
            for base in re.split(r"\s*,\s*", m.group(2)):
                implements.setdefault(base.strip(), set()).add(m.group(1))
    for iface, classes in implements.items():
        for c in classes:
            for o, n in list(readers):
                if o == c:
                    readers.add((iface, n))
    return readers


def syntax_read_in(paths):
    """Members of paths that read syntax through a member of the front end (Compilation.Pos, Node, FileOf, DeclOf), or lex or parse again."""
    hits = []
    readers = syntax_readers()
    for p in paths:
        for m in outline(p):
            if m.kind != "type":
                for o, n in sorted(callees(m) & readers):
                    hits.append(f"{p}:{m.line}: {m.owner}.{m.name} reads syntax through {o}.{n}")
    return hits + find(paths, r"\bnew\s+(Lexer|Parser)\b|\b(Lexer|Parser)\.\w+\(")


def assemble_reads():
    """What assemble reads beyond the summaries of the bodies: a field of a bound body other than its summary, a symbol matched by its name, and a
    summary made from the tree when assemble asks for it (the bind gives it)."""
    hits = []
    fields = class_fields().get("BoundBody", {})
    for p in layer("assemble"):
        for i, line in enumerate(code(p).split("\n"), 1):
            for m in re.finditer(RECEIVER + r"([A-Za-z_]\w*)\b", line):
                if m.group(2) in fields and type_name(receiver_type(p, i, m.group(1))) == "BoundBody":
                    hits.append(f"{p}:{i}: reads BoundBody.{m.group(2)}: {line.strip()[:100]}")
    hits += find(layer("assemble"), r"\.Name\s*[!=]=\s*\"", strings=True)
    return hits + find([p for p in ALL_CS if p not in layer("binder")], r"\bBodySummary\.Of\(")


def find_near(paths, first, second, window=1):
    """file:line of each line of paths that matches first and is within window lines of one that matches second."""
    a, b = re.compile(first), re.compile(second)
    hits = []
    for p in paths:
        lines = code(p).split("\n")
        for i, line in enumerate(lines):
            if a.search(line) and any(b.search(l) for l in lines[max(0, i - window):i + window + 1]):
                hits.append(f"{p}:{i + 1}: {line.strip()[:110]}")
    return hits


def il_generator_decides():
    """The IL generator choosing reference or value equality, or the kind of a cast, from the types of what it compiles."""
    return find(compiler("IlGen.cs"), r"\b(IsReferenceEquality|IsDerivedFrom|IsReferenceType)\s*\(|\bBuiltinOp\.RefEq\b")


def folding_outside():
    """A literal computed from another literal after the binder, which Constants.Fold alone does."""
    return find(LOWERING + layer("il"), r"\bIlLiterals\.\w+\([^;]*\b(lit|literal|left|right|value)\w*\.(I|F|B|S)\b")


def value_semantics_after_pass():
    """Equality, conversion and folding decided after the value semantics pass: an emitter that chooses lifted equality from the type of an operand of ==,
    the IL generator choosing equality or a cast from types, and folding outside Constants.Fold."""
    return find_near(EMITTERS, r"\bIlBinOp\.(Eq|Ne)\b", r"Nullable", 1) + il_generator_decides() + folding_outside()


def synthesize_takes_more():
    """An overload of Synthesize that takes more than the expression: a type it is bound toward, or how it goes on, is the check direction's."""
    body = class_body(COMPILER + "/BindExpressions.cs", "ExprBinder")
    return [f"{COMPILER}/BindExpressions.cs: ExprBinder.Synthesize({params})" for params in re.findall(r"\bpublic\s+Operand\s+Synthesize\s*\(([^)]*)\)", body)
            if "," in params]


def desugar_order():
    """Desugar fixing order: a temporary of an operand of the construct (its input, an operand, a value it reads), and a predicate on the form of a node
    that decides whether to copy one."""
    hits = find(compiler("Desugar.cs"), r"\bTemp\(\s*(Expr\(|input\b|left\b|right\b|value\b|holder\b|subject\b|src\b)|\?\s*\w+\s*:\s*Temp\(")
    lines = code(COMPILER + "/Desugar.cs").split("\n")
    for m in members(compiler("Desugar.cs")):
        if m.kind == "method" and re.match(r"(private|public|internal)?\s*(static\s+)?bool\s", re.sub(r"^\s*(\[[^\]]*\]\s*)*", "", m.text)) \
                and re.search(r"\bis\s+(LocalPlace|ThisValue|ThisPlace|BoundConst|Bound\w+)\b", m.text):
            uses = [i for i, line in enumerate(lines) if re.search(r"(?<![\w.])" + m.name + r"\s*\(", line)
                    and any(re.search(r"\bTemp\(", l) for l in lines[i:i + 4])]
            if uses:
                hits.append(f"{m.path}:{m.line}: Desugar.{m.name} decides by the form of a node whether to copy it (as at line {uses[0] + 1})")
    return hits


# ---- the predicates ----
CONTAINER_SHAPES = r"\btypedef struct (Tcs|Tvm)(List|Queue|HashSet|Dict|DictEntry|DictNode)\b"
# A write to the state of a container (a field only a container has, or a field of a variable that names one; the GC moving the
# storage is not a change): only runtime/containers changes a container
_SET = r"\s*(\+\+|--|[-+*]?=(?!=))"
CONTAINER_WRITE = (r"(->|\.)(version|head|nbuckets|entry_size|value_size|movable)" + _SET
                   + r"|\b(l|list|q|queue|items|d|dict|set|copy|scratch|keys|values|range|out)(->|\.)(length|capacity|element_size|count|used)" + _SET
                   + r"|(\+\+|--)\s*\w+(->|\.)(length|version|head|count|used)\b")


def one_runtime():
    """One implementation of each container: its shape is declared only in runtime/containers, the tcs VM, runtime/core and the C that
    the C emitter writes change no field of a container, and the VM compiler makes a Queue and a HashSet of their own kinds and calls
    their own operations."""
    if not exists("src/tcs-runtime/containers"):
        return ["src/tcs-runtime/containers: no such directory"]
    runtime = files("src/tcs-runtime/containers", ".h") + files("src/tcs-runtime/containers", ".c")
    vm = files("src/tcs-vm", ".c") + files("src/tcs-vm", ".h")
    core = files("src/tcs-runtime/core", ".c") + files("src/tcs-runtime/core", ".h")
    others = [p for p in vm + core if p not in runtime]
    hits = find(others, CONTAINER_SHAPES)
    hits += [f"{p}: no container shape" for p in ["src/tcs-runtime/containers/tcs_containers.h"] if not find([p], CONTAINER_SHAPES)]
    hits += find(vm + core, CONTAINER_WRITE)
    hits += find(["src/tcs/CBackend/CEmitter.cs", "tools/lub-gen/TcsBinding.cs"], CONTAINER_WRITE, strings=True)
    hits += find(vm, r"\b(tvm_list_grow|tvm_list_insert0|tvm_list_remove_at|tvm_dict_find|tvm_dict_insert|tvm_dict_remove|dict_rebuild"
                     r"|set_add|set_contains|set_remove|queue_empty)\b")
    hits += find(["src/tcs/VmBackend/ModuleBuilder.cs"], r"IlTypeKind\.(Queue|HashSet):\s*return VType\.Of(List|Dict)\b")
    hits += find(["src/tcs/VmBackend/FunctionCompiler.cs"], r"new IlCall\(BuiltinOp\.(List|Dict)\w*")
    return hits


# The kinds of the bound tree that are a construct C# defines by other statements and expressions (Desugar.cs makes those of them)
CONSTRUCTS = r"Bound(While|DoWhile|Foreach|Break|Continue|Switch|SwitchSection|SwitchExpr|SwitchArm|Case|IsPattern|Coalesce|ConditionalAccess|With|Items|Entries|Record|ObjectInit|Interpolation|InterpHole|\w+Pattern)"


def core_constructs():
    """A construct kind that a tree of the stage Core may have, and a pass after desugar or an emitter that names one."""
    src = code(COMPILER + "/Bound.cs")
    kinds = re.findall(r"^public record (" + CONSTRUCTS + r")\(", src, re.M)
    hits = [] if kinds else ["no construct kind in Bound.cs"]
    for k in kinds:
        stages = re.search(r"\n// Stages: ([^\n]*)\npublic record " + k[0] + r"\(", read(COMPILER + "/Bound.cs"))
        if not stages or stages.group(1) != "to Closed":
            hits.append(f"{k[0]} is in a stage after Closed")
    after = [p for p in LOWERING if not p.endswith(("/Instantiate.cs", "/Desugar.cs"))] + EMITTERS
    return hits + find(after, r"\b" + CONSTRUCTS + r"\b")


# (id, what holds, enforced, check). The text quotes issue #1168 where it states the property.

PREDICATES = [
    # Neither by naming a type of the AST, nor through a member of the front end that reads syntax (Compilation.Pos, Node, FileOf, DeclOf), nor by lexing again
    ("ast-after-binder", "Binder より後ろの code が AST の型を参照しない", True,
     lambda: find(after_binder(), r"\b(\w+Syntax|SyntaxFile|SyntaxNodes|TokenList|Parser|Lexer)\b") + syntax_read_in(after_binder())),
    ("ast-syntax-only", "AST の node に binding の field が無い", True,
     lambda: binding_fields() + [f"no syntax record in {COMPILER}/Syntax.cs"] * (not records(compiler("Syntax.cs")))),
    ("no-specializer", "Specializer が Binder を呼ばない (Specializer は無い)", True,
     lambda: find(files(COMPILER, ".cs"), r"\bSpecializer\b")),
    # Every exit counts: a refusal, a diagnostic, a list of the forms a pass has none for (Broken), an exception
    ("lowering-total", "lowering は total: instantiate、pattern、order、copy、IL を作る段に、断る出口が無い", False,
     lambda: find(LOWERING, r"\bRefus|\bFail\b|Diagnostic|\bReport\(") + exits(LOWERING, [])),
    # Every Fail.Limit and Fail.Internal of an emitter is a limit of the output or an assert in EMITTER_EXITS, each with what makes it one.
    # ARefClassWithABaseClass_EmitsOnBothBackends: a --ref stub `namespace Host { public class Base { public int A; } public class Derived : Base { public int B; }
    # public static class Api { public static Derived Make() ...; public static int Use(Derived d) ... } }` and a program calling Api.Use(Api.Make()):
    # `tcs check` accepts it, and `tcs vm` and `tcs c` both emit it (or the binder refuses it with a row that stops both, and check fails too)
    ("emitters-total", "emitter に「IL にできない」を表す出口が無い (出力の上限と compiler の不具合の assert だけ)", False,
     lambda: find(EMITTERS, r"\bFail\.Report\b") + exits(EMITTERS, EMITTER_EXITS)
     + test_named("EveryAcceptedProgram_EmitsOnBothBackends", (r'"tcs-vm"', "emit the programs of tests/tcs-vm, which the VM and C differential tests run"),
                  (r'Path_\(\s*"samples"', "emit the lub samples (samples/)"))
     + test_named("ARefClassWithABaseClass_EmitsOnBothBackends", (r"\bclass\s+\w+\s*:\s*\w+", "declare a --ref class with a base class"))),
    ("il-no-names", "IL と export の項に、entity を指す name の文字列が無い", True,
     il_string_fields),
    # The test adds declarations the program does not name in front of it: the IL of each entity, the names of the VM functions, the C names, and the
    # C text of each function of the program (its locals, temporaries, labels, string literals and runtime type ids) stay as they were
    ("il-no-counters", "IL と image の name に、program の中の出現順で決まる連番が無い", True,
     lambda: test_named("AddingAnUnrelatedDeclaration_KeepsEveryOtherEntity", (r"CFunctions\(", "compare the C text of each function of the program"))),
    # The name an output gives a lifted function is its identity, made in Names: not a hash of its code (which is its version).
    # ALambda_KeepsItsNamesInTheIlTheVmAndC_WhenItsCodeChanges: compile `Func<int, int> f = x => x + 1;` in Main, then the same with `x => x + 2`:
    # the lifted function has the same name in the IL, the VM module and the C output both times
    ("lambda-identity", "lambda の identity は、外側の body の identity と、その body の中の番号", True,
     lambda: test_named("AFunctionValue_IsNumberedInTheBodyItIsWrittenIn")
     + find(EMITTERS, r"\bIlNodes\.Dump\(") + find(EMITTERS, r'"<lambda|"tcs_closure|"_of_"', strings=True)
     + test_named("ALambda_KeepsItsNamesInTheIlTheVmAndC_WhenItsCodeChanges", (r"x \+ 2", "change the code of the lambda"))),
    ("method-identity", "method の identity は owner、name、parameter の型で、overload の数に依らない", True,
     lambda: test_named("ACall_NamesItsMethodByItsSymbol_WhateverOverloadsThereAre", (r"\.Hash\b", "compare the identity of the method in the two programs"),
                        (r"CMethod\(", "compare the name the C output gives it"))),
    ("order-one-place", "evaluation order と fault の地点を決めるのは order の pass だけ (backend に順の判断が無い)", False,
     lambda: order_outside_order()
     # The C emitter writes a store, a read and a call as one C expression of its operands: no temporary holds an operand only to evaluate it before another
     + find_text(EMITTERS, r"\bC# order\b|\bevaluation order\b|\boperand acts\b|\b[Ee]valuate (the )?(receiver|index|key|value|arguments?)\b")
     + find(layer("c"), r'\bTemp\("(stored|slot|place|index_sequence|dict|key|sep|join_item|set|set_value|parse_text|arg|base_arg|host_arg|utf8_index|count)"\)', strings=True)
     # Each operation runs where the IL puts it, so a variable read before an operation that writes it gives its value from before, on both backends
     + test_named("AVariableReadBeforeAnOperationThatWritesIt_GivesItsValueFromBeforeTheOperation")),
    ("order-tables", "order は effect の表と手順の表で決め、構文の形を見る述語を持たない。出口の形 (operation は文の根だけ) を OrderCheck が確かめる", True,
     lambda: find(compiler("Order.cs"), r"\b(Acts|IsStable|TakesOperation|Faults|ReadsMembers|NeedsCheck|MayNeedCheck|WrittenInExpression)\b")
     + [f"{COMPILER}/{n}: no such file" for n in ["OrderTables.cs", "OrderCheck.cs"] if not exists(COMPILER + "/" + n)]
     + test_named("AnOperationThatIsNotTheWholeValueOfItsStatement_IsNotOfTheExitFormOfOrder")),
    ("no-lua-nodes", "Lua backend に由来する node (IlIife、IlTable、IlMultiAssign、IlRepeat) が無い", True,
     lambda: find(files(COMPILER, ".cs") + EMITTERS, r"\b(IlIife|IlTable|IlMultiAssign|IlRepeat)\b")),
    # The one bound is Assemble.DepthLimit: no other count or depth stops instantiation (the test pins the limit and where the error is)
    ("instantiate-depth", "instantiate が止まることは type argument の入れ子の深さの上限で保証し、超えたらその参照の位置の error にする", True,
     lambda: ([] if find(layer("assemble"), r"\bconst\s+int\s+DepthLimit\s*=") else [f"{COMPILER}/Assemble.cs: no DepthLimit"])
     + find(layer("assemble") + LOWERING, r"\b(Max|Limit)\w*\s*=\s*\d|[<>]=?\s*\d{3,}\b|\btoo many instan")
     + test_named("InstantiationNestedBeyondTheLimit_IsAnErrorAtTheReference", (r"Assemble\.DepthLimit", "pin the limit"), (r"\(\d+,\d+\): error", "say where the error is"))),
    ("tuple-is-library", "tuple は library の generic な struct の instantiation で、lowering は tuple を知らない", False,
     lambda: find(LOWERING, r"\bBoundTuple\b")),
    ("no-check-pass", "unsupported は表に無いことで止まり、別の check の pass を持たない", False,
     lambda: [p + " exists" for p in compiler("Compliance.cs", "SubsetChecks.cs") if exists(p)]
     + find(files(COMPILER, ".cs"), r"\bChecks\.Program\(|\bDeferred\b|_deferred\b") + check_passes()),
    ("binder-no-syntax", "binder は syntax の node を作らない", True,
     lambda: find([p for p in files(COMPILER, ".cs") if p not in layer("ast")], r"\bnew\s+\w+Syntax\s*\(")),
    ("overload-unique", "overload resolution は unique に決まるときだけ選び、決まらなければ止める", True,
     lambda: test_named("OverloadResolutionChoosesNothingWhenNoCandidateIsBest", (r'"Both\(n, n\)"', "call with each candidate better for one argument"),
                        (r'"Either\(null\)"', "call with null for two reference types"), (r'"Gen\(n, n\)"', "call two generic methods that infer alike"))),
    ("no-diff", "compiler は差分を求める処理を持たない (reload の可否と static の評価し直しは VM が決める)", False,
     lambda: [p + " exists" for p in ["src/tcs/VmBackend/ReloadRules.cs", "src/tcs/VmBackend/ReloadPlan.cs"] if exists(p)]
     + find(EMITTERS + files("src/tcs/Api", ".cs"), r"\b(EmitReload|OldSources)\b")),
    # A layer's key is what the layer reads. CompilingAfterEdits_GivesWhatAFreshCompileGives compares the diagnostics, the bound bodies, the IL, the VM module and
    # the C of one session with those of a new one, after edits that include a #define that makes a branch of #if read. APreprocessorEdit_GivesWhatAFreshCompileGives
    # edits #define, #undef and #elif in a body and in a parameter list, ANullableEdit_GivesWhatAFreshCompileGives edits #nullable, and
    # ATriviaEdit_BindsNoSiteAndDeclaresNothing edits only trivia (in bodies, signatures, constants, an inactive #if) and finds nothing bound or declared again.
    # EditingOneBody_LowersOnlyThatBody edits one body of tcs (of the same length, then one that moves the bodies after it, then a blank line, then a signature):
    # it lowers that body only, and the IL of every other function is the object the compile before gave; the signature lowers every one
    ("memo-layers", "各 layer は入力の hash で結果を memo 化し、続けて compile した結果は初めから compile した結果と同じ", False,
     lambda: test_named("CompilingAfterEdits_GivesWhatAFreshCompileGives", (r"#define", "edit a #define"), (r"CEmitter", "compare the C output"))
     + test_named("EditingOneBody_BindsOnlyThatBody")
     + test_named("APreprocessorEdit_GivesWhatAFreshCompileGives", (r"#undef", "edit #undef"), (r"#elif", "edit #elif"))
     + test_named("ANullableEdit_GivesWhatAFreshCompileGives") + test_named("ATriviaEdit_BindsNoSiteAndDeclaresNothing", (r"Redeclared", "find nothing declared again"))
     + test_named("EditingOneBody_LowersOnlyThatBody") + test_named("EditingOneBody_EmitsOnlyThatFunction")),
    ("versions", "entity の版は、中身と、参照する entity の版の hash で、compile の履歴に依らない", False,
     lambda: test_named("Versions_DoNotDependOnCompileHistory")),
    ("vm-keeps-versions", "VM は image 全体を受け取り、版が同じ entity を残す", False,
     lambda: test_named("Reload_KeepsTheFunctionsWhoseVersionIsTheSame")),
    ("one-migration-rule", "reload と state の復元は、static も含めて 1 つの移行の規則を使う", False,
     lambda: test_named("ReloadAndStateLoad_KeepTheSameStatics")),
    ("one-runtime", "tcs VM と C の出力が同じ runtime の容器を使う", True,
     one_runtime),
    ("c-bodies-in-vm", "C emitter が出した body を (identity, 版) で登録し、VM から呼ぶ", False,
     lambda: test_named("Vm_CallsTheCompiledBody_OfTheSameIdentityAndVersion")),

    # layers
    ("layers", "compiler は layer の列で、どの file も 1 つの layer に属する", True,
     unplaced),
    ("layer-shared", "source、診断、text の型は、どの layer の型も名指さない", True,
     lambda: names_outside("shared")),
    ("layer-ast", "AST は syntax だけを持ち、上の layer の型を名指さない", True,
     lambda: names_outside("ast")),
    ("layer-symbols", "symbol table は syntax を node でなく位置で指し、上の layer の型を名指さない", True,
     lambda: names_outside("symbols")),
    ("layer-program", "宣言した program (file と syntax、symbol table、診断、書いた型の名前の解決) は AST と symbol table だけを名指す", True,
     lambda: names_outside("program")),
    ("layer-declare", "Declare は AST、symbol table、宣言した program だけを名指す (body を bind する layer を名指さない)", True,
     lambda: names_outside("declare")),
    ("layer-constants", "定数の表は symbol table だけを名指す (body を bind する layer を名指さない)", True,
     lambda: names_outside("constants")),
    ("layer-bound", "bound tree は symbol を object で指し、上の layer (IL など) の型を名指さない", True,
     lambda: names_outside("bound")),
    ("layer-binder", "binder は AST、symbol table、宣言した program、bound tree だけを名指す (Declare、flow、lowering、IL、session を名指さない)", True,
     lambda: names_outside("binder")),
    ("layer-flow", "flow analysis は bound tree と symbol table だけを名指す", True,
     lambda: names_outside("flow")),
    ("flow-pure", "flow analysis は 1 つの bound body の関数: body を受け取り、診断 (body の先頭からの位置) と body の終わりの事実を値で返す。"
     "syntax、binder の状態、static な状態を読まず、木と symbol を書かない", True,
     flow_is_a_function),
    # And of the bound tree it reads the summaries of the bodies only, which the bind gives
    ("layer-assemble", "assemble は symbol table、bound tree、binder の表だけを名指す", False,
     lambda: names_outside("assemble") + assemble_reads()),
    ("layer-lowering", "lowering は symbol table、bound tree、binder の表、assemble、IL だけを名指し、AST を読まない", True,
     lambda: names_outside("lowering")),
    ("layer-il", "IL は symbol を持たず、他の layer の型を名指さない", False,
     lambda: names_outside("il")),
    ("layer-image", "image は IL、symbol table、assemble の結果だけを名指す (lowering を動かさない)", False,
     lambda: names_outside("image")),
    ("layer-vm", "VM emitter は image と IL だけを名指す", False,
     lambda: names_outside("vm")),
    ("layer-c", "C emitter は image と IL だけを名指す", False,
     lambda: names_outside("c")),

    # AST and symbol table
    ("ast-immutable", "AST は syntax の record で、parse の後に書き換わらない", True,
     lambda: mutable_fields(layer("ast")) + [f"{COMPILER}/Syntax.cs: no syntax record"] * (not records(compiler("Syntax.cs")))),
    ("parse-pure", "parse は text だけの関数: file の役割を読まず、入力の source は書き換わらない", True,
     lambda: find(layer("ast"), r"\b(IsRef|IsLibrary)\b")
     + [f"SourceFile.{n} is not readonly" for n in FIELD.findall(class_body(COMPILER + "/Text.cs", "SourceFile"))]),
    ("parser-reads-all", "parser は読める形を全部 node にし、誤った text だけを報告する。subset の外の形は node を読む layer の表 (宣言の表、binder の表、型の名前の解決) が断り、"
     "lexer は自分の表 (preprocessor の directive、literal の値の範囲) だけを断る", True,
     lambda: find(compiler("Parser.cs", "Syntax.cs", "SyntaxNodes.cs"), r"\bRefus")
     + find(compiler("Lexer.cs"), r'\bRefusal\.(?!Syntax\b)\w+\(|\bnew\s+Refusal\b')
     + find(compiler("Lexer.cs"), r'\bRefusal\.Syntax\("(?!preprocessor directive|NonAsciiCharLiteral|LoneSurrogateLiteral)', strings=True)
     + test_named("TheParser_ReadsEveryFormTheTablesRefuse_AndReportsNothing")),
    ("syntax-hash", "AST は token の hash を持ち、空白と comment を足しても hash は変わらない", True,
     lambda: test_named("TriviaEdit_KeepsEverySyntaxHash") + test_named("TokenEdit_ChangesOnlyTheHashItIsIn")),
    ("declare-signatures", "symbol table は signature と layout を持ち、body を読まずに作る", True,
     lambda: find(compiler("Session.cs"), r"\bQualifiedPrefixes\b")
     + test_named("EditingOneBody_KeepsTheSymbolTable")),
    # EveryObjectOfTheSymbolTable_IsAsDeclaredAfterBindFlowAssembleAndExport: declare a program with a generic class and method, an interface, a record,
    # a struct, an enum, a tuple, a lambda and a library; dump by reflection every instance field, public and private, of every object the symbol table
    # reaches (its types, every TypeSym, Symbol, TypeDeclSym, ParamSym, TypeScope and EntityId, into lists and dictionaries), each object named by
    # reference; bind every body, run flow on them, assemble and export; the dump is the same. The interner of types is the session's (types-interned),
    # which interns the types of bodies as they are bound: the dump names it and does not read it
    ("symbols-frozen", "symbol table は Declare の後に書かれない (flow、lowering、IL、image は symbol を書かない)", True,
     lambda: outputs_held() + symbols_written_after_declare()
     + test_named("EveryObjectOfTheSymbolTable_IsAsDeclaredAfterBindFlowAssembleAndExport", (r"BindingFlags\.NonPublic", "dump the private fields"),
                  (r"\bFlow\.Analyze\(", "run flow analysis"), (r"\bAssemble\.Program\(", "assemble"), (r"\.Export\(\)", "export"))),
    ("constants-layer", "定数は symbol table の外の層にあり、symbol は定数の値を持たない。定数の表を作るのは binder の constants の pass だけで、表は書く method を持たない", True,
     lambda: find(layer("symbols"), r"\bpublic\s+(readonly\s+)?ConstValue\??\s+\w+\s*[;=]|\bConstState\b")
     + one_builder("ConstTable", "ConstantsPass") + find(layer("constants"), r"\bpublic\s+void\b")),
    ("constants-from-signatures", "定数 (const、enum の member、parameter の default) は signature の token だけから、どの body も bind する前に作る: body を直しても、定数の値と定数の層の診断は変わらない。"
     "引数を省いた呼び出しは default を bind し直さず、表の値を読む", True,
     lambda: test_named("EditingOneBody_KeepsEveryConstantAndItsDiagnostics")
     + find(layer("binder") + layer("declare"), r"\bDefaultOf\(|\bFixed\b")),
    # And no code after the binder makes a key of an entity of its own (from the order of its declaration)
    ("one-identity", "identity は declaration から 1 つの関数が決める (EntityId を作るのは Identity だけ)", False,
     lambda: one_builder("EntityId", "Identity") + find([p for name in ["assemble", "lowering", "il", "image", "vm", "c"] for p in layer(name)],
                                                        r'\.Order\s*\+\s*"', strings=True)),
    # CompilingTwiceInOneSession_GivesTheSameTypeObjects: compile one program twice with one Session; int, List<int>, a declared class, a closed
    # generic Box<int> and a tuple (int, string) are the same TypeSym objects (by reference) in the second compile as in the first
    ("types-interned", "型は session の中で intern し、compile の中では参照の同一性で比べる", True,
     lambda: interner_only(r"\bnew\s+TypeSym\s*\(|\bTypeSym\.Same\(|\bSameType\(") + interner_per_session()
     + test_named("InternedTypes_AreEqualExactlyWhenTheirIdsAre")
     + test_named("CompilingTwiceInOneSession_GivesTheSameTypeObjects", (r"\.Compile\(\)[\s\S]*\.Compile\(\)", "compile twice"),
                  (r"Assert\.Same\(|ReferenceEquals\(", "compare the types by reference"))),

    # binder and diagnostics
    ("binder-per-body", "binder は body ごとの関数: 1 つの site の bind は symbol table、宣言した program、定数だけを読み、状態をその bind で作り、"
     "結果 (body、診断、host と library の使用、断ったもの) のほかに書かない。body は順に依らず、何度 bind しても、1 つだけ bind しても同じ結果になる", True,
     binder_per_body),
    ("binder-no-flow", "binder は flow を呼ばない (lambda の戻り値の型は Reach で決め、session が bind の結果に flow を呼ぶ)", True,
     lambda: find(layer("binder"), r"\bFlow\.\w+\(|\bFlowResult\b")
     + ([] if find(compiler("Session.cs"), r"\bFlow\.Analyze\(") else [f"{COMPILER}/Session.cs: no Flow.Analyze of the bound bodies"])),
    # Synthesize takes the expression alone: a type it is bound toward, or whether a conditional access goes on, is not a direction of its own
    ("expression-entrances", "式は、型を synthesize する向き (Synthesize) と、期待型に対して check する向き (Check) の 2 つで bind する。"
     "Check は Synthesize と暗黙の変換で、ほかの変換をする所 (cast、演算子、pattern) は行く先の型へ Synthesize する", False,
     lambda: expression_entrances() + synthesize_takes_more()),
    # Folding included: no pass after the binder computes a literal from another. A conversion is one row that the binder and assemble both read.
    # AValueBoxedThroughATypeParameter_IsRefusedWhereItIsBoxedOrPrintsAsDotnet: `static object Box<T>(T x) => x;` called with 'c', with an enum member E.B
    # and with a struct value: `tcs check` refuses it where it boxes, or the VM and C print what .NET prints (c, B, the struct), never 99 or an internal error
    ("one-entrance", "conversion、lvalue、constant folding は、それぞれ 1 つの入口を持つ", False,
     lambda: find([p for p in layer("binder") if not p.endswith("/Conversions.cs")], r"\bnew\s+BoundConversion\s*\(")
     + find(files(COMPILER, ".cs"), r"\bConstants\.Fold\w+\(") + lvalue_entrances() + folding_outside()
     + test_named("AValueBoxedThroughATypeParameter_IsRefusedWhereItIsBoxedOrPrintsAsDotnet", (r"Box<T>", "box through a type parameter"))),
    ("places-one-entrance", "binder は bound tree の place (変数を表す node) を代入の先の入口 (Lvalues) でだけ作る", True,
     lambda: find([p for p in layer("binder") if not p.endswith("/Lvalues.cs")],
                  r"\bnew\s+(LocalPlace|ThisPlace|ThisValue|FieldPlace|StructFieldPlace|StaticPlace|PropertyPlace|ElementPlace|IndexerPlace|DiscardPlace|PlaceArg)\s*\(")),
    ("variables-by-kind", "struct が変数にあるか値かは binder の判断 (Lvalues) が決めて木に書き (PlaceArg、StructFieldPlace)、lowering、IL (IlByRef)、emitter は kind を読む", True,
     variables_judged),
    # In assemble and lowering: no match by name or text, and no call of a member that looks a member up by its name.
    # AnInterfaceGenericMethod_IsImplementedByAMethodWithOtherNamesForItsTypeParameters: `interface I { string M<T>(T x); }`, `struct S : I` and
    # `class C : I` each with `public string M<U>(U x)`, called through `static string Via<X>(X v) where X : I => v.M<int>(1)` with an S and a C and
    # through I with a C: no CS0535, and the VM and C print what .NET prints
    ("instantiate-no-lookup", "instantiate は symbol table と conversion の表を引くが、name の lookup と overload resolution はしない", False,
     lambda: lookups(layer("assemble") + LOWERING)
     + test_named("AnInterfaceGenericMethod_IsImplementedByAMethodWithOtherNamesForItsTypeParameters", (r"M<U>", "implement M<T> with M<U>"))),
    ("relative-positions", "AST より後ろは位置を宣言か body の先頭からの相対で持ち、診断は位置の基準と一緒に持つ", True,
     lambda: find(layer("bound") + layer("flow") + layer("lowering") + layer("il"), r"\b(IlPos|SourceFile)\b")
     + syntax_read_in([p for name in ["bound", "flow", "assemble", "lowering", "il", "image"] for p in layer(name)])
     + test_named("ADiagnosticOfAReusedBody_IsAtTheCurrentPositionOfItsCode")),
    # Refusal is shared: the lexer and the parser (which name only the shared layer) refuse forms too
    # One table of rows (where Refusal is declared), each with its reason and the outputs it stops; a site names a row. A form the binder cannot type is
    # refused by a row, not reported as an error of C# that C# does not give.
    # AFormTheBinderCannotType_IsRefusedByARow_NotByAnErrorCSharpDoesNotGive, each compiled alone, none of which .NET rejects:
    # `static T Id<T>(T x) => x;` with `Func<int, int> f = Id;` (no CS0123), `static int Use(Func<int, int> f, int y) => f(y);` with `Use(Id, 1)` (no CS1503),
    # and `static string All<T>(IEnumerable<T> xs)` called with a `List<V2>` of a struct V2 (no CS1503): each compiles, or is refused with TCS1001/TCS1002
    ("refusal-rows", "表の断る行は理由と止める出力 (VM、C、両方) を持ち、C の出力だけが持てない形は tcs vm を止めない", False,
     lambda: refusals_outside_rows()
     + test_named("AFormTheBinderCannotType_IsRefusedByARow_NotByAnErrorCSharpDoesNotGive", (r"Func<int,\s*int>\s+\w+\s*=\s*Id\b", "convert a generic method group"),
                  (r"Use\(Id,", "pass a generic method group as an argument"), (r"IEnumerable<T>", "pass a List<V2> to an IEnumerable<T>"))
     + record_has(layer("shared"), "Refusal", ["Reason", "Blocks"]) + record_has(layer("shared"), "Diagnostic", ["Blocks"])
     + find(ALL_CS, r"\bVmAccepted\b") + find(ALL_CS, r"(Error|Diagnostic)\(\s*\"TCS100[12]\"", strings=True)
     + test_named("TcsCheck_ReportsEveryRefusal_AndVmFailsOnlyOnTheOnesThatBlockIt")),
    ("diagnostics-sorted", "診断は code と位置を持ち、(file、位置、code、message) の順に並び、重複は session が 1 度だけ除く", False,
     lambda: find(ALL_CS, r"\bDiagnostic\.Plain\(|\b(_tupleArityReported|_keyReported|DoubleReportedOnLineOf|Reported)\b")
     + test_named("Diagnostics_AreSortedByFileStartCodeAndMessage_AndDeduplicated")),
    # Nothing decides from what was reported, and nothing holds a refusal back to decide it later.
    # ARefusal_IsReportedWhetherACSharpErrorIsInItsStatementOrInTheNext: `foreach (var (k, v) in d) { int q = missing; n += k; }` and
    # `foreach (var (k, v) in d) { n += k; } int q = missing;` over a Dictionary<int, int> d: both report the refusal (TCS1001) at the foreach and CS0103.
    # AFlowDiagnostic_IsReportedWhateverElseItsBodyHas: flow runs over a body that has an error or a refusal, as Roslyn's does. `int u; if (c) u = 1;` then
    # `Func<int, int> f = v => v + missing;` or `int k = (int)5L;`, then `return u;`: CS0165 for u beside the other diagnostic. `int u; TryGet(out u, missing); return u;`:
    # no CS0165, since the call that failed still writes u. It needs a node for what failed that keeps the operands it bound, and a node for a refused statement,
    # which flow reads as what they write and where they go. A body with either has no tree, and flow does not run on it
    ("no-cascade-suppression", "TCS の診断を CS の error で隠さず、cascade の抑止を持たない (先の error だけが原因の診断は生まれない)", False,
     lambda: diagnostics_read() + deferred_refusals()
     + test_named("ADiagnosticOnlyAnEarlierErrorCaused_DoesNotExist")
     + test_named("ARefusal_IsReportedWhetherACSharpErrorIsInItsStatementOrInTheNext", (r"CS0103", "put CS0103 inside the refused statement and after it"),
                  (r"TCS1001", "expect the refusal"))
     + test_named("AFlowDiagnostic_IsReportedWhateverElseItsBodyHas", (r"CS0165", "expect CS0165 beside the other error"), (r"out u", "write u by a call that fails"))),
    ("no-reasonless-rows", "理由の無くなった制約 (abstract class、record class の member、generic の static、new の無い配列の初期化子、"
     "generic class と List<T> への cast と型の検査、interface 制約の struct、TCS1003 など) が無い", True,
     lambda: find(files(COMPILER, ".cs"), r"AbstractClass|GenericStaticField|ArrayInitializerExpression|IsRecordClassMember|CheckGenericTypeTest"
                  r"|StructInterfaceConstraint|IsCollidingOverload|GenericArityOverload|Utf8Bytes in string conversion|\"TCS1003\"", strings=True)),
    ("no-reserved-names", "名前の text が衝突しないので、予約名の制約 (List や Math などの型名、new、ctor、self、__ で始まる名前、"
     "_ を含む型名、ASCII でない識別子) が無い", True,
     lambda: find(files(COMPILER, ".cs"), r"NonAsciiIdentifier|DoubleUnderscoreIdentifier|Underscore(Namespace|Type)Name|ReservedIdentifier"
                  r"|RuntimeGlobal|ReservedClassKey", strings=True)),

    # lowering and IL
    # Every exit counts: an internal error the export adds is a stage verifier's (IMAGE_EXITS) or a form a pass did not have
    ("image-total", "IL を image にする段に、断る出口が無い (診断は binder までと assemble が出す)", False,
     lambda: find(layer("image"), r"\bnew\s+(Refusal|Diagnostic)\s*\(|\bDiagnostics\.Add\(|\.Error\(") + exits(layer("image"), IMAGE_EXITS)),
    ("stage-verifiers", "lowering の各 pass は node の kind を減らし、出口で形を verify する", True,
     lambda: test_named("EveryCorpusBody_PassesEveryStageVerifier")),
    # LoweringAnEqualInput_GivesAnEqualIlFunction: tcs itself in two sessions, the second with an unrelated declaration where a file's declarations start (another symbol
    # table, every body lowered again, the bodies of that file moved): every function whose body has the same bound tree hash in both has the same IL, text and
    # positions, and so do the functions lifted out of it. The session keeps a lowered unit by its bound body object, which the bind gives again only for the same tokens
    ("lowering-is-a-function", "lowering は bound body の関数である: 等しい bound tree からは等しい IL ができ、session は同じ bound body の IL を使い回す (IL の hash は作らない)", True,
     lambda: test_named("LoweringAnEqualInput_GivesAnEqualIlFunction")),
    # IlAs is not the construct: it is the one test of a type that gives the object as that type (the tcs VM types every register, so it narrows only by a test)
    ("desugared", "分岐、loop、foreach、with の desugar は lowering の pass にあり、IL はそれらの node を持たない", True,
     lambda: il_kinds(r"Il(While|Do|NumericFor|Foreach\w*|With|Switch\w*|Break|Continue|ArrayOf|NewRecord)")),
    # APatternOnALocal_ReadsTheLocalWhereCSharpDoes (differential against .NET on the VM and C): `C x` whose getter P runs a lambda that assigns x a new C
    # with Q = 7: `x is { P: 1 } y ? y.Q : -1` prints 7, `x switch { { P: 1, Q: 2 } => "arm1", _ => "arm2" }` gives arm2, as .NET does
    ("desugar-no-order", "desugar は構文の状態の local を作るが、操作の値を一時変数に置いて順を決めず、local を写すかを syntax の形で決めない", False,
     lambda: desugar_order()
     + test_named("APatternOnALocal_ReadsTheLocalWhereCSharpDoes", (r"x switch", "switch on the local"), (r"is \{ P: 1 \} y", "test the local with a designation"))),
    ("core-constructs", "C# がほかの文と式で定義する構文 (loop、foreach、switch、pattern、??、?.、with、初期化子、配列の literal、文字列の補間) は desugar の後に残らない: "
     "stage Core の検査がそれらを断り、order、copy、IL を作る段、emitter はそれらを読まない", True,
     core_constructs),
    ("il-ops-at-roots", "IL の操作 (call、allocation、store、check) は文の根にしか置けず、fault しうる場所としない場所の区別を IL の型で表す", False,
     il_ops_are_roots),
    ("builtins-by-number", "組み込みの操作は 1 つの表にあり、IL は表の操作を指し、VM と C は番号で結ぶ", True,
     lambda: find(layer("il"), r"\brecord\s+IlCall\s*\(\s*string\b") + find(EMITTERS, r"\bnew\s+LibCall\s*\(\s*\"", strings=True)
     + find(["src/tcs-vm/tcsvm_load.c"], r"tvm_intrinsics\[\w+\]\.name") + find(ALL_CS, r"\bIlBuiltins\b|\b(Intrinsic|IntrinsicNames|IntrinsicPrefixes)\(")),
    # An IL expression reaches no statement through the records it holds: a closure names its lifted function, which is a body of its own,
    # and the name an emitter gives that function is made in Names
    ("closure-conversion", "closure conversion は lowering の pass で、IL の lambda は持ち上げた関数を指し、emitter は capture の cell を作らない", True,
     lambda: il_reaching(r"\b(IlBlock|IlStat|IlStmt)\b") + find(EMITTERS, r'"<lambda|"tcs_closure|"_of_"', strings=True)
     + find(files(COMPILER, ".cs") + EMITTERS, r"\b(IlCaptures|NewCell|CellReg|BoxCapturedParameters|_captured\w*)\b")
     + ([] if find(LOWERING, r"\bclass\s+ClosureConversion\b") else ["no ClosureConversion pass in the lowering"])
     + ([] if re.search(r"\n// Stages: to Explicit\npublic record BoundLambda\(", read(COMPILER + "/Bound.cs")) else ["BoundLambda is in the stage Lifted"])
     + test_named("ACapturedLocal_IsACellThatTheFunctionValueCaptures")),
    # Nor decides them from types: reference or value equality, and the kind of a cast, come from the pass
    ("value-semantics-pass", "value semantics の pass が accessor、要素の読み書き、変換、等価、copy を明示し、IL を作る段はそれらを決めない (place の property と要素、変換、等価の node を読まない)", False,
     lambda: find(compiler("IlGen.cs"), r"\b(PropertyPlace|IndexerPlace|BoundConversion|BoundConversionKind|RecordEq|RecordNe|ValueEq|ValueNe)\b")
     + il_generator_decides()),
    ("value-semantics", "value semantics の pass が等価と copy を明示し、emitter は型から等価を選ばず、local の値の持ち方を初期値から選ばない (KeyValuePair は C でも key と value の struct)。"
     "要素を比べる操作は表の行 (比べ方の引数) で決まり、部分を持つ値は部分ごとに比べ、IL の検査がそれらの `==` と比べ方の方法を断る", False,
     lambda: find(EMITTERS, r"\b\w*(StructFind|EqualExpr|ValueEq|RecordEqualityType)\s*\(|\bOp\.EQ_REC\b|\b(CStructEq|CRecordEq)\b")
     + value_semantics_after_pass()
     + find(layer("c") + layer("vm"), r"\.Elem!?\.IsAggregate\)\s*return\s+(StructFind|Find|new LibCall)")
     + find(EMITTERS, r"\.Init\s+(is|as)\b|switch\s*\(\s*\w+\.Init\s*\)")
     + find(layer("c"), r"\bCTypeKind\.Kvp\b")
     + find(compiler("ValueSemantics.cs", "BindCalls.cs"), r"BuiltinOp\.(ListContains|ListIndexOf|ListRemove|QueueContains)\b|\"List\.(Contains|IndexOf|Remove)\"", strings=True)
     + test_named("Elements_CompareAsEqualityComparerDefault")
     + test_named("Pairs_CompareAsEqualityComparerDefault")
     + test_named("MembersOfAPair_CompareAsEqualityComparerDefault")
     + test_named("EqualityOfValuesOfPartsIsNotAnOperator")
     + test_named("WayOfComparingTakesElementsOfOnePart")
     + test_named("AValueOfAStructAtACopyPoint_IsAValueOfItsOwn")
     + test_named("APairReadFromTheSlotOfADictionary_IsAValueOfItsOwn")
     + test_named("Pairs_KeepTheEntryTheyWereReadFrom")),
    ("bound-no-syntax-kinds", "bound tree は parenthesized expression、identifier、member access という syntax の kind を持たない", True,
     bound_syntax_kinds),
    ("no-il-inlining", "IL の上の inlining は持たない", True,
     lambda: find(LOWERING + layer("il") + layer("image") + EMITTERS, r"\bInlin\w*")),

    # image, memo, reload, runtime
    ("image-content", "image は identity ごとの IL の body で、identity は一意、import は body が参照する entity と一致して解決でき、版は計算し直しても同じ", False,
     lambda: test_named("ImportsAreExactlyTheEntitiesTheBodyReferences") + test_named("Image_IdsAreUniqueImportsResolveAndVersionsRecompute")),
    ("one-body-one-version", "関数の本体を 1 つ直して変わる版は、その関数の 1 つだけ", False,
     lambda: test_named("EditingOneBody_ChangesOnlyItsOwnVersion")),
    ("hash128", "版は TinyC# で書いた 1 つの 128 bit の hash (.NET、C、VM で同じ値) で作り、text の hash を使わない", False,
     lambda: find(files(COMPILER, ".cs") + layer("vm"), r"\b(Sha256Hex8|InitializerHash|NormalizedText|LayoutHash|HashText)\b")
     + test_named("Hash128_GivesTheSameValuesOnDotnetCAndTheVm")),
    ("code-without-table-index", "VM の code は表の番号を持たない: 無関係な宣言を足しても関数の code は変わらない", True,
     lambda: test_named("FunctionCode_IsUnchanged_WhenAnUnrelatedDeclarationIsAdded")),
    ("no-previous-build", "compiler は前の build を持たない", False,
     lambda: find(files("src/tcs/Api", ".cs") + files("src/tcs/Cli", ".cs") + compiler("Session.cs"),
                  r"\bprivate\s+(readonly\s+)?(ExportResult|VmDescription)\??\s+_")),
    ("vm-links-by-id", "VM の table、reload、state の移行は name でなく identity で結ぶ", False,
     lambda: find(["src/tcs-vm/tcsvm_reload.c", "src/tcs-vm/tcsvm_state.c"] + MIGRATE, r"\b(strcmp|strstr|strrchr|tvm_find|name_hash)\(")
     + find(VM_C + MIGRATE + layer("vm"), r"<(init|reload-static|static|lambda)\b|\.OnReload\(\)", strings=True)),
    ("vm-takes-images", "VM には毎回 image の全体を渡す (host と VM に batch、plan、restart の frame が無い)", False,
     lambda: find(HOSTS + VM_C + files("src/tcs/Api", ".cs") + files("src/tcs/Cli", ".cs"),
                  r"vm_batch|restart_required|\.batch\b|tvm_apply_batch|\bPlan\b|\"batch\"", strings=True)),
    ("reload-continues", "利用者が結果を理解できる reload は止めずに続け、何が起きたかを note に出す。作り直すのは VM が続けようの無いときだけ", False,
     lambda: test_named("Reload_ContinuesWithANote_AndRestartsOnlyWhenItCannotContinue")),
    # A C symbol prefix of Names is written only there, and no code joins names into one outside it
    ("one-naming-module", "名前の text (C# の表示、host の名前、C の識別子) は identity から作る単射の関数で、1 つの module にある", False,
     lambda: find(files("tools/lub-gen", ".cs"), r"\"[^\"]*\b(Tcs_|tcs_m_|tcs_entry_|tcs_new_)|\"[^\"]*\bf_\"|__string", strings=True) + names_made_outside_names()
     + test_named("CSymbols_DecodeToTheirIdentity") + test_named("CollidingHostNames_AreRefusedAtTheDeclaration")),
]


def main(argv):
    check = "--check" in argv
    failed = []
    met = 0
    for pid, text, enforced, run in PREDICATES:
        broken = list(dict.fromkeys(run()))
        mark = "VERIFIED" if not broken else "NOT VERIFIED"
        if not broken:
            met += 1
        print(f"{mark:13} {'enforced ' if enforced else '         '}{pid}: {text}")
        for b in broken[:5]:
            print(f"              {b}")
        if len(broken) > 5:
            print(f"              ... {len(broken) - 5} more")
        if enforced and broken:
            failed.append(f"{pid} is enforced and broken")
        if not enforced and not broken:
            failed.append(f"{pid} holds: mark it enforced in src/tcs/shape.py")
    print(f"{met} of {len(PREDICATES)} hold")
    if check and failed:
        for f in failed:
            print("shape: " + f, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
