# Throwaway. compare.py [frames] [name...]: draws the programs whose shaders became C# as they are in BASE (in Slang) and as they are in the
# checkout, each with its own cs-lib and by the same lub, and counts the pixels that differ. LUB names another lub, BACKENDS other backends (separated by commas), ORDER=slang leaves the
# matrix products of BASE and the numbers of the checkout as they are.
import os, re, subprocess, sys, json, glob, shutil
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image
BASE='67bb8ddd'
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; OUT=HERE+'/out'
BACKENDS=os.environ.get('BACKENDS','vulkan:lavapipe,vulkan').split(',')
PROGRAMS=['samples/26_renderer3d','samples/18_coin_pusher','samples/19_sdf','samples/22_tonton','samples/23_crane_game','samples/24_baseball','samples/25_bowling',
          'tests/cs/TestRenderer3dViewportDraw.csproj',
          # The words after -- go to the game
          'samples/12_sfb', 'samples/12_sfb -- gltf', 'samples/12_sfb -- spin', 'samples/12_sfb -- nowater mode=6', 'samples/12_sfb -- mode=7', 'samples/12_sfb -- mode=8',
          'samples/12_sfb -- mode=1', 'samples/12_sfb -- mode=2', 'samples/12_sfb -- mode=3', 'samples/12_sfb -- mode=4', 'samples/12_sfb -- mode=5']
def path(p): return p.split(' -- ')[0]
def words(p): return ['--', *p.split(' -- ')[1].split()] if ' -- ' in p else []
def project(p, root): return root+'/'+path(p) if path(p).endswith('.csproj') else glob.glob(f'{root}/{path(p)}/*.csproj')[0]
def name(p): return '-'.join([os.path.basename(path(p)).replace('.csproj',''), *words(p)[1:]]).replace('=','')
def draw(p, root, tag, backend, frames):
    png=f'{OUT}/{name(p)}-{backend.replace(":","-")}-{tag}.png'
    if os.path.exists(png): os.remove(png)
    home=RUN+'/home'; env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
    said=subprocess.run([LUB, project(p, root), '--virtual', '--backend', backend, '--mount', 'cs-lib='+root+'/cs-lib', *words(p)], input=json.dumps({'cmd':'run','frames':frames,'capture':png})+'\n{"cmd":"quit"}\n',
                        capture_output=True, text=True, env=env, timeout=120)
    errors=[l for l in said.stderr.split('\n') if 'error' in l.lower()][:2]
    return png if os.path.exists(png) else None, errors
def differ(a, b):
    x=np.asarray(Image.open(a).convert('RGB')).astype(int); y=np.asarray(Image.open(b).convert('RGB')).astype(int)
    if x.shape!=y.shape: return f'sizes {x.shape} and {y.shape}'
    d=np.abs(x-y).max(axis=2); n=d.size
    return f'{(d==0).sum():8d} equal, {(d==1).sum():6d} off by 1, {(d>1).sum():6d} by more (most {d.max():3d}) of {n}; colors in the picture {len(np.unique(y.reshape(-1,3),axis=0))}'
# Slang leaves the order in which a matrix times a vector is added up to the driver. Where two faces lie in one plane, the last bit of the depth decides
# which one shows, so the pictures differ there for no other reason. This writes the products of BASE in the order of `Mat4 * Vec4`.
ROWS="""
        float4 rows(float4x4 m, float4 v) {
          return float4(m[0][0] * v.x + m[0][1] * v.y + m[0][2] * v.z + m[0][3] * v.w,
                        m[1][0] * v.x + m[1][1] * v.y + m[1][2] * v.z + m[1][3] * v.w,
                        m[2][0] * v.x + m[2][1] * v.y + m[2][2] * v.z + m[2][3] * v.w,
                        m[3][0] * v.x + m[3][1] * v.y + m[3][2] * v.z + m[3][3] * v.w);
        }
        float3 rows3(float4x4 m, float3 v) {
          return float3(m[0][0] * v.x + m[0][1] * v.y + m[0][2] * v.z,
                        m[1][0] * v.x + m[1][1] * v.y + m[1][2] * v.z,
                        m[2][0] * v.x + m[2][1] * v.y + m[2][2] * v.z);
        }
"""
# `Vec3.Normalize` multiplies by one over the length, on the CPU as well, where it makes the matrices that the shaders get. BASE gets the Math.cs of the
# checkout, and its shaders the same arithmetic in the place of normalize.
UNIT="""
        float3 unit(float3 v) {
          float squared = v.x * v.x + v.y * v.y + v.z * v.z;
          return v * (squared > 0.0 ? 1.0 / sqrt(squared) : 0.0);
        }
"""
def in_rows(base):
    to=base+'-rows'; shutil.rmtree(to, ignore_errors=True); shutil.copytree(base, to)
    # The shaders of Renderer3d, and those that the samples bring
    for p in [to+'/cs-lib/lubx/Renderer3dShaders.cs', to+'/samples/25_bowling/Surface.cs', *glob.glob(to+'/samples/12_sfb/data/*.vs.slang')]:
        s=open(p).read(); s=re.sub(r'mul\(\(float3x3\)([\w.\[\]]+), ', r'rows3(\1, ', s)
        s=s.replace('mul(','rows('); mark='StructuredBuffer<V> verts;\n'
        assert mark in s and 'float3x3' not in s, p; s=s.replace(mark, mark+ROWS); open(p,'w').write(s)
    # A number that looks like chance makes much of the last bit of what goes into it, so its dot is written out in the order of `Vec3.Dot` as well
    for p in [to+'/samples/12_sfb/data/12_ssao.fs.slang', to+'/samples/12_sfb/data/12_grade.fs.slang']:
        s=open(p).read(); chance='p3 += dot(p3, p3.yzx + 33.33);'
        assert chance in s, p; open(p,'w').write(s.replace(chance, 'p3 += p3.x * (p3.y + 33.33) + p3.y * (p3.z + 33.33) + p3.z * (p3.x + 33.33);'))
    shutil.copy(REPO+'/cs-lib/lub/Math.cs', to+'/cs-lib/lub/Math.cs')
    for p in [to+'/cs-lib/lubx/Renderer3dShaders.cs', to+'/samples/25_bowling/Surface.cs', *glob.glob(to+'/samples/12_sfb/data/*.slang')]:
        s=open(p).read()
        if 'normalize(' not in s: continue
        s=s.replace('normalize(', 'unit(')
        # Slang finds a function that stands behind its use
        if p.endswith('.slang'): s+=UNIT
        else: s=re.sub(r'"""\n(.*?)\n([ \t]*)"""', lambda m: '"""\n'+m.group(1)+(UNIT.rstrip('\n') if 'unit(' in m.group(1) else '')+'\n'+m.group(2)+'"""', s, flags=re.S)
        open(p,'w').write(s)
    return to
