"""The table of the built-in runtime operations, and the generator of the two files that hold it.
Writes Compiler/BuiltinTable.cs (BuiltinOp, the rows the compiler reads, the hash of the table) and src/tcs-vm/tcsvm_builtins.h (TVM_BUILTINS, the
runtime functions of the tcs VM indexed by the same numbers). The number of an operation is its position here: the VM binds a module's runtime calls
by number, and refuses a module whose table hash is not its own.
Usage: python3 -I Compiler/gen-builtins.py (run it after changing ROWS)
       python3 -I Compiler/gen-builtins.py --check (writes nothing; fails when the generated files are not what ROWS gives)"""
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
root = os.path.dirname(os.path.dirname(os.path.dirname(here)))

# Kinds of an argument (BuiltinParam). int: an integer type. text: what is written as text (an integer, float, bool, string).
# seq: a List, an array, or the Keys or the Values of a Dictionary; strings: one of those whose elements are strings. fn: a delegate, checked for null.
# elem: a place of the element type of the first argument; key, value: a place of the key type and of the value type of the first argument (a Dictionary).
# intlit, stringlit: a literal, which the backend reads when it compiles. random: a Random checked for null. A|B: either.
# eq: how the operation compares two elements (EQUALITY): the int literal of a way, or a function of two elements that says whether they are equal
PARAMS = {
    'int': 'Int', 'float': 'Float', 'bool': 'Bool', 'char': 'Char', 'string': 'String', 'text': 'Text', 'any': 'Any',
    'int|string': 'IntOrString', 'int|nullable': 'IntOrNullable', 'float|nullable': 'FloatOrNullable', 'enum|nullable': 'EnumOrNullable',
    'intlit': 'IntLit', 'stringlit': 'StringLit', 'list': 'List', 'seq': 'Seq', 'strings': 'Strings', 'dict': 'Dict', 'set': 'Set',
    'queue': 'Queue', 'utf8': 'Utf8', 'random': 'Random', 'fn': 'Fn', 'elem': 'Elem', 'key': 'Key', 'value': 'Value', 'eq': 'Equality',
}

# The ways an operation that compares elements (an `eq` argument) compares two of them, as EqualityComparer<T>.Default does for the element type T.
# The compiler chooses one from T (ValueSemantics.cs); the runtime and the backends compare as the way says. An element of a struct, a tuple, a KeyValuePair
# or a `T?` is compared by a function of two elements instead (Equality.cs)
EQUALITY = [
    ('Value', 'The same value: an int, a bool, a char, an enum'),
    ('Float', 'As float.Equals: the same number, or two NaNs'),
    ('Text', 'The same text: two strings (or two nulls)'),
    ('Identity', 'The same object (or two nulls)'),
    ('Object', 'By what they are at run time (ObjectEquals): the same object; or of one type, and a string of the same text, a box of the same value, a record with equal members'),
]

P, O = 'Pure', 'Operation'

