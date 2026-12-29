# Throwaway. net_quality.py <careful picture> <pictures...>: all the words together: how many pixels are missing, too many or other than in tiny steps
import os, sys, numpy as np
from PIL import Image
O=os.path.dirname(os.path.abspath(__file__))+'/out/'
L=lambda n: np.asarray(Image.open(O+n+'.png').convert('RGB')).astype(int); non=lambda p:(p==np.array([255,0,255])).all(2)
b=L(sys.argv[1]); on=int((~non(b)).sum())
for n in sys.argv[2:]:
    a=L(n); m=int((non(a)&~non(b)).sum()); t=int((~non(a)&non(b)).sum()); o=int(((abs(a-b).max(2)>24)&~non(a)&~non(b)).sum())
    print(f'{n:22s} of {on} pixels on a shape: {m} missing ({100*m/on:.1f}%), {t} too many, {o} other ({100*o/on:.1f}%)')
