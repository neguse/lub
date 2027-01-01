# Throwaway. careful.py <normal dir> <careful dir> [switches]: the same words in full steps and in tiny steps, pixel by pixel.
import sys, os, re; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np, concurrent.futures as cf
from PIL import Image
O=S+'/sdf/out/'
def shot(w):
    g=Game(S+'/sdf/'+w,'careful',*sys.argv[3:]); a=g.run(1,capture=O+w+'.png'); assert a.get('ok'),a; g.end(); return np.asarray(Image.open(O+w+'.png').convert('RGB')).astype(int)
with cf.ThreadPoolExecutor(2) as ex: a,b=ex.map(shot,sys.argv[1:3])
names=re.findall(r'case \d+: Ask\(\d+, "(\w+)"',open(S+'/sdf/'+sys.argv[1]+'/Words.cs').read()); clean=0
non=lambda p:(p==np.array([255,0,255])).all(2)
for k,n in enumerate(names):
    y,x=k//10*120,k%10*128; p,q=a[y:y+120,x:x+128],b[y:y+120,x:x+128]; hole=int((non(p)&~non(q)).sum()); more=int((~non(p)&non(q)).sum()); other=int(((abs(p-q).max(2)>24)&~non(p)&~non(q)).sum()); on=int((~non(q)).sum())
    if hole+more+other>on*0.01: print(f'  {n:20s} of {on:5d} pixels: {hole} are missing, {more} too many, {other} show something else')
    else: clean+=1
print(f'{clean} of {len(names)} words: at least 99% of the pixels are the same')