# (operation, arguments, effect, VM function). Arguments: the kinds in order; `...` before the last makes it repeat 0 or more times.
# Effect: Pure depends only on the operands, cannot fault, and writes nothing; Operation may fault, write, or run program code.
# VM function: (kinds of the arguments, kinds of the results, C function in src/tcs-vm/tcsvm_lib.c) in the notation of TvmIntrinsic
# (tcsvm_internal.h), or None for an operation the VM does with instructions or with the function of another row
ROWS = [
    # Numbers
    ('IntDiv', 'int int', O, None),
    ('IntRem', 'int int', O, None),
    ('CheckedAdd', 'int int', O, None),
    ('CheckedSub', 'int int', O, None),
    ('CheckedMul', 'int int', O, None),
    ('CheckedNeg', 'int', O, None),
    ('FloatRem', 'float float', P, None),
    ('FloatToInt', 'float', O, None),
    ('IntToChar', 'int', O, ('i', 'i', 'char_cast')),
    ('RefEq', 'any any', P, None),
    # The equality of two objects by what they are at run time (EqualityComparer<object>.Default): the same object; or of one type, and a string of the same text,
    # a box of the same value, a record with equal members. An object of any other class is equal only to itself
    ('ObjectEquals', 'any any', P, ('oo', 'b', 'object_equals')),
    ('CompareInt', 'int int', O, None),
    ('CompareFloat', 'float float', O, None),
    ('MathMinInt', 'int int', O, ('ii', 'i', 'm_min_i')),
    ('MathMinFloat', 'float float', O, ('ff', 'f', 'm_min_f')),
    ('MathMaxInt', 'int int', O, ('ii', 'i', 'm_max_i')),
    ('MathMaxFloat', 'float float', O, ('ff', 'f', 'm_max_f')),
    ('MathAbsInt', 'int', O, ('i', 'i', 'm_abs_i')),
    ('MathAbsFloat', 'float', O, ('f', 'f', 'm_abs_f')),
    ('MathSignInt', 'int', O, ('i', 'i', 'm_sign_i')),
    ('MathSignFloat', 'float', O, ('f', 'i', 'm_sign_f')),
    ('MathClampInt', 'int int int', O, ('iii', 'i', 'm_clamp_i')),
    ('MathClampFloat', 'float float float', O, ('fff', 'f', 'm_clamp_f')),
    ('MathFloor', 'float', O, ('f', 'f', 'm_floor')),
    ('MathCeiling', 'float', O, ('f', 'f', 'm_ceil')),
    ('MathSqrt', 'float', O, ('f', 'f', 'm_sqrt')),
    ('MathSin', 'float', O, ('f', 'f', 'm_sin')),
    ('MathCos', 'float', O, ('f', 'f', 'm_cos')),
    ('MathTan', 'float', O, ('f', 'f', 'm_tan')),
    ('MathExp', 'float', O, ('f', 'f', 'm_exp')),
    ('MathLog', 'float', O, ('f', 'f', 'm_log')),
    ('MathLogBase', 'float float', O, ('ff', 'f', 'm_logb')),
    ('MathAtan2', 'float float', O, ('ff', 'f', 'm_atan2')),
    ('MathPow', 'float float', O, ('ff', 'f', 'm_pow')),
    ('MathRound', 'float', O, ('f', 'f', 'm_round')),
    ('MathRoundDigits', 'float int', O, ('fi', 'f', 'm_round2')),
    ('IntParse', 'string', O, ('s', 'i', 'int_parse')),
    ('FloatParse', 'string', O, ('s', 'f', 'float_parse')),
    # The value given when the text is not a number is the last argument
    ('IntTryParse', 'string int', O, ('s', 'bi', 'int_tryparse')),
    ('FloatTryParse', 'string float', O, ('s', 'bf', 'float_tryparse')),

    # Text of a value
    ('IntToString', 'int|string', P, None),
    ('FloatToString', 'float', P, None),
    ('BoolToString', 'bool', P, None),
    ('CharToString', 'char', P, None),
    ('ValueToString', 'any', P, ('o', 's', 'obj_tostring')),
    # A rune is a Unicode scalar, so its text cannot fault; char.ConvertFromUtf32 faults on an int that is not one
    ('RuneToString', 'int', P, None),
    ('CharConvertFromUtf32', 'int', O, ('i', 's', 'char_from_utf32')),
    ('FormatFloat', 'float|nullable string', P, ('fs', 's', 'fmt_float')),
    ('FormatInt', 'int|nullable string', P, ('is', 's', 'fmt_int')),
    ('FormatEnum', 'enum|nullable stringlit stringlit', P, ('iii', 's', 'fmt_enum')),
    ('StringAlign', 'string intlit', P, ('si', 's', 'str_align')),

    # Strings
    ('StringContains', 'string string', O, ('ss', 'b', 'str_contains')),
    ('StringStartsWith', 'string string', O, ('ss', 'b', 'str_starts')),
    ('StringEndsWith', 'string string', O, ('ss', 'b', 'str_ends')),
    ('StringReplace', 'string string string', O, ('sss', 's', 'str_replace')),
    ('StringTrim', 'string', O, ('s', 's', 'str_trim')),
    ('StringToUpper', 'string', O, ('s', 's', 'str_upper')),
    ('StringToLower', 'string', O, ('s', 's', 'str_lower')),
    ('StringIsNullOrEmpty', 'string', O, ('s', 'b', 'str_empty')),
    ('StringCompareOrdinal', 'string string', O, ('ss', 'i', 'str_compare')),
    # The VM gives the List the parts are added to as the first argument
    ('StringSplit', 'string string', O, ('Lss', '', 'str_split')),
    ('StringSplitWhite', 'string', O, ('Ls', '', 'str_split_ws')),
    ('StringByteLength', 'string', O, ('s', 'i', 'str_bytelen')),
    ('JoinString', 'string strings', O, ('sL', 's', 'str_joinstrings')),
    ('JoinInt', 'string seq', O, ('sL', 's', 'str_join_int')),
    ('JoinFloat', 'string seq', O, ('sL', 's', 'str_join_float')),
    ('JoinBool', 'string seq', O, ('sL', 's', 'str_join_bool')),
    ('JoinChar', 'string seq', O, ('sL', 's', 'str_join_char')),
    ('JoinEnum', 'string seq stringlit', O, ('sLi', 's', 'str_joinenum')),
    ('JoinArgs', 'string ... string', O, None),

    # Characters
    ('CharIsDigit', 'char', O, ('i', 'b', 'ch_digit')),
    ('CharIsLetter', 'char', O, ('i', 'b', 'ch_letter')),
    ('CharIsLetterOrDigit', 'char', O, ('i', 'b', 'ch_letter_digit')),
    ('CharIsWhiteSpace', 'char', O, ('i', 'b', 'ch_white')),
    ('CharIsUpper', 'char', O, ('i', 'b', 'ch_upper')),
    ('CharIsLower', 'char', O, ('i', 'b', 'ch_lower')),
    ('CharToUpper', 'char', O, ('i', 'i', 'ch_toupper')),
    ('CharToLower', 'char', O, ('i', 'i', 'ch_tolower')),

    # List
    # The element at an index (of a List, or of the Keys or the Values of a Dictionary), and its write: what `list[i]` reads and writes. They find an index out of range
    ('ListGet', 'seq int', O, None),
    ('ListSet', 'list int elem', O, None),
    ('ListAdd', 'list elem', O, None),
    ('ListInsert', 'list int elem', O, None),
    ('ListRemoveAt', 'list int', O, None),
    ('ListClear', 'list', O, None),
    ('ListContains', 'seq elem eq', O, ('Lei', 'b', 'list_contains')),
    ('ListIndexOf', 'seq elem eq', O, ('Lei', 'i', 'list_indexof')),
    ('ListRemove', 'list elem eq', O, ('Lei', 'b', 'list_remove')),
    ('ListFindIndex', 'seq fn', O, ('LF', 'i', 'list_findindex')),
    ('ListRemoveAll', 'list fn', O, ('LF', 'i', 'list_removeall')),
    ('ListGetRange', 'list int int', O, ('Lii', 'r', 'list_getrange')),
    ('ListCopy', 'seq', O, ('L', 'r', 'list_copy')),
    ('ListSort', 'list', O, ('L', '', 'list_sort0')),
    ('ListSortBy', 'list fn', O, None),
    # The version a foreach over a List reads before it starts, and the check at each step that the version and the count are still those
    ('ListVersion', 'list', O, None),
    ('ListCheck', 'list int int', O, None),

    # Dictionary
    # The value of a key, which faults when the key is not there, and its write (which adds the key when it is not there): what `d[k]` reads and writes
    ('DictGet', 'dict key', O, None),
    ('DictSet', 'dict key value', O, None),
    ('DictAdd', 'dict key value', O, None),
    ('DictRemove', 'dict key', O, None),
    ('DictContainsKey', 'dict key', O, None),
    ('DictTryGet', 'dict key value', O, None),
    ('DictCount', 'dict', O, None),
    ('DictClear', 'dict', O, ('D', '', 'dict_clear')),
    # The VM gives the empty List the keys / values are added to as the first argument
    ('DictKeys', 'dict', O, ('LD', '', 'dict_keys')),
    ('DictValues', 'dict', O, ('LD', '', 'dict_values')),
    # The version a foreach reads before it starts, and the check it does at each step
    ('DictVersion', 'dict', O, ('D', 'i', 'dict_version')),
    ('DictCheck', 'dict int', O, ('Di', '', 'dict_check')),
    # The slots a foreach walks in the order the keys were added: how many there are (a removed key leaves its slot), whether one has a key, and its pair
    ('DictUsed', 'dict', O, None),
    ('DictLive', 'dict int', O, None),
    ('DictPair', 'dict int', O, None),

    # HashSet (a Dictionary with no value in runtime/containers)
    ('HashSetAdd', 'set elem', O, ('Hk', 'b', 'hashset_add')),
    ('HashSetRemove', 'set elem', O, ('Hk', 'b', 'hashset_remove')),
    ('HashSetContains', 'set elem', O, ('Hk', 'b', 'hashset_contains')),
    ('HashSetCount', 'set', O, None),
    ('HashSetClear', 'set', O, ('H', '', 'dict_clear')),
    # The VM gives the empty List the elements are added to as the first argument
    ('HashSetToList', 'set', O, ('LH', '', 'dict_keys')),

    # Queue. The VM reads and writes an element through the List at the start of the Queue, at the index that Enqueue and Peek give;
    # Dequeue drops the first element after the VM read it with Peek
    ('QueueEnqueue', 'queue elem', O, ('Q', 'i', 'queue_enqueue')),
    ('QueueDequeue', 'queue', O, ('Q', '', 'queue_dequeue')),
    ('QueuePeek', 'queue', O, ('Q', 'i', 'queue_front')),
    ('QueueContains', 'queue elem eq', O, ('Qei', 'b', 'queue_contains')),
    ('QueueCount', 'queue', O, ('Q', 'i', 'queue_count')),
    ('QueueClear', 'queue', O, ('Q', '', 'queue_clear')),
    # A foreach walks a Queue with these: the version at the start, the check at each step that the version and the count are still those,
    # and the element counted from the first (the VM's function gives its index in the List of the items, which the VM also uses for Contains of struct elements)
    ('QueueVersion', 'queue', O, ('Q', 'i', 'queue_version')),
    ('QueueCheck', 'queue int int', O, ('Qii', '', 'queue_check')),
    ('QueueAt', 'queue int', O, ('Qi', 'i', 'queue_at')),

    # Utf8Bytes, runes
    ('Utf8New', 'string', O, None),
    ('Utf8Default', '', P, None),
    ('Utf8At', 'utf8 int', O, ('siii', 'i', 'u8_at')),
    ('Utf8Slice', 'utf8 int int', O, ('siiii', 'sii', 'u8_slice')),
    ('Utf8ToString', 'utf8', O, ('sii', 's', 'u8_tostring')),
    ('RuneCount', 'string', O, ('s', 'i', 'rune_count')),
    ('RuneSubstring', 'string int int', O, ('sii', 's', 'rune_substring')),
    # The rune at a byte position, and the position after it as the second value (an out argument): a step of a foreach over the runes of a string
    ('RuneNext', 'string int', O, ('si', 'ii', 'rune_next')),

    # Random
    ('RandomShared', '', O, None),
    ('RandomSeed', 'int', O, ('oi', '', 'random_seed')),
    ('RandomAutoSeed', 'random', O, ('o', '', 'random_autoseed')),
    ('RandomNext', 'random int int', O, ('oii', 'i', 'random_next')),
    ('RandomRange', 'random int int', O, ('oii', 'i', 'random_range')),
    ('RandomNextFloat', 'random', O, ('o', 'f', 'random_float')),

    # Console, environment, the collector, faults
    ('Write', 'text', O, ('s', '', 'io_write')),
    ('WriteLine', 'text', O, None),
    ('WriteLineEmpty', '', O, None),
    ('GetEnv', 'string', O, ('s', 's', 'os_getenv')),
    ('GcCollect', '', O, None),
    ('NoMatch', '', O, ('', '', 'switch_nomatch')),
]


