# Throwaway. compare.py [frames] [name...]: draws the programs that use Renderer3d with the cs-lib of BASE (Renderer3d in Slang) and with the cs-lib of
# the checkout, by the same lub, and counts the pixels that differ. LUB names another lub, BACKENDS other backends (separated by commas).
import os, subprocess, sys, json, glob
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image
BASE='67bb8ddd'
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; OUT=HERE+'/out'
BACKENDS=os.environ.get('BACKENDS','vulkan:lavapipe,vulkan').split(',')
PROGRAMS=['samples/26_renderer3d','samples/18_coin_pusher','samples/19_sdf','samples/22_tonton','samples/23_crane_game','samples/24_baseball','samples/25_bowling',
          'tests/cs/TestRenderer3dViewportDraw.csproj']
def project(p): return REPO+'/'+p if p.endswith('.csproj') else glob.glob(f'{REPO}/{p}/*.csproj')[0]
def name(p): return os.path.basename(p).replace('.csproj','')
def draw(p, lib, tag, backend, frames):
    png=f'{OUT}/{name(p)}-{backend.replace(":","-")}-{tag}.png'
    if os.path.exists(png): os.remove(png)
    home=RUN+'/home'; env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
    said=subprocess.run([LUB, project(p), '--virtual', '--backend', backend, '--mount', 'cs-lib='+lib], input=json.dumps({'cmd':'run','frames':frames,'capture':png})+'\n{"cmd":"quit"}\n',
                        capture_output=True, text=True, env=env, timeout=120)
    errors=[l for l in said.stderr.split('\n') if 'error' in l.lower()][:2]
    return png if os.path.exists(png) else None, errors
def differ(a, b):
    x=np.asarray(Image.open(a).convert('RGB')).astype(int); y=np.asarray(Image.open(b).convert('RGB')).astype(int)
    if x.shape!=y.shape: return f'sizes {x.shape} and {y.shape}'
    d=np.abs(x-y).max(axis=2); n=d.size
    return f'{(d==0).sum():8d} equal, {(d==1).sum():6d} off by 1, {(d>1).sum():6d} by more (most {d.max():3d}) of {n}; colors in the picture {len(np.unique(y.reshape(-1,3),axis=0))}'
def main():
    args=sys.argv[1:]; frames=int(args.pop(0)) if args and args[0].isdigit() else 30
    programs=[p for p in PROGRAMS if not args or any(a in p for a in args)]
    os.makedirs(RUN+'/home', exist_ok=True); os.makedirs(OUT, exist_ok=True); base=f'{RUN}/base-{BASE}'
    if not os.path.isdir(base):
        os.makedirs(base); subprocess.run(f'git -C {REPO} archive {BASE} cs-lib | tar -x -C {base}', shell=True, check=True)
    jobs=[(p,b) for p in programs for b in BACKENDS]
    def one(job):
        p,b=job; old,e1=draw(p, base+'/cs-lib', 'slang', b, frames); new,e2=draw(p, REPO+'/cs-lib', 'cs', b, frames)
        if not old or not new: return f'{name(p):32s} {b:16s} NO PICTURE ({"slang" if not old else "cs"}) {(e1 if not old else e2)}'
        return f'{name(p):32s} {b:16s} {differ(old,new)}' + (f'  errors: {e2}' if e2 else '')
    with ThreadPoolExecutor(4) as pool:
        for line in pool.map(one, jobs): print(line, flush=True)
main()
