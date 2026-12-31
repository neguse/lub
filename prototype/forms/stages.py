# Throwaway. stages.py [--checker '<command that takes a .wgsl file>'] [--out <dir>] [<folder of a game>...]: has tcs write every function of the games
# for the GPU in both forms, takes the stages out, and checks each one that is not the same as another: the SPIR-V with spirv-val, the WGSL with the
# command. Without folders it takes the samples that draw with functions, the snowman of sdf/, and forms/probe.
import argparse, collections, hashlib, pathlib, re, shlex, subprocess, sys, tempfile

root = pathlib.Path(__file__).resolve().parents[2]
samples = "12_sfb 18_coin_pusher 19_sdf 22_tonton 23_crane_game 24_baseball 25_bowling 26_renderer3d".split()
options = argparse.ArgumentParser()
options.add_argument("--checker")
options.add_argument("--out", type=pathlib.Path)
options.add_argument("games", nargs="*", default=[f"samples/{name}" for name in samples] + ["prototype/sdf/snow", "prototype/forms/probe"])
options = options.parse_args()
out = options.out or pathlib.Path(tempfile.mkdtemp())
out.mkdir(parents=True, exist_ok=True)
tcs = shlex.split(subprocess.run([root / "scripts/build-tcs-dotnet.sh"], capture_output=True, text=True, check=True).stdout)
library = [file for folder in ("src/tcs-system", "src/tcs-system/tcs", "cs-lib", "cs-lib/lub", "cs-lib/lubx") for file in sorted((root / folder).glob("*.cs"))]
kinds = {"@vertex": "corners", "@fragment": "pixels", "@compute": "items"}
text = re.compile(r'"//tcs ([01]) (\d+) (\d+)\n//spirv\n([0-9a-f]+)\n//wgsl\n([^"]*)\n"')


def passes(command, file):
    done = subprocess.run([*command, file], capture_output=True, text=True)
    if done.returncode: print(f"    {file.name} REFUSED: {(done.stderr + done.stdout).strip()[:1500]}")
    return done.returncode == 0


# What an implementation of WGSL need not take: more than 8192 bytes of variables in a function, and more than 127 braces in each other.
def size(wgsl):
    body = wgsl[wgsl.index("\n@"):]
    room = sum(16 if "vec4" in kind else 4 for kind in re.findall(r"\bvar \w+ : ([^=;]+)", body))
    depth = most = 0
    for one in body:
        depth += (one == "{") - (one == "}")
        most = max(most, depth)
    return room, most


seen, counts, valid, taken, wrong = set(), collections.Counter(), collections.Counter(), collections.Counter(), 0
largest, deepest = 0, 0
for game in options.games:
    files = [file for file in sorted((root / game).rglob("*.cs")) if not {"bin", "obj"} & set(file.parts)]
    words = [word for file in library for word in ("--lib", file)]
    done = subprocess.run([*tcs, "il", "--gpu", "spirv", "--gpu", "wgsl", *words, *files], capture_output=True, text=True)
    stages, fresh = text.findall(done.stdout), 0
    if done.returncode or len(stages) != done.stdout.count('"//tcs '):
        print(f"{game}: exit {done.returncode}, {done.stdout.count('//tcs ')} texts and {len(stages)} of them with both forms\n{done.stderr[-1500:]}")
        wrong += 1
    for reads, textures, lists, digits, wgsl in stages:
        name = hashlib.sha1(digits.encode()).hexdigest()[:10]
        if name in seen: continue
        seen.add(name)
        fresh += 1
        kind = kinds[re.search(r"^@(vertex|fragment|compute)", wgsl, re.M)[0]]
        counts[kind] += 1
        # The words of the module, as a file with the low byte in front
        module = bytes.fromhex(digits)
        (out / f"{name}.spv").write_bytes(b"".join(module[i:i + 4][::-1] for i in range(0, len(module), 4)))
        (out / f"{name}.wgsl").write_text(wgsl + "\n")
        asked = int(reads) + 2 * int(textures) + int(lists) + (kind == "items")
        if wgsl.count("@binding(") != asked or re.search("^//", wgsl, re.M):
            print(f"    {name}.wgsl: {wgsl.count('@binding(')} resources and not {asked}, or a line that begins a section")
            wrong += 1
        valid[kind] += passes(["spirv-val", "--target-env", "vulkan1.1"], out / f"{name}.spv")
        if options.checker: taken[kind] += passes(shlex.split(options.checker), out / f"{name}.wgsl")
        largest, deepest = max(largest, size(wgsl)[0]), max(deepest, size(wgsl)[1])
    print(f"{game}: {len(stages)} stages, {fresh} that no game before had", flush=True)
for kind in kinds.values():
    print(f"{kind}: {counts[kind]} distinct, SPIR-V right in {valid[kind]}, WGSL right in {taken[kind] if options.checker else 'no one: no --checker'}")
print(f"{len(seen)} distinct in {out}. The most variables of one function take {largest} bytes of 8192, the deepest braces are {deepest} of 127")
sys.exit(bool(wrong or not seen or valid != counts or options.checker and taken != counts))