def fnv(h, text):
    for ch in text.encode():
        h = ((h ^ ch) * 16777619) & 0xFFFFFFFF
    return h


def table_hash():
    # The same bytes tcsvm_load.c hashes from TVM_BUILTINS: per row "name:params:rets:" and + or - for a function, then ","
    h = 2166136261
    for name, _, _, vm in ROWS:
        params, rets, fn = vm if vm else ('', '', None)
        h = fnv(h, f'{name}:{params}:{rets}:{"+" if fn else "-"},')
    return h - (1 << 32) if h >= 1 << 31 else h


def parse(args):
    words = args.split()
    rest = '...' in words
    kinds = [w for w in words if w != '...']
    if rest and words.index('...') != len(words) - 2:
        raise SystemExit(f'`...` goes before the last argument: {args}')
    for k in kinds:
        if k not in PARAMS:
            raise SystemExit(f'unknown argument kind {k} in {args}')
    return [PARAMS[k] for k in kinds], rest


names = [r[0] for r in ROWS]
if len(set(names)) != len(names):
    raise SystemExit('an operation is in the table twice')

cs = ['// Generated by Compiler/gen-builtins.py from its table. Do not edit by hand', 'using System.Collections.Generic;', '', 'namespace Tcs;', '',
      '/// <summary>組み込みの runtime の操作。番号 (並びの位置) は VM の runtime 関数の番号 (src/tcs-vm/tcsvm_builtins.h) と同じ。</summary>',
      'public enum BuiltinOp', '{']
