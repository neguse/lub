"""The shape the compiler is meant to have (docs/tcs/self-hosting-design.md), as predicates on its source.

Each predicate reads the source and returns what breaks it. A predicate is static (it reads code) or a test
(it names the test that shows the property; CI runs the test). A predicate is enforced once the code meets it:
then a violation fails --check. A predicate the code meets but that is not marked enforced also fails --check,
so a change that meets one has to say so here.

    python3 -I src/tcs/shape.py          what holds and what does not
    python3 -I src/tcs/shape.py --check  fails on a broken enforced predicate, or on a met one not marked enforced
"""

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


STRING = r'@"(?:[^"]|"")*"|\$?"(?:[^"\\\n]|\\.)*"|\'(?:[^\'\\\n]|\\.)\''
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
        return t if strings else '""'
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


@functools.lru_cache(None)
def test_methods():
    out = set()
    for directory, _, names in os.walk(os.path.join(ROOT, "tests")):
        parts = os.path.relpath(directory, ROOT).split(os.sep)
        if "obj" not in parts and "bin" not in parts:
            for n in names:
                if n.endswith(".cs"):
                    out |= set(re.findall(r"\bvoid\s+(\w+)\s*\(", read(os.path.join(directory, n))))
    return out


def test_named(name):
    """The test name, if a test method of that name exists under tests/."""
    return [] if name in test_methods() else [f"no test named {name}"]


# ---- the layers ----

def compiler(*names):
    return [COMPILER + "/" + n for n in names]


