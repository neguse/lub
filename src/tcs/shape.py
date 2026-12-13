"""The shape the compiler is meant to have (docs/tcs/self-hosting-design.md), as predicates on its source.

Each predicate reads the source and returns what breaks it. A predicate is static (it reads code) or a test
(it names the test that shows the property; CI runs the test). A predicate is enforced once the code meets it:
then a violation fails --check. A predicate the code meets but that is not marked enforced also fails --check,
so a change that meets one has to say so here.

    python3 -I src/tcs/shape.py          what holds and what does not
    python3 -I src/tcs/shape.py --check  fails on a broken enforced predicate, or on a met one not marked enforced
"""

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


STRING = re.compile(r'@"(?:[^"]|"")*"|\$?"(?:[^"\\\n]|\\.)*"|\'(?:[^\'\\\n]|\\.)\'')
LINE_COMMENT = re.compile(r"//[^\n]*")
BLOCK_COMMENT = re.compile(r"/\*.*?\*/", re.S)


def code(path):
    """The source without comments and string literals, line numbers kept."""
    text = read(path)
    text = BLOCK_COMMENT.sub(lambda m: "\n" * m.group(0).count("\n"), text)
    text = STRING.sub('""', text)
    return LINE_COMMENT.sub("", text)


def find(paths, pattern):
    """file:line for each line of the code of paths that matches pattern."""
    rx = re.compile(pattern)
    hits = []
    for p in paths:
        for i, line in enumerate(code(p).split("\n"), 1):
            if rx.search(line):
                hits.append(f"{p}:{i}: {line.strip()[:120]}")
    return hits


def test_named(name):
    """The test name, if a test method of that name exists under tests/."""
    rx = re.compile(r"\bvoid\s+" + re.escape(name) + r"\s*\(")
    for directory, _, names in os.walk(os.path.join(ROOT, "tests")):
        if "/obj" in directory or "/bin" in directory:
            continue
        for n in names:
            if n.endswith(".cs"):
                with open(os.path.join(directory, n), encoding="utf-8") as f:
                    if rx.search(f.read()):
                        return []
    return [f"no test named {name}"]


# ---- the layers ----

# The front end: the only code that reads syntax
FRONT = {
    "Lexer.cs", "Parser.cs", "Syntax.cs", "Compliance.cs", "Declarer.cs", "Session.cs", "Types.cs",
    "Binder.cs", "BinderState.cs", "Lookup.cs", "Overloads.cs", "Conversions.cs", "Lvalues.cs", "Constants.cs",
    "SubsetChecks.cs", "LocalNames.cs",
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


LOWERING = [COMPILER + "/" + n for n in ["Instantiate.cs", "LowerPatterns.cs", "Order.cs", "Copy.cs", "IlGen.cs"]]
EMITTERS = files("src/tcs/VmBackend", ".cs") + files("src/tcs/CBackend", ".cs")


def node_fields():
    text = code(COMPILER + "/Syntax.cs")
    body = text[text.index("public sealed class Node"):]
    body = body[: body.index("public Node(")]
    return re.findall(r"public\s+[\w<>?,\s]+?\s+(\w+)\s*[;=]", body)


SYNTAX_FIELDS = {"Kind", "File", "Pos", "End", "Text", "Value", "Flags", "NullForgiving", "Verbatim",
                 "A", "B", "C", "D", "List", "List2", "List3"}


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


# ---- the predicates ----
# (id, what holds, enforced, check). The text quotes issue #1168 where it states the property.

PREDICATES = [
    ("ast-after-binder", "Binder より後ろの code が AST の型を参照しない", True,
     lambda: find(after_binder(), r"\bNode(Kind)?\b")),
    ("ast-syntax-only", "AST の node に binding の field が無い", True,
     lambda: [f"Node.{f}" for f in node_fields() if f not in SYNTAX_FIELDS]),
    ("no-specializer", "Specializer が Binder を呼ばない (Specializer は無い)", True,
     lambda: find(files(COMPILER, ".cs"), r"\bSpecializer\b")),
    ("lowering-total", "lowering は total: instantiate、pattern、order、copy、IL を作る段に、断る出口が無い", False,
     lambda: find(LOWERING, r"\bRefus|\bFail\b|Diagnostic|\bReport\(")),
    ("emitters-total", "emitter に「IL にできない」を表す出口が無い (出力の上限と compiler の不具合の assert だけ)", False,
     lambda: find(EMITTERS, r"\bFail\.Report\b") + test_named("EveryAcceptedProgram_EmitsOnBothBackends")),
    ("il-no-names", "IL と export の項に、entity を指す name の文字列が無い", False,
     il_string_fields),
    ("il-no-counters", "IL と image の name に、program の中の出現順で決まる連番が無い", False,
     lambda: test_named("AddingAnUnrelatedDeclaration_KeepsEveryOtherEntity")),
    ("lambda-identity", "lambda の identity は、外側の body の identity と、その body の中の番号", True,
     lambda: test_named("AFunctionValue_IsNumberedInTheBodyItIsWrittenIn")),
    ("method-identity", "method の identity は owner、name、parameter の型で、overload の数に依らない", True,
     lambda: test_named("ACall_NamesItsMethodByItsSymbol_WhateverOverloadsThereAre")),
    ("order-one-place", "evaluation order と fault の地点を決めるのは order の pass だけ (backend に順の判断が無い)", False,
     lambda: find(EMITTERS, r"\b(WritesDestLast|MayRead|CSequence|IlNullChecks)\b")),
    ("no-lua-nodes", "Lua backend に由来する node (IlIife、IlTable、IlMultiAssign、IlRepeat) が無い", True,
     lambda: find(files(COMPILER, ".cs") + EMITTERS, r"\b(IlIife|IlTable|IlMultiAssign|IlRepeat)\b")),
    ("instantiate-depth", "instantiate が止まることは type argument の入れ子の深さの上限で保証し、超えたらその参照の位置の error にする", False,
     lambda: find([COMPILER + "/Instantiate.cs"], r"\b256\b") + test_named("InstantiationNestedBeyondTheLimit_IsAnErrorAtTheReference")),
    ("tuple-is-library", "tuple は library の generic な struct の instantiation で、lowering は tuple を知らない", False,
     lambda: find(LOWERING, r"\bBoundTuple\b")),
    ("no-check-pass", "unsupported は表に無いことで止まり、別の check の pass を持たない", False,
     lambda: (["src/tcs/Compiler/Compliance.cs exists"] if exists(COMPILER + "/Compliance.cs") else [])
     + find([COMPILER + "/SubsetChecks.cs", COMPILER + "/Binder.cs"], r"\bProgram\(\)")),
    ("binder-no-syntax", "binder は syntax の node を作らない", False,
     lambda: find([p for p in files(COMPILER, ".cs") if os.path.basename(p) not in ("Parser.cs", "Syntax.cs", "Lexer.cs")], r"\bnew Node\(")),
    ("overload-unique", "overload resolution は unique に決まるときだけ選び、決まらなければ止める", False,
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
    ("one-runtime", "tcs VM と C の出力が同じ runtime の容器を使う", False,
     lambda: find(files("src/tcs-vm", ".c") + files("src/tcs-vm", ".h"), r"\b(TvmList|TvmDict)\b")),
    ("c-bodies-in-vm", "C emitter が出した body を (identity, 版) で登録し、VM から呼ぶ", False,
     lambda: test_named("Vm_CallsTheCompiledBody_OfTheSameIdentityAndVersion")),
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
