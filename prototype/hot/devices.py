# Throwaway. The melted game on other devices and through SDL_GPU: a picture, then two saves, and the picture after each against a fresh start on the same device.
import sys, os, concurrent.futures as cf; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
pic=lambda p: np.asarray(Image.open(p).convert('RGB')).astype(int)
def one(backend):
    name=backend.replace(':','-'); O=S+f'/hot/out/device-{name}'; g=Game(S+'/hot/melted',f'dev-{name}','--backend',backend); g.run(20,capture=O+'.png'); out=[]
    for i,(a,b) in enumerate((('* 0.6f;','* 0.9f;'),('spot.Paint.B * blue + glint','spot.Paint.B * blue + Math.Sqrt(glint)'))):
        g.edit('Harbor.cs',a,b); r=g.ask(cmd='wait',timeout=30,**{'for':'reload'}); g.run(1,capture=O+f'.{i}.png'); src=g.dir+f'-fresh{i}'; os.makedirs(src); [shutil.copy(g.dir+'/'+f,src) for f in ('Harbor.cs','Harbor.csproj')]
        h=Game(src,'devf','--backend',backend); h.run(21+i,capture=O+f'.{i}.fresh.png'); h.end(); out.append((r.get('reload'),int((pic(O+f'.{i}.png')!=pic(O+f'.{i}.fresh.png')).any(2).sum())))
    t=Game(S+'/hot/today',f'devt-{name}','--backend',backend); t.run(20,capture=O+'.today.png'); t.end(); d=np.abs(pic(O+'.png')-pic(O+'.today.png')).max(2)
    adapter=[l for l in g.log().split('\n') if 'adapter' in l or 'device' in l.lower()][:1]; res=f"{backend:18s} saves {out}; against the Slang version: {int((d==0).sum())} equal, {int((d==1).sum())} off by 1, {int((d>1).sum())} more; stopped {len([e for e in g.events if e.get('event')=='error'])}  {adapter}"; g.end(); return res
with cf.ThreadPoolExecutor(2) as ex:
    for l in ex.map(one, sys.argv[1:]): print(l, flush=True)
