# Throwaway. soak.py <seed> <saves>: the sea monster under random saves. The first picture after every save has to be the one of a game that starts fresh with that source, and the boats (CPU) have to be where they are in it.
import sys, os, random, concurrent.futures as cf; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
seed=int(sys.argv[1]); steps=int(sys.argv[2]); O=S+f'/sdf/out/soak{seed}'; os.makedirs(O, exist_ok=True); random.seed(seed)
SRC=open(S+'/sdf/march-list/Harbor.cs').read()
# The boats do not ask here, so that the state does not depend on when a save came; what the CPU answers is read apart (the number `asked`)
i=SRC.index('        var at = new Vec3(At.X, 0, At.Y);'); j=SRC.index('        Height = Sea.Height(At, time);',i); SRC=SRC[:i]+SRC[j:]
SRC=SRC.replace('    float time = 0;','    float time = 0;\n    float asked = 0;',1).replace('        time += dt;\n','        time += dt;\n        asked = Umibozu.At(new SdfPoint(new Vec3(1, 3, 3.2f)), time).Distance;\n',1)
assert 'asked =' in SRC
T={
 'head':[('.Sphere(1.0f);','.Sphere(1.3f);')],
 'arms':[('0.45f, 0.2f);\n        var right','0.6f, 0.3f);\n        var right')],
 'sway':[('* 0.35f;\n        var here','* 0.6f;\n        var here')],
 'horn':[('.Smin(right, 0.5f)','.Smin(right, 0.5f).Smin(here.Move(new Vec3(sway, 3.9f, 0)).Sphere(0.3f), 0.2f)')],
 'pipe':[('.Paint(Color.Hex(0x24384A))','.Pipe(here.Move(new Vec3(0, 2, 0)).Box(new Vec3(3, 0.05f, 3)), 0.1f).Paint(Color.Hex(0x24384A))')],
 'twist':[('var body = here.','var body = here.Twist(0.5f).')],
 'rough':[('.Union(eyes','.Round(0.02f).Union(eyes')],
 'color':[('Color.Hex(0xF5D76E)','Color.Hex(0xE02020)')],
 'foam':[('1 - gap * 2.5f','1 - gap * 1.5f')],
 'cut':[('return body.Smin(head, 0.8f)','return body.Smin(head, 0.8f).Subtract(here.Move(new Vec3(0, 1.4f, -1.4f)).Sphere(0.7f))')],
 'part':[('static class Umibozu\n{','static class Umibozu\n{\n    static SdfSurface Crown(SdfPoint p) => p.PolarRepeat(5).Move(new Vec3(0.6f, 0, 0)).Capsule(Vec3.Zero, new Vec3(0, 0.6f, 0), 0.08f);\n'),('.Smin(left, 0.5f)','.Smin(left, 0.5f).Union(Crown(here.Move(new Vec3(sway, 3.6f, 0))))')],
}
def text(on, bad):
    s=SRC
    for k in T:
        if k in on:
            for a,b in T[k]: assert s.count(a)==1,(k,a,s.count(a)); s=s.replace(a,b)
    return s.replace('var foam = ','var foam = nothing + ') if bad else s
def picture(p): return np.asarray(Image.open(p).convert('RGB')).astype(int)
def asked(g):
    two=[n['text'] for n in g.ask(cmd='inspect',path='game(Harbor)')['nodes']][:2]; assert len(two)==2 and all('.' in x or x.lstrip('-').isdigit() for x in two),two; return two
def game(s,name):
    d=f'{S}/hot/run/{name}-{os.getpid()}-src'; shutil.rmtree(d,ignore_errors=True); os.makedirs(d); shutil.copy(S+'/sdf/march/Harbor.csproj',d); open(d+'/Harbor.cs','w').write(s); return Game(d,name)
g=game(SRC,f'soak4-{seed}'); g.run(20); on=set(); frame=20; rows=[]; failed=0
def put(s): open(g.dir+'/Harbor.cs.new','w').write(s); os.replace(g.dir+'/Harbor.cs.new',g.dir+'/Harbor.cs')
for i in range(steps):
    if random.random()<0.25:
        put(text(on,True)); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); assert r['reload']=='build_failed',r; failed+=1; g.run(1); frame+=1
    for k in random.sample(list(T),random.choice([1,1,2])): on^={k}
    s=text(on,False); put(s); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(1,capture=f'{O}/{i}.hot.png'); frame+=1
    rows.append((i,s,frame,sorted(on),r.get('reload'),asked(g)))
bad=[e for e in g.events if e.get('event')=='error']; g.end()
def fresh(row):
    i,s,frame,on,r,a=row; h=game(s,f'soak4fresh{seed}-{i}'); h.run(frame,capture=f'{O}/{i}.fresh.png'); b=asked(h); h.end()
    return i,on,r,int((picture(f'{O}/{i}.hot.png')!=picture(f'{O}/{i}.fresh.png')).any(2).sum()),a==b,a
with cf.ThreadPoolExecutor(3) as ex: out=list(ex.map(fresh,rows))
wrong=[o for o in out if o[2]!='applied' or o[3] or not o[4]]
seen=len({picture(f'{O}/{i}.hot.png').tobytes() for i in range(steps)})
print(('FAILED ' if bad or wrong else 'ok ')+f'seed {seed}: {steps} saves ({failed} mistakes in between), {len(out)-len(wrong)} give the picture and the CPU answer of a fresh start; {seen} different pictures, {len({str(o[5]) for o in out})} different answers; frames that stopped {len(bad)}'); [print('  ',w) for w in wrong[:6]]
