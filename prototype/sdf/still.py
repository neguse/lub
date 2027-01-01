# Throwaway. still.py: a shape that stands still is calculated once, and again after a save that changes it, and only then. The picture is the one of a fresh start.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
O=S+'/sdf/out/'; src=open(S+'/sdf/still/Sdf19.cs').read()
def pic(p): return np.asarray(Image.open(p).convert('RGB')).astype(int)
def counts(g,n=8):
    k=len(g.events); g.run(n); return [int(e['text'].split()[1]) for e in g.events[k:] if 'calculated' in str(e.get('text',''))]
g=Game(S+'/sdf/still','still'); print('from the start:',counts(g)); s=src
for name,a,b in [('a number of the shape','.Sphere(0.46f)','.Sphere(0.53f)'),('a number that only the CPU has','Mat4.RotateY(0.3f)','Mat4.RotateY(0.5f)'),('a new part','.Smin(right, 0.10f)','.Smin(right, 0.10f).Smin(p.Move(new Vec3(0, 0.95f, 0)).Sphere(0.2f), 0.05f)'),('a number of the new part','.Sphere(0.2f), 0.05f)','.Sphere(0.27f), 0.05f)'),('back to the first head','.Sphere(0.53f)','.Sphere(0.46f)')]:
    assert s.count(a)==1,a; s=s.replace(a,b); p=g.dir+'/Sdf19.cs'; open(p+'.new','w').write(s); os.replace(p+'.new',p); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(1,capture=O+'still-hot.png'); c=counts(g)
    d=f'{S}/hot/run/still-src-{time.time_ns()}'; shutil.copytree(S+'/sdf/still',d); open(d+'/Sdf19.cs','w').write(s); h=Game(d,'still-fresh'); h.run(3,capture=O+'still-fresh.png'); h.end()
    print(f"{name}: {r['reload']}, calculated in the frames after it {c}, pixels that differ from a fresh start {int((pic(O+'still-hot.png')!=pic(O+'still-fresh.png')).any(2).sum())}")
print([e for e in g.events if e.get('event')=='error'][:2]); g.end()