# source → AST → symbol table → constants → bound tree → (flow analysis) → lowering → IL → image → VM emitter / C emitter.
# Each layer: its files, and the layers whose types it may name. The session drives the layers and may name every one.
LAYERS = {
    "shared": (compiler("Text.cs", "Strings.cs", "Hash.cs", "BuiltinTable.cs", "Modifiers.cs"), []),
    "ast": (compiler("Lexer.cs", "Parser.cs", "Syntax.cs", "SyntaxNodes.cs"), ["shared"]),
    "symbols": (compiler("Types.cs", "TypeFacts.cs", "Identity.cs", "Names.cs", "Signatures.cs", "Subset.cs", "BclCatalog.cs", "Builtins.cs"), ["shared"]),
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
    "lowering": (compiler("Instantiate.cs", "Desugar.cs", "Order.cs", "OrderTables.cs", "OrderCheck.cs", "ValueSemantics.cs", "CopyCheck.cs", "Equality.cs", "IlGen.cs", "ClosureConversion.cs"),
                 ["shared", "symbols", "bound", "binder", "assemble", "il"]),
    "il": (compiler("Il.cs", "IlNodes.cs", "IlType.cs", "IlTyped.cs", "IlTyping.cs", "IlTypeCheck.cs", "IlOrderCheck.cs",
                    "IlLiterals.cs", "IlNames.cs", "IlEntry.cs"), ["shared"]),
    "image": (compiler("IlExport.cs", "EnumSort.cs"), ["shared", "symbols", "constants", "assemble", "il"]),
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
# The fields of an IL node that name a local, a temporary or a label of the body
LOCAL = re.compile(r"^(Name|Names|Var|Params|Free|Label|Targets)$")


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


def il_expressions_holding(pattern):
    return [f"{p}: {name}.{n}" for p, name, params, bases in records(layer("il")) if "IlExpr" in bases
            for t, n in params if re.search(pattern, t)]


def bound_syntax_kinds():
    """Bound kinds that are syntax: a parenthesized expression, an identifier, a member access."""
    return [f"{p}: {name}" for p, name, _, bases in records(layer("bound")) if bases & {"BoundExpr", "BoundStmt"}
            and re.fullmatch(r"(Bound)?(Paren\w*|Name|Identifier|Ident|SimpleName|MemberAccess|Member)", name)]


def symbols_written_after_binding():
    """Writes, in flow, lowering, IL and image, of a field of a symbol: a field name that no other type the layer may hold also has."""
    fields = {h.split(": ")[1] for h in mutable_fields(layer("symbols"))}
    hits = []
    for name in ["flow", "lowering", "il", "image"]:
        held = [p for other in [name] + LAYERS[name][1] if other != "symbols" for p in layer(other)]
        names = sorted(fields - {h.split(": ")[1] for h in mutable_fields(held)})
        rx = r"\.(" + "|".join(names) + r")(\s*(=(?!=)|\+\+|--|\+=|-=)|\[[^\]]*\]\s*=(?!=)|\.(Add|Remove|Clear|Insert)\()"
        hits += find(layer(name), rx)
    return hits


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
            + find(paths, r"\b(Diagnostics|SourceFile)\??\s+\w+\s*[;,)=]|\bnew\s+Diagnostics\s*\(")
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
            + test_named("EveryBody_BindsTheSame_InAnyOrder_AgainAndAlone") + test_named("EveryBodyOfTcs_BindsTheSame_InAnyOrder_AndAgain"))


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
    ("ast-after-binder", "Binder より後ろの code が AST の型を参照しない", True,
     lambda: find(after_binder(), r"\b(\w+Syntax|SyntaxFile|SyntaxNodes|TokenList|Parser)\b")),
    ("ast-syntax-only", "AST の node に binding の field が無い", True,
     lambda: binding_fields() + [f"no syntax record in {COMPILER}/Syntax.cs"] * (not records(compiler("Syntax.cs")))),
    ("no-specializer", "Specializer が Binder を呼ばない (Specializer は無い)", True,
     lambda: find(files(COMPILER, ".cs"), r"\bSpecializer\b")),
    ("lowering-total", "lowering は total: instantiate、pattern、order、copy、IL を作る段に、断る出口が無い", True,
     lambda: find(LOWERING, r"\bRefus|\bFail\b|Diagnostic|\bReport\(")),
    ("emitters-total", "emitter に「IL にできない」を表す出口が無い (出力の上限と compiler の不具合の assert だけ)", True,
     lambda: find(EMITTERS, r"\bFail\.Report\b") + test_named("EveryAcceptedProgram_EmitsOnBothBackends")),
    ("il-no-names", "IL と export の項に、entity を指す name の文字列が無い", False,
     il_string_fields),
    ("il-no-counters", "IL と image の name に、program の中の出現順で決まる連番が無い", False,
     lambda: test_named("AddingAnUnrelatedDeclaration_KeepsEveryOtherEntity")),
    ("lambda-identity", "lambda の identity は、外側の body の identity と、その body の中の番号", True,
     lambda: test_named("AFunctionValue_IsNumberedInTheBodyItIsWrittenIn")),
    ("method-identity", "method の identity は owner、name、parameter の型で、overload の数に依らない", True,
     lambda: test_named("ACall_NamesItsMethodByItsSymbol_WhateverOverloadsThereAre")),
    ("order-one-place", "evaluation order と fault の地点を決めるのは order の pass だけ (backend に順の判断が無い)", True,
     lambda: find(EMITTERS, r"\b(WritesDestLast|MayRead|CSequence|IlNullChecks)\b")
     # The C emitter writes a store, a read and a call as one C expression of its operands: no temporary holds an operand only to evaluate it before another
     + find_text(EMITTERS, r"\bC# order\b|\bevaluation order\b|\boperand acts\b|\b[Ee]valuate (the )?(receiver|index|key|value|arguments?)\b")
     + find(layer("c"), r'\bTemp\("(stored|slot|place|index_sequence|dict|key|sep|join_item|set|set_value|parse_text|arg|base_arg|host_arg|utf8_index|count)"\)', strings=True)
     # The VM emitter runs a temporary's operation where it is read: a read it gives as the registers of a variable is not held past a later operation
     + test_named("AVariableReadBeforeAnOperationThatWritesIt_GivesItsValueFromBeforeTheOperation")),
    ("order-tables", "order は effect の表と手順の表で決め、構文の形を見る述語を持たない。出口の形 (operation は文の根だけ) を OrderCheck が確かめる", True,
     lambda: find(compiler("Order.cs"), r"\b(Acts|IsStable|TakesOperation|Faults|ReadsMembers|NeedsCheck|MayNeedCheck|WrittenInExpression)\b")
     + [f"{COMPILER}/{n}: no such file" for n in ["OrderTables.cs", "OrderCheck.cs"] if not exists(COMPILER + "/" + n)]
     + test_named("AnOperationThatIsNotTheWholeValueOfItsStatement_IsNotOfTheExitFormOfOrder")),
    ("no-lua-nodes", "Lua backend に由来する node (IlIife、IlTable、IlMultiAssign、IlRepeat) が無い", True,
     lambda: find(files(COMPILER, ".cs") + EMITTERS, r"\b(IlIife|IlTable|IlMultiAssign|IlRepeat)\b")),
    ("instantiate-depth", "instantiate が止まることは type argument の入れ子の深さの上限で保証し、超えたらその参照の位置の error にする", True,
     lambda: find([COMPILER + "/Instantiate.cs"], r"\b256\b") + test_named("InstantiationNestedBeyondTheLimit_IsAnErrorAtTheReference")),
    ("tuple-is-library", "tuple は library の generic な struct の instantiation で、lowering は tuple を知らない", False,
     lambda: find(LOWERING, r"\bBoundTuple\b")),
    ("no-check-pass", "unsupported は表に無いことで止まり、別の check の pass を持たない", True,
     lambda: [p + " exists" for p in compiler("Compliance.cs", "SubsetChecks.cs") if exists(p)]
     + find(files(COMPILER, ".cs"), r"\bChecks\.Program\(|\bDeferred\b|_deferred\b")),
    ("binder-no-syntax", "binder は syntax の node を作らない", True,
     lambda: find([p for p in files(COMPILER, ".cs") if p not in layer("ast")], r"\bnew\s+\w+Syntax\s*\(")),
    ("overload-unique", "overload resolution は unique に決まるときだけ選び、決まらなければ止める", True,
     lambda: test_named("OverloadResolutionChoosesNothingWhenNoCandidateIsBest")),
    ("no-diff", "compiler は差分を求める処理を持たない (reload の可否と static の評価し直しは VM が決める)", False,
     lambda: [p + " exists" for p in ["src/tcs/VmBackend/ReloadRules.cs", "src/tcs/VmBackend/ReloadPlan.cs"] if exists(p)]
     + find(EMITTERS + files("src/tcs/Api", ".cs"), r"\b(EmitReload|OldSources)\b")),
    ("memo-layers", "各 layer は入力の hash で結果を memo 化し、続けて compile した結果は初めから compile した結果と同じ", False,
     lambda: test_named("CompilingAfterEdits_GivesWhatAFreshCompileGives") + test_named("EditingOneBody_BindsOnlyThatBody")),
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
    ("layer-assemble", "assemble は symbol table、bound tree、binder の表だけを名指す", True,
     lambda: names_outside("assemble")),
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
    ("syntax-hash", "AST は token の hash を持ち、空白と comment を足しても hash は変わらない", True,
     lambda: test_named("TriviaEdit_KeepsEverySyntaxHash") + test_named("TokenEdit_ChangesOnlyTheHashItIsIn")),
    ("declare-signatures", "symbol table は signature と layout を持ち、body を読まずに作る", True,
     lambda: find(compiler("Session.cs"), r"\bQualifiedPrefixes\b")
     + test_named("EditingOneBody_KeepsTheSymbolTable")),
    ("symbols-frozen", "symbol table は Declare の後に書かれない (flow、lowering、IL、image は symbol を書かない)", True,
     lambda: symbols_written_after_binding() + test_named("Compiling_LeavesTheSymbolTableAsDeclared")),
    ("constants-layer", "定数は symbol table の外の層にあり、symbol は定数の値を持たない。定数の表を作るのは binder の constants の pass だけで、表は書く method を持たない", True,
     lambda: find(layer("symbols"), r"\bpublic\s+(readonly\s+)?ConstValue\??\s+\w+\s*[;=]|\bConstState\b")
     + one_builder("ConstTable", "ConstantsPass") + find(layer("constants"), r"\bpublic\s+void\b")),
    ("constants-from-signatures", "定数 (const、enum の member、parameter の default) は signature の token だけから、どの body も bind する前に作る: body を直しても、定数の値と定数の層の診断は変わらない。"
     "引数を省いた呼び出しは default を bind し直さず、表の値を読む", True,
     lambda: test_named("EditingOneBody_KeepsEveryConstantAndItsDiagnostics")
     + find(layer("binder") + layer("declare"), r"\bDefaultOf\(|\bFixed\b")),
    ("one-identity", "identity は declaration から 1 つの関数が決める (EntityId を作るのは Identity だけ)", True,
     lambda: one_builder("EntityId", "Identity")),
    ("types-interned", "型は session の中で intern し、compile の中では参照の同一性で比べる", True,
     lambda: interner_only(r"\bnew\s+TypeSym\s*\(|\bTypeSym\.Same\(|\bSameType\(")
     + test_named("InternedTypes_AreEqualExactlyWhenTheirIdsAre")),

    # binder and diagnostics
    ("binder-per-body", "binder は body ごとの関数: 1 つの site の bind は symbol table、宣言した program、定数だけを読み、状態をその bind で作り、"
     "結果 (body、診断、host と library の使用、断ったもの) のほかに書かない。body は順に依らず、何度 bind しても、1 つだけ bind しても同じ結果になる", True,
     binder_per_body),
    ("binder-no-flow", "binder は flow を呼ばない (lambda の戻り値の型は Reach で決め、session が bind の結果に flow を呼ぶ)", True,
     lambda: find(layer("binder"), r"\bFlow\.\w+\(|\bFlowResult\b")
     + ([] if find(compiler("Session.cs"), r"\bFlow\.Analyze\(") else [f"{COMPILER}/Session.cs: no Flow.Analyze of the bound bodies"])),
    ("expression-entrances", "式は、型を synthesize する向き (Synthesize) と、期待型に対して check する向き (Check) の 2 つで bind する。"
     "Check は Synthesize と暗黙の変換で、ほかの変換をする所 (cast、演算子、pattern) は行く先の型へ Synthesize する", True,
     expression_entrances),
    ("one-entrance", "conversion、lvalue、constant folding は、それぞれ 1 つの入口を持つ", True,
     lambda: find([p for p in layer("binder") if not p.endswith("/Conversions.cs")], r"\bnew\s+BoundConversion\s*\(")
     + find(files(COMPILER, ".cs"), r"\bConstants\.Fold\w+\(") + lvalue_entrances()),
    ("places-one-entrance", "binder は bound tree の place (変数を表す node) を代入の先の入口 (Lvalues) でだけ作る", True,
     lambda: find([p for p in layer("binder") if not p.endswith("/Lvalues.cs")],
                  r"\bnew\s+(LocalPlace|ThisPlace|ThisValue|FieldPlace|StructFieldPlace|StaticPlace|PropertyPlace|ElementPlace|IndexerPlace|DiscardPlace|PlaceArg)\s*\(")),
    ("variables-by-kind", "struct が変数にあるか値かは binder の判断 (Lvalues) が決めて木に書き (PlaceArg、StructFieldPlace)、lowering、IL (IlByRef)、emitter は kind を読む", True,
     variables_judged),
    ("instantiate-no-lookup", "instantiate は symbol table と conversion の表を引くが、name の lookup と overload resolution はしない", True,
     lambda: find(LOWERING, r"\b(Lookup|Overloads)\b")),
    ("relative-positions", "AST より後ろは位置を宣言か body の先頭からの相対で持ち、診断は位置の基準と一緒に持つ", False,
     lambda: find(layer("bound") + layer("flow") + layer("lowering") + layer("il"), r"\b(IlPos|SourceFile)\b")
     + test_named("ADiagnosticOfAReusedBody_IsAtTheCurrentPositionOfItsCode")),
    # Refusal is shared: the lexer and the parser (which name only the shared layer) refuse forms too
    ("refusal-rows", "表の断る行は理由と止める出力 (VM、C、両方) を持ち、C の出力だけが持てない形は tcs vm を止めない", True,
     lambda: record_has(layer("shared"), "Refusal", ["Reason", "Blocks"]) + record_has(layer("shared"), "Diagnostic", ["Blocks"])
     + find(ALL_CS, r"\bVmAccepted\b") + find(ALL_CS, r"(Error|Diagnostic)\(\s*\"TCS100[12]\"", strings=True)
     + test_named("TcsCheck_ReportsEveryRefusal_AndVmFailsOnlyOnTheOnesThatBlockIt")),
    ("diagnostics-sorted", "診断は code と位置を持ち、(file、位置、code、message) の順に並び、重複は session が 1 度だけ除く", False,
     lambda: find(ALL_CS, r"\bDiagnostic\.Plain\(|\b(_tupleArityReported|_keyReported|DoubleReportedOnLineOf|Reported)\b")
     + test_named("Diagnostics_AreSortedByFileStartCodeAndMessage_AndDeduplicated")),
    ("no-cascade-suppression", "TCS の診断を CS の error で隠さず、cascade の抑止を持たない (先の error だけが原因の診断は生まれない)", True,
     lambda: find(ALL_CS, r"\b(IsCascadeError|DropCSharpErrorsFrom|HasSubsetError|HasSyntaxError)\b|StartsWith\(\"CS\"\)", strings=True)
     + test_named("ADiagnosticOnlyAnEarlierErrorCaused_DoesNotExist")),
    ("no-reasonless-rows", "理由の無くなった制約 (abstract class、record class の member、generic の static、new の無い配列の初期化子、"
     "generic class と List<T> への cast と型の検査、interface 制約の struct、TCS1003 など) が無い", True,
     lambda: find(files(COMPILER, ".cs"), r"AbstractClass|GenericStaticField|ArrayInitializerExpression|IsRecordClassMember|CheckGenericTypeTest"
                  r"|StructInterfaceConstraint|IsCollidingOverload|GenericArityOverload|Utf8Bytes in string conversion|\"TCS1003\"", strings=True)),
    ("no-reserved-names", "名前の text が衝突しないので、予約名の制約 (List や Math などの型名、new、ctor、self、__ で始まる名前、"
     "_ を含む型名、ASCII でない識別子) が無い", True,
     lambda: find(files(COMPILER, ".cs"), r"NonAsciiIdentifier|DoubleUnderscoreIdentifier|Underscore(Namespace|Type)Name|ReservedIdentifier"
                  r"|RuntimeGlobal|ReservedClassKey", strings=True)),

    # lowering and IL
    ("image-total", "IL を image にする段に、断る出口が無い (診断は binder までと assemble が出す)", True,
     lambda: find(layer("image"), r"\bnew\s+(Refusal|Diagnostic)\s*\(|\bDiagnostics\.Add\(|\.Error\(")),
    ("stage-verifiers", "lowering の各 pass は node の kind を減らし、出口で形を verify する", True,
     lambda: test_named("EveryCorpusBody_PassesEveryStageVerifier")),
    ("lowering-is-a-function", "IL は bound tree の hash を key に持つ: 等しい bound tree からは等しい IL ができる", False,
     lambda: test_named("LoweringAnEqualInput_GivesAnEqualIlFunction")),
    # IlAs is not the construct: it is the one test of a type that gives the object as that type (the tcs VM types every register, so it narrows only by a test)
    ("desugared", "分岐、loop、foreach、with の desugar は lowering の pass にあり、IL はそれらの node を持たない", True,
     lambda: il_kinds(r"Il(While|Do|NumericFor|Foreach\w*|With|Switch\w*|Break|Continue|ArrayOf|NewRecord)")),
    ("core-constructs", "C# がほかの文と式で定義する構文 (loop、foreach、switch、pattern、??、?.、with、初期化子、配列の literal、文字列の補間) は desugar の後に残らない: "
     "stage Core の検査がそれらを断り、order、copy、IL を作る段、emitter はそれらを読まない", True,
     core_constructs),
    ("il-ops-at-roots", "IL の操作 (call、allocation、store、check) は文の根にしか置けず、fault しうる場所としない場所の区別を IL の型で表す", False,
     il_ops_are_roots),
    ("builtins-by-number", "組み込みの操作は 1 つの表にあり、IL は表の操作を指し、VM と C は番号で結ぶ", True,
     lambda: find(layer("il"), r"\brecord\s+IlCall\s*\(\s*string\b") + find(EMITTERS, r"\bnew\s+LibCall\s*\(\s*\"", strings=True)
     + find(["src/tcs-vm/tcsvm_load.c"], r"tvm_intrinsics\[\w+\]\.name") + find(ALL_CS, r"\bIlBuiltins\b|\b(Intrinsic|IntrinsicNames|IntrinsicPrefixes)\(")),
    ("closure-conversion", "closure conversion は lowering の pass で、IL の lambda は持ち上げた関数を指し、emitter は capture の cell を作らない", True,
     lambda: il_expressions_holding(r"\b(IlBlock|IlStat|IlStmt)\b")
     + find(files(COMPILER, ".cs") + EMITTERS, r"\b(IlCaptures|NewCell|CellReg|BoxCapturedParameters|_captured\w*)\b")
     + ([] if find(LOWERING, r"\bclass\s+ClosureConversion\b") else ["no ClosureConversion pass in the lowering"])
     + ([] if re.search(r"\n// Stages: to Explicit\npublic record BoundLambda\(", read(COMPILER + "/Bound.cs")) else ["BoundLambda is in the stage Lifted"])
     + test_named("ACapturedLocal_IsACellThatTheFunctionValueCaptures")),
    ("value-semantics-pass", "value semantics の pass が accessor、要素の読み書き、変換、等価、copy を明示し、IL を作る段はそれらを決めない (place の property と要素、変換、等価の node を読まない)", True,
     lambda: find(compiler("IlGen.cs"), r"\b(PropertyPlace|IndexerPlace|BoundConversion|BoundConversionKind|RecordEq|RecordNe|ValueEq|ValueNe)\b")),
    ("value-semantics", "value semantics の pass が等価と copy を明示し、emitter は型から等価を選ばず、local の値の持ち方を初期値から選ばない (KeyValuePair は C でも key と value の struct)。"
     "要素を比べる操作は表の行 (比べ方の引数) で決まり、部分を持つ値は部分ごとに比べ、IL の検査がそれらの `==` と比べ方の方法を断る", True,
     lambda: find(EMITTERS, r"\b(StructFind|EqualExpr|FieldEqualExpr|ValueEq|RecordEqualityType)\s*\(|\bOp\.EQ_REC\b|\b(CStructEq|CRecordEq)\b")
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
    ("code-without-table-index", "VM の code は表の番号を持たない: 無関係な宣言を足しても関数の code は変わらない", False,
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
    ("one-naming-module", "名前の text (C# の表示、host の名前、C の識別子) は identity から作る単射の関数で、1 つの module にある", True,
     lambda: find(files("tools/lub-gen", ".cs"), r"\"[^\"]*\b(Tcs_|tcs_m_|tcs_entry_|tcs_new_)|\"[^\"]*\bf_\"|__string", strings=True)
     + test_named("CSymbols_DecodeToTheirIdentity") + test_named("CollidingHostNames_AreRefusedAtTheDeclaration")),
]


def main(argv):
    check = "--check" in argv
    failed = []
    met = 0
    for pid, text, enforced, run in PREDICATES:
        broken = run()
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