cs += [f'    {n},' for n in names]
cs += ['}', '', '/// <summary>組み込みの操作が受ける引数の種類 (Compiler/gen-builtins.py の PARAMS)。</summary>', 'public enum BuiltinParam', '{']
cs += [f'    {v},' for v in dict.fromkeys(PARAMS.values())]
cs += ['}', '', '/// <summary>要素を比べる操作 (引数の種類 Equality) が 2 つの要素を比べる方法。番号は src/tcs-vm/tcsvm_builtins.h の TVM_EQ_* と同じ。</summary>',
       'public enum ElementEquality', '{']
for name, text in EQUALITY:
    cs += [f'    // {text}', f'    {name},']
cs += ['}', '',
       '/// <summary>操作が何をするか。Pure は operand だけで値が決まり、fault せず、何も書かない。ReadsHeap は書き込みが変えうるもの (null でない object の field) を読み、fault しない。',
       '/// Operation は fault しうるか、何かを書くか、program の code を走らせる。表の行は Pure か Operation で、ReadsHeap は order の effect の表 (OrderTables.cs) が node に与える。</summary>',
       'public enum Effect', '{', '    Pure,', '    ReadsHeap,', '    Operation,', '}', '',
       '/// <summary>組み込みの操作の表の 1 行。Params は引数の種類で、Rest なら最後の種類が 0 個以上続く。</summary>',
       'public sealed record BuiltinRow(BuiltinOp Op, string Name, BuiltinParam[] Params, bool Rest, Effect Effect);', '',
       '/// <summary>組み込みの操作の表。catalog は BCL の member を行に写し、IL は行の操作を持ち、order と IL の検査は行の Effect と Params を読み、VM と C は番号で結ぶ。</summary>',
       'public static class BuiltinTable', '{',
       '    /// <summary>表の hash (FNV-1a、32 bit)。module の header に入り、VM は自分の表の hash と違う module を読まない。</summary>',
       f'    public const int Hash = {table_hash()};', '',
       '    private static List<BuiltinRow>? _rows;', '',
       '    /// <summary>操作 op の行。</summary>',
       '    public static BuiltinRow Row(BuiltinOp op) => Rows()[(int)op];', '',
       '    /// <summary>表の行の数。</summary>',
       '    public static int Count => Rows().Count;', '',
       '    /// <summary>番号 n の行。</summary>',
       '    public static BuiltinRow At(int n) => Rows()[n];', '',
       '    /// <summary>引数の種類 p を書く語 (Compiler/gen-builtins.py の PARAMS)。</summary>',
       '    public static string ParamName(BuiltinParam p)', '    {']
