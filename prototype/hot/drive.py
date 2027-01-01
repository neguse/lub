# Throwaway. Drives one lub through its standard input: saves files of a copy of a game, runs frame by frame, and times each frame from outside.
# BACKEND is the backend of lub (vulkan without it). Beside each time stands what lub itself says it took to make the shaders of the edit.
import json, os, re, shutil, subprocess, sys, time, statistics as st
S=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LUB=os.environ.get('LUB', os.path.dirname(S)+'/build-release-linux/lub')
for d in ('/hot/run','/hot/out','/sdf/out'): os.makedirs(S+d, exist_ok=True)
class Game:
    def __init__(self, source, name, *switches, files=None):
        self.dir=f'{S}/hot/run/{name}-{os.getpid()}-{time.time_ns()%10**9}'; shutil.copytree(source, self.dir)
        home=S+'/hot/home'; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home, MESA_SHADER_CACHE_DISABLE='true')
        self.err=open(self.dir+'/stderr.txt','w'); project=[f for f in os.listdir(self.dir) if f.endswith('.csproj')][0]
        self.p=subprocess.Popen([*os.environ.get('UNDER','').split(), LUB, f'{self.dir}/{project}', '--virtual', *([] if '--backend' in switches else ['--backend', os.environ.get('BACKEND', 'vulkan')]), *switches], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=self.err, text=True, env=env, bufsize=1)
        self.events=[]
    def ask(self, **c):
        self.p.stdin.write(json.dumps(c)+'\n'); self.p.stdin.flush()
        while True:
            line=self.p.stdout.readline()
            if not line: raise SystemExit('lub ended: '+open(self.dir+'/stderr.txt').read()[-2000:])
            a=json.loads(line)
            if 'event' in a: self.events.append(a); continue
            return a
    def run(self, n=1, **more): return self.ask(cmd='run', frames=n, **more)
    def frame(self):
        t=time.perf_counter(); self.run(1); return (time.perf_counter()-t)*1000
    def edit(self, file, old, new):
        p=f'{self.dir}/{file}'; s=open(p).read(); assert old in s, (file, old); t=p+'.new'; open(t,'w').write(s.replace(old,new)); os.replace(t,p)
    def log(self): self.err.flush(); return open(self.dir+'/stderr.txt').read()
    def end(self): self.ask(cmd='quit'); self.p.wait()
def show(name, l, unit='edits'): l=sorted(l); print(f'{name:58s} {st.median(l):7.1f} ms  ({l[0]:.1f} to {l[-1]:.1f}, {len(l)} {unit})', flush=True)
class Edits:
    def __init__(self, g): self.g=g; self.last={}
    def swap(self, file, key, new):  # puts a new text in the place of the last one
        old=self.last.get((file,key),key); self.g.edit(file, old, new); self.last[(file,key)]=new
    def time(self, name, change, n=12, cs=True):
        out=[]; ends=set(); made=[]
        for i in range(n):
            read=len(self.g.log()); change(i); t=time.perf_counter()
            if cs: a=self.g.ask(cmd='wait', timeout=10, **{'for':'reload'}); ends.add(a.get('reload'))
            self.g.run(1); out.append((time.perf_counter()-t)*1000); [self.g.frame() for _ in range(5)]
            made.append([float(ms) for ms in re.findall(r'times: shader ([0-9.]+) ms', self.g.log()[read:])])
        show(name, out)
        print(f'    lub made {st.median(len(m) for m in made):.0f} shaders for an edit, in {st.median(sum(m) for m in made):.1f} ms ({min(sum(m) for m in made):.1f} to {max(sum(m) for m in made):.1f})', flush=True)
        if ends - {'applied'}: print('   ', ends)
        return out
