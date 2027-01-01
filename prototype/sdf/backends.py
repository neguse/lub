# Throwaway. backends.py <game dir> <frames> <backend[+validation]>...: the same game on several backends and devices, against the first one
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
import drive; from drive import *
import numpy as np, concurrent.futures as cf
from PIL import Image
src=sys.argv[1]; n=int(sys.argv[2]); O=S+'/sdf/out/'
def one(b):
    name=b.replace(':','-'); check=b.endswith('+validation'); back=b.replace('+validation','')
    p=O+f'backend-{os.path.basename(src)}-{name}.png'; env=dict(os.environ)
    if check: os.environ.update(VK_INSTANCE_LAYERS='VK_LAYER_KHRONOS_validation', VK_VALIDATION_VALIDATE_SYNC='1', VK_LAYER_ENABLES='VK_VALIDATION_FEATURE_ENABLE_SYNCHRONIZATION_VALIDATION_EXT')
    try: g=Game(src,'back-'+name,'--backend',back)
    finally:
        if check: [os.environ.pop(k,None) for k in ('VK_INSTANCE_LAYERS','VK_VALIDATION_VALIDATE_SYNC','VK_LAYER_ENABLES')]
    a=g.run(n,capture=p); g.end(); l=g.log(); bad=[x for x in l.split('\n') if 'VUID' in x or 'Validation Error' in x or 'SYNC-HAZARD' in x or 'error' in x.lower()]; dev=[x for x in l.split('\n') if 'device' in x.lower()][:1]
    return b,a,p,bad,dev
rows=[one(b) for b in sys.argv[3:]]; first=np.asarray(Image.open(rows[0][2]).convert('RGB')).astype(int)
for b,a,p,bad,dev in rows:
    im=np.asarray(Image.open(p).convert('RGB')).astype(int); d=abs(im-first).max(2)
    print(f"{b:26s} ok={a.get('ok')} pixels that differ from the first: {int((d>0).sum())}, by more than 8: {int((d>8).sum())}; complaints {len(bad)} {bad[:2]} {dev}"[:700])
