# Throwaway. stages.py [--checker '<command that takes a .wgsl file>'] [--dxc <the program dxc>] [--out <dir>] [<folder of a game>...]: has tcs write
# every function of the games for the GPU in every form, takes the stages out, and checks each one that is not the same as another: the SPIR-V with
# spirv-val, the WGSL with the command, the HLSL with dxc, and the MSL with clang++, which is no compiler of Metal (forms/metal/metal_stdlib says what
# it finds and what it does not).
# Without folders it takes the samples that draw with functions, the snowman of sdf/, and forms/probe.
import argparse, collections, hashlib, pathlib, re, shlex, subprocess, sys, tempfile

root = pathlib.Path(__file__).resolve().parents[2]
samples = "12_sfb 18_coin_pusher 19_sdf 22_tonton 23_crane_game 24_baseball 25_bowling 26_renderer3d".split()
options = argparse.ArgumentParser()
options.add_argument("--checker")
options.add_argument("--dxc")
options.add_argument("--out", type=pathlib.Path)
options.add_argument("games", nargs="*", default=[f"samples/{name}" for name in samples] + ["prototype/sdf/snow", "prototype/forms/probe"])
options = options.parse_args()
out = options.out or pathlib.Path(tempfile.mkdtemp())
out.mkdir(parents=True, exist_ok=True)
tcs = shlex.split(subprocess.run([root / "scripts/build-tcs-dotnet.sh"], capture_output=True, text=True, check=True).stdout)
library = [file for folder in ("src/tcs-system", "src/tcs-system/tcs", "cs-lib", "cs-lib/lub", "cs-lib/lubx") for file in sorted((root / folder).glob("*.cs"))]
kinds = {"@vertex": "corners", "@fragment": "pixels", "@compute": "items"}
profiles = {"corners": ["-T", "vs_6_0", "-E", "vs_main"], "pixels": ["-T", "ps_6_0", "-E", "fs_main"], "items": ["-T", "cs_6_0", "-E", "cs_main"]}
# A number that changes when its type does is wrong. The attributes of Metal and a pair of parentheses too many are not
cxx = ["clang++", "-std=c++14", "-x", "c++", "-fsyntax-only", "-Werror", "-Wconversion", "-Wno-unknown-attributes", "-Wno-parentheses-equality", "-isystem", root / "prototype/forms/metal"]
# The end of the name of each form's file, how the form says where a resource is, and the command that checks a file. dxc is told the kind besides
forms = {
    "spirv": (".spv", None, ["spirv-val", "--target-env", "vulkan1.1"]),
    "wgsl": (".wgsl", r"@binding\(", shlex.split(options.checker or "")),
    "msl": (".metal", r" \[\[(texture|sampler|buffer)\(", cxx),
    "hlsl": (".hlsl", r": register\(", [options.dxc, "-WX", "-Wno-parentheses-equality"] if options.dxc else []),
}
text = re.compile(r'"//tcs (\d+) ([01]) (\d+) (\d+)\n' + "".join(rf'//{form}\n([^"]*?)\n' for form in forms) + '"')


def passes(command, file):
    done = subprocess.run([*command, file], capture_output=True, text=True)
    if done.returncode: print(f"    {file.name} REFUSED: {(done.stderr + done.stdout).strip()[:1500]}")
    return done.returncode == 0


# What an implementation of WGSL need not take: more than 8192 bytes of variables in a function, and more than 127 braces in each other.
def size(wgsl):
    body = wgsl[wgsl.index("\n@"):]
    room = sum((16 if "vec4" in kind else 4) * int(places or 1) for kind, places in re.findall(r"\bvar \w+ : (?:array<)?([^=;,]+)(?:, (\d+)>)?", body))
    depth = most = 0
    for one in body:
        depth += (one == "{") - (one == "}")
        most = max(most, depth)
    return room, most


# The words of a module of SPIR-V, with the low byte in front
def packed(digits):
    module = bytes.fromhex(digits)
    return b"".join(module[i:i + 4][::-1] for i in range(0, len(module), 4))


seen, counts, right, wrong = set(), collections.Counter(), collections.Counter(), 0
largest, deepest = 0, 0
for game in options.games:
    files = [file for file in sorted((root / game).rglob("*.cs")) if not {"bin", "obj"} & set(file.parts)]
    words = [*(word for form in forms for word in ("--gpu", form)), *(word for file in library for word in ("--lib", file))]
    done = subprocess.run([*tcs, "il", *words, *files], capture_output=True, text=True)
    stages, fresh = text.findall(done.stdout), 0
    if done.returncode or len(stages) != done.stdout.count('"//tcs '):
        print(f"{game}: exit {done.returncode}, {done.stdout.count('//tcs ')} texts and {len(stages)} of them with every form\n{done.stderr[-1500:]}")
        wrong += 1
    for block, reads, textures, lists, *modules in stages:
        modules = dict(zip(forms, modules))
        name = hashlib.sha1(modules["spirv"].encode()).hexdigest()[:10]
        if name in seen: continue
        seen.add(name)
        fresh += 1
        kind = kinds[re.search(r"^@(vertex|fragment|compute)", modules["wgsl"], re.M)[0]]
        counts[kind] += 1
        asked = (block != "0") + int(reads) + 2 * int(textures) + int(lists) + (kind == "items")
        for form, (end, place, command) in forms.items():
            file, module = out / f"{name}{end}", modules[form]
            file.write_bytes(packed(module) if form == "spirv" else f"{module}\n".encode())
            if place and (len(re.findall(place, module)) != asked or re.search("^//", module, re.M)):
                print(f"    {file.name}: {len(re.findall(place, module))} resources and not {asked}, or a line that begins a section")
                wrong += 1
            if form == "hlsl" and command: command = [*command, *profiles[kind], "-Fc", file.with_suffix(".dxil.txt")]
            if command and passes(command, file): right[kind, form] += 1
        largest, deepest = max(largest, size(modules["wgsl"])[0]), max(deepest, size(modules["wgsl"])[1])
    print(f"{game}: {len(stages)} stages, {fresh} that no game before had", flush=True)
for kind in kinds.values():
    print(f"{kind}: {counts[kind]} distinct. Taken by the checker: " + ", ".join(f"{form} {right[kind, form] if command else 'not checked'}" for form, (_, _, command) in forms.items()))
print(f"{len(seen)} distinct in {out}. The most variables of one function take {largest} bytes of 8192, the deepest braces are {deepest} of 127")
sys.exit(bool(wrong or not seen or any(command and right[kind, form] != counts[kind] for form, (_, _, command) in forms.items() for kind in counts)))
