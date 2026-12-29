# Throwaway. probe.py <text for Slang> <text for C#>: puts a line behind the one that makes the chance of the SSAO, in the copies that stops.py made, and
# compares the pictures after that pass. So one sees up to where the two calculate the same.
import os, sys, subprocess, json
import numpy as np
from PIL import Image
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE)); RUN=HERE+'/run'; OUT=HERE+'/out'
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub')
def put(path, after, line, original):
    s=open(original).read(); assert s.count(after)==1, (path, after); open(path,'w').write(s.replace(after, after+'\n'+line))
def draw(to, tag, backend):
    png=f'{OUT}/probe-{backend.replace(":","-")}-{tag}.png'
    home=RUN+'/home'; env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
    said=subprocess.run([LUB, to+'/game/Sfb12.csproj', '--virtual', '--backend', backend, '--mount', f'cs-lib={to}/cs-lib', '--', 'mode=11'], input=json.dumps({'cmd':'run','frames':30,'capture':png})+'\n{"cmd":"quit"}\n', capture_output=True, text=True, env=env, timeout=120)
    if not os.path.exists(png): raise SystemExit(said.stderr[-1500:])
    return np.asarray(Image.open(png).convert('RGB')).astype(int)
put(RUN+'/stops-slang/game/data/12_ssao.fs.slang', '  float rnd = hash12(i.uv * float2(1920.0, 1080.0)) * 6.2831853;', sys.argv[1], RUN+'/base-67bb8ddd-rows/samples/12_sfb/data/12_ssao.fs.slang')
put(RUN+'/stops-cs/game/Effects.cs', '        var turn = Chance(uv * new Vec2(1920, 1080)) * 6.2831853f;', sys.argv[2], REPO+'/samples/12_sfb/Effects.cs')
for backend in os.environ.get('BACKENDS','vulkan:lavapipe').split(','):
    x=draw(RUN+'/stops-slang','slang',backend); y=draw(RUN+'/stops-cs','cs',backend); d=np.abs(x-y).max(axis=2)
    print(f'{backend:16s} {(d==0).sum():8d} equal, {(d==1).sum():6d} off by 1, {(d>1).sum():6d} by more (most {d.max():3d}); differing per channel {[(np.abs(x-y)[:,:,c]>0).sum() for c in range(3)]}', flush=True)
