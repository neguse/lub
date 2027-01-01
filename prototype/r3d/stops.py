# Throwaway. stops.py: where the pictures of 12_sfb in Slang (BASE of compare.py, products in rows) and in C# begin to differ. Both get words mode=11 to
# mode=16, which show the picture after one of the passes and leave the rest out.
# The driver multiplies the constants of a shader with each other before it runs ((x * 1920) * 0.1031 becomes x * 197.952). The numbers of the C# go
# to the GPU as values, so there it calculates in the order that is written. A number that looks like chance makes much of that last bit. FOLDED=1
# writes the C# of the copy as the driver folds the Slang, to see what else differs.
import os, shutil, sys, subprocess, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from compare import FOLDS
import numpy as np
from PIL import Image
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE)); RUN=HERE+'/run'; OUT=HERE+'/out'
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); BASE=RUN+'/base-67bb8ddd-rows'
# After the line that starts with the first text comes a stop that shows the texture
SLANG=[('        fog.Draw(b,', 'a', 1, True), ('        fog.Draw(b,', 'b', 2, False), ('        combine.Draw(a,', 'a', 3, False), ('        outline.Draw(b,', 'b', 4, False),
       ('        blurX.Draw(halfBlurred, [new Binding("scene", a)]);', 'a', 5, True), ('        dof.Draw(b,', 'b', 6, False)]
CS=[('        Fill.Paint(b, Gpu.Pixels<Vec2, Color>(uv => Effects.Fog(', 'a', 1, True), ('        Fill.Paint(b, Gpu.Pixels<Vec2, Color>(uv => Effects.Fog(', 'b', 2, False), ('        Fill.Paint(a, Gpu.Pixels<Vec2, Color>(uv => Effects.WithBloom(', 'a', 3, False),
    ('        Fill.Paint(b, Gpu.Pixels<Vec2, Color>(uv => Effects.Outline(', 'b', 4, False), ('        Fill.Paint(halfBlurred, Gpu.Pixels<Vec2, Color>(uv => Effects.Blur(a, across, uv)));', 'a', 5, True), ('        Fill.Paint(b, Gpu.Pixels<Vec2, Color>(uv => Effects.Focused(', 'b', 6, False)]
def stopped(root, tag, stops, show):
    to=f'{RUN}/stops-{tag}'; shutil.rmtree(to, ignore_errors=True); os.makedirs(to); shutil.copytree(root+'/samples/12_sfb', to+'/game'); shutil.copytree(root+'/cs-lib', to+'/cs-lib')
    p=to+'/game/Sfb12.cs'; lines=open(p).read().split('\n'); out=[]
    for line in lines:
        before=[s for s in stops if line.startswith(s[0]) and s[3]]; after=[s for s in stops if line.startswith(s[0]) and not s[3]]
        for s in before: out.append(f'        if (mode == {10+s[2]}) {{ {show(s[1])} return; }}')
        out.append(line)
        for s in after:
            assert line.rstrip().endswith(';'), line
            out.append(f'        if (mode == {10+s[2]}) {{ {show(s[1])} return; }}')
    assert len(out)==len(lines)+len(stops), (tag, len(out)-len(lines)); open(p,'w').write('\n'.join(out))
    if tag=='cs' and os.environ.get('FOLDED'):
        p=to+'/game/Effects.cs'; s=open(p).read()
        for a,b in FOLDS: assert s.count(a)==1, a; s=s.replace(a,b)
        open(p,'w').write(s)
    return to
def draw(to, tag, mode, backend):
    png=f'{OUT}/stop{mode}-{backend.replace(":","-")}-{tag}.png'
    home=RUN+'/home'; env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
    said=subprocess.run([LUB, to+'/game/Sfb12.csproj', '--virtual', '--backend', backend, '--mount', f'cs-lib={to}/cs-lib', '--', f'mode={mode}'], input=json.dumps({'cmd':'run','frames':30,'capture':png})+'\n{"cmd":"quit"}\n', capture_output=True, text=True, env=env, timeout=120)
    if not os.path.exists(png): raise SystemExit(said.stderr[-1500:])
    return np.asarray(Image.open(png).convert('RGB')).astype(int)
slang=stopped(BASE, 'slang', SLANG, lambda t: f'copy.Draw(Gfx.MainTex, [new Binding("scene", {t})]);')
cs=stopped(REPO, 'cs', CS, lambda t: f'Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Effects.Copy({t}, uv)));')
names={1:'ssao',2:'fog',3:'bloom',4:'outline',5:'water',6:'depth of field'}
for backend in os.environ.get('BACKENDS','vulkan:lavapipe').split(','):
    for stop in range(1,7):
        x=draw(slang,'slang',10+stop,backend); y=draw(cs,'cs',10+stop,backend); d=np.abs(x-y).max(axis=2)
        print(f'{backend:16s} after {names[stop]:15s} {(d==0).sum():8d} equal, {(d==1).sum():6d} off by 1, {(d>1).sum():6d} by more (most {d.max():3d})', flush=True)
