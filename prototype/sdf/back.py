# Throwaway. back.py: a state that was kept has to give the pictures that followed it, and a game that begins anew those of its beginning.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
import numpy as np
from PIL import Image
O=S+'/sdf/out/back'; os.makedirs(O,exist_ok=True); g=Game(S+'/sdf/back','back','--mount','games='+S+'/sdf',*sys.argv[1:])
for i in range(72): g.run(1,capture=f'{O}/{i}.png')
g.end(); p=[np.asarray(Image.open(f'{O}/{i}.png').convert('RGB')).astype(int) for i in range(72)]; d=lambda a,b:int((p[a]!=p[b]).any(2).sum())
print([e.get('text',e) for e in g.events if 'error' in str(e)][:3])
print('from one frame to the next:', [d(i,i+1) for i in (0,20,40)], 'pixels differ')
print('gone back:', [d(20+i,40+i) for i in range(10)], 'pixels differ from those that followed the state')
print('anew:', [min((d(i,61+k),k) for k in range(3)) for i in range(5)], '(pixels that differ from the beginning, frames later)')