cs += [f'        if (p == BuiltinParam.{v}) return "{k}";' for k, v in PARAMS.items()]
cs += ['        return "";', '    }', '',
       '    private static List<BuiltinRow> Rows()', '    {', '        if (_rows != null) return _rows;',
       '        // Rows with the same kinds of arguments share one array: the table lives as long as the compiler']
shapes = {}
for _, args, _, _ in ROWS:
    if args not in shapes:
        kinds, _ = parse(args)
        shapes[args] = f'p{len(shapes)}'
        cs.append(f'        var {shapes[args]} = new BuiltinParam[] {{ {", ".join("BuiltinParam." + k for k in kinds)} }};'.replace('{  }', '{ }'))
cs.append('        var rows = new List<BuiltinRow>();')
for name, args, effect, _ in ROWS:
    _, rest = parse(args)
    cs.append(f'        rows.Add(new BuiltinRow(BuiltinOp.{name}, "{name}", {shapes[args]}, {"true" if rest else "false"}, Effect.{effect}));')
cs += ['        _rows = rows;', '        return rows;', '    }', '}', '']

# The header is written as clang-format (LLVM style, scripts/format.sh) leaves it: lines within 80 columns, the backslashes of the macro at column 80
h = ['/* Generated by src/tcs/Compiler/gen-builtins.py. Do not edit by hand */', '#ifndef TCSVM_BUILTINS_H', '#define TCSVM_BUILTINS_H', '',
     '/* The runtime operations of tcs (BuiltinTable in src/tcs/Compiler), in the',
     '   order of their numbers: X(name, params, rets, fn). params and rets are the',
     '   kind strings of TvmIntrinsic (tcsvm_internal.h). fn is 0 for an operation',
     '   the VM does with instructions or with the function of another operation;',
     '   a module that calls it is refused at load */']
