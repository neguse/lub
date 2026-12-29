# Throwaway. hot.py [edits]: the time from saving a file until the next frame is drawn, for Renderer3d in Slang (BASE) and in C# (the checkout), the
# two taking turns edit by edit, so that what else the machine does hits both alike. LUB names another lub.
# Every save writes a text that this run has not had before, and the run has a folder of its own for what lub keeps of shaders, so nothing is
# taken from an earlier time.
import json, os, shutil, subprocess, sys, time, statistics as st
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; BASE=RUN+'/base-67bb8ddd'
HOME=f'{RUN}/hot-home-{os.getpid()}'
class Game:
    # A copy of the program and of its cs-lib, so that both can be saved into.
    def __init__(self, root, program, tag):
        self.dir=f'{RUN}/hot-{tag}-{os.getpid()}-{time.time_ns()%10**9}'; os.makedirs(self.dir)
        shutil.copytree(f'{root}/{program}', self.dir+'/game'); shutil.copytree(root+'/cs-lib', self.dir+'/cs-lib')
        home=HOME; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home, MESA_SHADER_CACHE_DISABLE='true')
        self.err=open(self.dir+'/stderr.txt','w'); project=[f for f in os.listdir(self.dir+'/game') if f.endswith('.csproj')][0]
        self.p=subprocess.Popen([LUB, f'{self.dir}/game/{project}', '--virtual', '--backend', 'vulkan', '--mount', f'cs-lib={self.dir}/cs-lib'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=self.err, text=True, env=env)
        self.last={}; self.stopped=0
    def ask(self, **c):
        self.p.stdin.write(json.dumps(c)+'\n'); self.p.stdin.flush()
        while True:
            line=self.p.stdout.readline()
            if not line: raise SystemExit('lub ended: '+open(self.dir+'/stderr.txt').read()[-2000:])
            a=json.loads(line)
            if 'event' in a:
                if a['event']=='error': self.stopped+=1
                continue
            return a
    def run(self, n=1): return self.ask(cmd='run', frames=n)
    # Puts a new text in the place of the last one that was put there.
    def swap(self, file, key, new):
        old=self.last.get((file,key),key); p=f'{self.dir}/{file}'; s=open(p).read(); assert s.count(old)==1, (file, old, s.count(old))
        t=p+'.new'; open(t,'w').write(s.replace(old,new)); os.replace(t,p); self.last[(file,key)]=new
    # A file of C# is read again by a reload, which is waited for. A shader in a file of its own is read again by the next frame.
    def save(self, file, key, new):
        self.swap(file, key, new); t=time.perf_counter(); how='applied'
        if file.endswith('.cs'): how=self.ask(cmd='wait', timeout=20, **{'for':'reload'}).get('reload')
        self.run(1); ms=(time.perf_counter()-t)*1000
        self.run(5); return ms, how
    def end(self): self.ask(cmd='quit'); self.p.wait(); shutil.rmtree(self.dir)
def show(name, l, said): l=sorted(l); print(f'  {name:8s} {st.median(l):7.1f} ms  ({l[0]:.1f} to {l[-1]:.1f}, {len(l)} edits) {"" if said=={"applied"} else said}', flush=True)
# What is saved: the file, the text that is there, and the texts that take its place by the number of the edit.
CASES=[
  ('12_sfb: a number of an effect', 'samples/12_sfb',
     ('game/data/12_fog.fs.slang', 'FOG_START = 4.0;', lambda i: f'FOG_START = 4.{101+i};'),
     ('game/Effects.cs', 'const float FogStart = 4;', lambda i: f'const float FogStart = 4.{101+i}f;')),
  ('12_sfb: new code in an effect', 'samples/12_sfb',
     ('game/data/12_fog.fs.slang', 'return float4(lerp(c, FOG_COLOR, f), 1.0);', lambda i: f'return float4(lerp(c, FOG_COLOR, f){" + c * 0.01" * (i+1)}, 1.0);'),
     ('game/Effects.cs', 'return Opaque(color.Lerp(FogColor, MathUtil.Saturate((depth - FogStart) / (FogEnd - FogStart))));', lambda i: f'return Opaque(color.Lerp(FogColor, MathUtil.Saturate((depth - FogStart) / (FogEnd - FogStart))){" + color * 0.01f" * (i+1)});')),
  ('12_sfb: a number in the look of the hero', 'samples/12_sfb',
     ('game/data/12_mat.fs.slang', 'cel * 0.85', lambda i: f'cel * 0.85{101+i}'),
     ('game/Effects.cs', 'steps * 0.85f', lambda i: f'steps * 0.85{101+i}f')),
  ('26_renderer3d: a number of the light of Renderer3d', 'samples/26_renderer3d',
     ('cs-lib/lubx/Renderer3dShaders.cs', '32.0f) * (1.0f - rough) * 0.5f', lambda i: f'32.0f) * (1.0f - rough) * 0.5{101+i}f'),
     ('cs-lib/lubx/Renderer3dPasses.cs', '32) * (1 - rough) * 0.5f', lambda i: f'32) * (1 - rough) * 0.5{101+i}f')),
  ('26_renderer3d: new code in the light of Renderer3d', 'samples/26_renderer3d',
     ('cs-lib/lubx/Renderer3dShaders.cs', 'float up = n.y * 0.5f + 0.5f;', lambda i: f'float up = n.y * 0.5f + 0.5f{" + rough * 0.01f" * (i+1)};'),
     ('cs-lib/lubx/Renderer3dPasses.cs', 'var up = n.Y * 0.5f + 0.5f;', lambda i: f'var up = n.Y * 0.5f + 0.5f{" + rough * 0.01f" * (i+1)};')),
  ('26_renderer3d: a number of the tonemap', 'samples/26_renderer3d',
     ('cs-lib/lubx/Renderer3dShaders.cs', 'lum + (o - lum) * 1.28f', lambda i: f'lum + (o - lum) * 1.28{101+i}f'),
     ('cs-lib/lubx/Renderer3dPasses.cs', 'lum + (o - lum) * 1.28f', lambda i: f'lum + (o - lum) * 1.28{101+i}f')),
  ('25_bowling: a number of the look of the game', 'samples/25_bowling',
     ('game/Surface.cs', 'float3(4.8, 3.8, 2.5)', lambda i: f'float3(4.8{101+i}, 3.8, 2.5)'),
     ('game/Surface.cs', 'new Vec3(4.8f, 3.8f, 2.5f)', lambda i: f'new Vec3(4.8{101+i}f, 3.8f, 2.5f)')),
  ('25_bowling: new code in the look of the game', 'samples/25_bowling',
     ('game/Surface.cs', 'float soft = 0.025 + i.mr.y * i.mr.y * 0.65;', lambda i: f'float soft = 0.025 + i.mr.y * i.mr.y * 0.65{" + along * 0.001" * (i+1)};'),
     ('game/Surface.cs', 'var soft = 0.025f + rough * rough * 0.65f;', lambda i: f'var soft = 0.025f + rough * rough * 0.65f{" + along * 0.001f" * (i+1)};')),
]
def main():
    n=int(sys.argv[1]) if len(sys.argv)>1 else 8; only=sys.argv[2:]
    for name, program, slang, cs in CASES:
        if only and not any(o in name for o in only): continue
        print(name, flush=True)
        games={'slang': (Game(BASE, program, 'slang'), slang), 'cs': (Game(REPO, program, 'cs'), cs)}; times={k:[] for k in games}; said={k:set() for k in games}
        for g,_ in games.values(): g.run(40)
        for i in range(n+1):
            for k,(g,(file,key,new)) in games.items():
                ms,how=g.save(file, key, new(i))
                # The first save has what is made only once in it
                if i>0: times[k].append(ms); said[k].add(how)
        for k,(g,_) in games.items():
            show(k, times[k], said[k])
            if g.stopped: print(f'    frames that stopped: {g.stopped}')
            g.end()
main(); shutil.rmtree(HOME, ignore_errors=True)
