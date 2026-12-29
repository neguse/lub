import sys, numpy as np
from PIL import Image
a,b=[np.asarray(Image.open(p).convert("RGB")).astype(int) for p in sys.argv[1:3]]
d=np.abs(a-b).max(axis=2); n=d.size
print(f"{sys.argv[1]} / {sys.argv[2]}: {a.shape} same {np.sum(d==0)} of {n} ({np.sum(d==0)/n*100:.3f}%), off by 1: {np.sum(d==1)}, by more: {np.sum(d>1)}, most {d.max()}")