macro = ['#define TVM_BUILTINS(X)']
for name, _, _, vm in ROWS:
    params, rets, fn = vm if vm else ('', '', '0')
    macro.append(f'  X({name}, "{params}", "{rets}", {fn})')
for i, line in enumerate(macro):
    if len(line) > 78:
        raise SystemExit(f'a line of the macro is longer than 78 columns: {line}')
    h.append(line if i == len(macro) - 1 else f'{line:<79}\\')
h += ['', '/* The ways an operation compares two elements (ElementEquality) */']
for i, (name, _) in enumerate(EQUALITY):
    h.append(f'#define TVM_EQ_{name.upper()} {i}')
h += ['', '#endif', '']

outputs = {os.path.join(here, 'BuiltinTable.cs'): '\n'.join(cs), os.path.join(root, 'src', 'tcs-vm', 'tcsvm_builtins.h'): '\n'.join(h)}
if '--check' in sys.argv:
    stale = [p for p, text in outputs.items() if not os.path.exists(p) or open(p, encoding='utf-8').read() != text]
    for p in stale:
        print(f'{os.path.relpath(p, root)} is not what gen-builtins.py writes', file=sys.stderr)
    sys.exit(1 if stale else 0)
for p, text in outputs.items():
    with open(p, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)
print(f'{len(ROWS)} operations')
