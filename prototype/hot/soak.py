# Throwaway. One game that never ends, and a long row of random saves: every time the first picture after the save has to be the one of a game that starts fresh with that source.
import sys, os, random, concurrent.futures as cf; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
seed=int(sys.argv[1]); steps=int(sys.argv[2]); O=S+f'/hot/out/soak{seed}'; os.makedirs(O, exist_ok=True); random.seed(seed)
SRC=open(S+'/hot/melted/Harbor.cs').read()
T={
 'shine':[('* 0.6f;','* 0.9f;')],
 'sea':[('size = 0.35f','size = 0.6f')],
 'fog':[('    float time = 0;','    float time = 0;\n    float fog = 0.02f;'),('return new Color(spot.Paint.R * red + glint, spot.Paint.G * green + glint, spot.Paint.B * blue + glint);','var clear = Math.Exp(-fog * camera.Eye.Distance(spot.At));\n        return new Color((spot.Paint.R * red + glint) * clear, (spot.Paint.G * green + glint) * clear, (spot.Paint.B * blue + glint) * clear);')],
 'field':[('    public float Height = 0;','    public float Height = 0;\n    public float Load = 1.5f;'),('var scale = new Vec3(0.9f,','var scale = new Vec3(0.9f * boat.Load,')],
 'part':[('record struct Spot(Vec3 At, Vec3 Normal, Color Paint);','record struct Spot(Vec3 At, Vec3 Normal, Color Paint, float Foam);'),('new Color(0.05f, 0.25f, 0.33f)));','new Color(0.05f, 0.25f, 0.33f), Math.Max(at.Y, 0)));'),('pose.Turn(normal), boat.Paint));','pose.Turn(normal), boat.Paint, 0));'),('var glint = ','var glint = spot.Foam * 0.5f + ')],
 'hole':[('        var normal = spot.Normal.Normalize();\n','        if (spot.At.X * spot.At.X + spot.At.Z * spot.At.Z < 4) return null;\n        var normal = spot.Normal.Normalize();\n')],
 'moved':[('        Gpu.Draw(Side','        // a line more\n\n        Gpu.Draw(Side')],
 'number and move':[('* 0.8f + 0.2f;','* 0.75f + 0.25f; // a longer line'),('* 6 / (1 +','* 7.5f / (1 +')],
 'one':[('size *= 0.5f;','size *= 1f;')],
 'top':[('record struct Spot','// a line more\nrecord struct Spot')],
}
def text(on, bad):
    s=SRC
    for k in T:
        if k in on:
            for a,b in T[k]: assert a in s,(k,a); s=s.replace(a,b)
    return s.replace('var glint = ','time += 1;\n        var glint = ') if bad else s
def picture(p): return np.asarray(Image.open(p).convert('RGB')).astype(int)
g=Game(S+'/hot/melted',f'soak{seed}'); g.run(20); on=set(); frame=20; rows=[]; times=[]
def put(s): open(g.dir+'/Harbor.cs.new','w').write(s); os.replace(g.dir+'/Harbor.cs.new',g.dir+'/Harbor.cs')
for i in range(steps):
    if random.random()<0.25: put(text(on,True)); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); assert r['reload']=='build_failed',r; g.run(1); frame+=1
    for k in random.sample(list(T),random.choice([1,1,2,3])): on^={k}
    s=text(on,False); put(s); t=time.perf_counter(); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(1,capture=f'{O}/{i}.hot.png'); frame+=1  # the first picture after the save
    rows.append((i,s,frame,sorted(on),r.get('reload'),[n['text'] for n in g.ask(cmd='inspect',path='game(Harbor).time')['nodes']]))
bad=[e for e in g.events if e.get('event')=='error']; log=g.log(); g.end()
def fresh(row):
    i,s,frame,on,r,state=row; d=f'{S}/hot/run/soak{seed}-{os.getpid()}-src{i}'; os.makedirs(d); shutil.copy(S+'/hot/melted/Harbor.csproj',d); open(d+'/Harbor.cs','w').write(s)
    h=Game(d,f'soakfresh{seed}'); h.run(frame,capture=f'{O}/{i}.fresh.png'); h.end(); n=int((picture(f'{O}/{i}.hot.png')!=picture(f'{O}/{i}.fresh.png')).any(2).sum()); return i,on,r,n
with cf.ThreadPoolExecutor(4) as ex: out=list(ex.map(fresh,rows))
wrong=[o for o in out if o[2]!='applied' or o[3]]; print(('FAILED ' if bad or wrong else 'ok ')+f'seed {seed}: {steps} saves, {len(out)-len(wrong)} give the picture of a fresh start; frames that stopped {len(bad)}; built from anew {log.count("again, because")}'); [print('  ',w) for w in wrong[:8]]
