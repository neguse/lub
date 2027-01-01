# Throwaway. words_cpu.py <words> [switches]: every word by ray marching on the GPU against the same function on the CPU, pixel by pixel.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
W=sys.argv.pop(1); O=S+'/sdf/out'; g=Game(S+'/sdf/'+W,W,*sys.argv[1:]); g.run(56, capture=O+'/'+W+'.png')
errors=[e for e in g.events if e.get('event')=='error'][:3]
r=g.ask(cmd='set',path='game(Words).isMesh',value=True) if False else None
g.end(); p=np.asarray(Image.open(O+'/'+W+'.png').convert('RGB')).astype(int)
by={}
for e in g.events:
    t=e.get('text','').split()
    if len(t) in (4,6): by.setdefault(t[0],[]).append((int(t[1]),int(t[2]),None if t[3]=='none' else [float(v) for v in t[3:6]]))
total=bad=hits=0; lines=[]
for n,l in by.items():
    wrong=[]; h=0
    for x,y,c in l:
        have=p[y,x]; want=np.array([255,0,255]) if c is None else np.floor(np.clip(c,0,1)*255+0.5).astype(int); h+=c is not None
        d=int(abs(have-want).max())
        if d>2: wrong.append((x,y,d,'gpu none' if tuple(have)==(255,0,255) else 'cpu none' if c is None else 'color'))
    total+=len(l); bad+=len(wrong); hits+=h
    if wrong: lines.append(f'  {n}: {len(wrong)} of {len(l)} differ, {wrong[:3]}')
print(f'{len(by)} words, {total} pixels asked, {hits} on a shape, {bad} differ by more than 2 of 255'); print('\n'.join(lines)); print(errors)
print([x for x in g.log().split('\n') if 'error' in x.lower()][:3])
