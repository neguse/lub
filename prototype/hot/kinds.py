# Throwaway. Each kind of edit in the melted game: saves it while the game runs, and compares the next frame with a game that had the edited source from the start.
import sys, os, concurrent.futures as cf; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
F='Harbor.cs'; O=S+'/hot/out'
EDITS={
 'number of the pixels':[('* 0.6f;','* 0.9f;')],
 'the sea, for CPU and GPU':[('size = 0.35f','size = 0.6f')],
 'a new value for the pixels':[('    float time = 0;','    float time = 0;\n    float fog = 0.02f;'),('return new Color(spot.Paint.R * red + glint, spot.Paint.G * green + glint, spot.Paint.B * blue + glint);','var clear = Math.Exp(-fog * camera.Eye.Distance(spot.At));\n        return new Color((spot.Paint.R * red + glint) * clear, (spot.Paint.G * green + glint) * clear, (spot.Paint.B * blue + glint) * clear);')],
 'a new field of a boat':[('    public float Height = 0;','    public float Height = 0;\n    public float Load = 1.5f;'),('var scale = new Vec3(0.9f,','var scale = new Vec3(0.9f * boat.Load,')],
 'a new part from corner to pixel':[('record struct Spot(Vec3 At, Vec3 Normal, Color Paint);','record struct Spot(Vec3 At, Vec3 Normal, Color Paint, float Foam);'),('new Color(0.05f, 0.25f, 0.33f)));','new Color(0.05f, 0.25f, 0.33f), Math.Max(at.Y, 0)));'),('pose.Turn(normal), boat.Paint));','pose.Turn(normal), boat.Paint, 0));'),('* 0.6f;','* 0.6f + spot.Foam * 0.5f;')],
 'pixels that are left out':[('        var normal = spot.Normal.Normalize();\n','        if (spot.At.X * spot.At.X + spot.At.Z * spot.At.Z < 4) return null;\n        var normal = spot.Normal.Normalize();\n')],
 'a third draw':[('        Gfx.EndPass();','        Gpu.Draw(36, (i, k) => Buoy(i, lamps[k], camera.ViewProjection()), spot => Shade(spot, 30), new DrawOptions { }, many: lamps.Count);\n        Gfx.EndPass();'),('    /// Sun, lamps and a shine.','    Corner<Spot> Buoy(int i, Lamp lamp, Mat4 view)\n    {\n        var normal = Sides[i / 6];\n        var (x, y) = Turn(i % 6);\n        var across = new Vec3(normal.Y, normal.Z, normal.X);\n        var at = lamp.At + (normal + across * (x * 2 - 1) + normal.Cross(across) * (y * 2 - 1)) * 0.2f;\n        return new Corner<Spot>(view * Vec4.FromVec3(at, 1), new Spot(at, normal, lamp.Light));\n    }\n\n    /// Sun, lamps and a shine.')],
}
def picture(p): return np.asarray(Image.open(p).convert('RGB')).astype(int)
def text(g,p): a=g.ask(cmd='inspect',path=p); return [n['text'] for n in a.get('nodes',[])]
def one(k):
    name=k.replace(' ','_').replace(',',''); g=Game(S+'/hot/melted','kind'); g.run(60, capture=f'{O}/{name}.before.png')
    state=[text(g,p) for p in ('','game(Harbor).boats[3]')]
    s=open(f'{g.dir}/{F}').read()
    for a,b in EDITS[k]: assert a in s, a; s=s.replace(a,b)
    open(f'{g.dir}/{F}.new','w').write(s); os.replace(f'{g.dir}/{F}.new',f'{g.dir}/{F}'); t=time.perf_counter(); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(1); ms=(time.perf_counter()-t)*1000
    g.run(1, capture=f'{O}/{name}.hot.png'); after=[text(g,p) for p in ('','game(Harbor).boats[3]')]
    src=g.dir+'-fresh'; os.makedirs(src); shutil.copy(g.dir+'/Harbor.csproj',src); open(f'{src}/{F}','w').write(s); h=Game(src,'fresh'); h.run(62, capture=f'{O}/{name}.fresh.png'); fresh=[text(h,p) for p in ('','game(Harbor).boats[3]')]
    b,x,y=[picture(f'{O}/{name}.{w}.png') for w in ('before','hot','fresh')]; bad=[e for e in g.events+h.events if e.get('event')=='error']
    out=f"{k:34s} {r.get('reload'):9s} {ms:6.1f} ms   pixels that differ from a fresh start: {int((x!=y).any(2).sum()):6d}   from the frame before the save: {int((b!=x).any(2).sum()):6d}   state {'as in the fresh start' if after==fresh and len(str(after))>40 else 'OTHER'} {str(state)[:60]} -> {str(after)[:60]}" + (f' ERRORS {bad[0]}' if bad else ''); g.end(); h.end(); return out
with cf.ThreadPoolExecutor(3) as ex:
    for line in ex.map(one, EDITS): print(line, flush=True)