# The driver multiplies the constants of a shader with each other before it runs: (x * 1920) * 0.1031 becomes x * 197.952. The numbers of the C# go to the
# GPU as values, so there it calculates in the order that is written. A number that looks like chance makes much of that last bit, and the SSAO of
# 12_sfb turns its 24 places by one. This writes the C# of a copy of that sample as the driver folds the Slang.
FOLDS=[('var turn = Chance(uv * new Vec2(1920, 1080)) * 6.2831853f;', 'var turn = Folded(uv) * 6.2831853f;'),
       ('    // Where a place of the view is in a picture of the scene.', """    static float Folded(Vec2 uv)
    {
        var p = new Vec3(Frac(uv.X * (1920 * 0.1031f)), Frac(uv.Y * (1080 * 0.1031f)), Frac(uv.X * (1920 * 0.1031f)));
        p = p + Vec3.Splat(p.Dot(new Vec3(p.Y + 33.33f, p.Z + 33.33f, p.X + 33.33f)));
        return Frac((p.X + p.Y) * p.Z);
    }

    // Where a place of the view is in a picture of the scene.""")]
def folded(root):
    to=RUN+'/cs-folded'; shutil.rmtree(to, ignore_errors=True); os.makedirs(to+'/samples'); shutil.copytree(root+'/samples/12_sfb', to+'/samples/12_sfb'); os.symlink(root+'/cs-lib', to+'/cs-lib')
    p=to+'/samples/12_sfb/Effects.cs'; s=open(p).read()
    for a,b in FOLDS: assert s.count(a)==1, a; s=s.replace(a,b)
    open(p,'w').write(s); return to
def main():
    args=sys.argv[1:]; frames=int(args.pop(0)) if args and args[0].isdigit() else 30
    programs=[p for p in PROGRAMS if not args or any(a in p for a in args)]
    os.makedirs(RUN+'/home', exist_ok=True); os.makedirs(OUT, exist_ok=True); base=f'{RUN}/base-{BASE}'
    if not os.path.isdir(base):
        os.makedirs(base); subprocess.run(f'git -C {REPO} archive {BASE} cs-lib tests/cs {" ".join(sorted({path(p) for p in PROGRAMS if not path(p).endswith(".csproj")}))} | tar -x -C {base}', shell=True, check=True)
    if os.environ.get('ORDER','rows')=='rows': base=in_rows(base)
    jobs=[(p,b) for p in programs for b in BACKENDS]; same=folded(REPO) if os.environ.get('ORDER')!='slang' else REPO
    def one(job):
        p,b=job; old,e1=draw(p, base, 'slang', b, frames); new,e2=draw(p, same if '12_sfb' in p else REPO, 'cs', b, frames)
        if not old or not new: return f'{name(p):32s} {b:16s} NO PICTURE ({"slang" if not old else "cs"}) {(e1 if not old else e2)}'
        return f'{name(p):32s} {b:16s} {differ(old,new)}' + (f'  errors: {e2}' if e2 else '')
    with ThreadPoolExecutor(4) as pool:
        for line in pool.map(one, jobs): print(line, flush=True)
if __name__=="__main__": main()
