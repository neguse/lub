# Throwaway. shaderstats.py <stderr of lub with RADV_DEBUG=shaderstats>...: what the driver made of every shader, in the order in which it compiled them.
import re, sys
KEYS=['Instructions','Latency','Inverse Throughput','Code size','Branches','VMEM','SMEM','VALU','SALU','Combined inputs','Combined outputs']
def shaders(path):
    out=[]; cur=None
    for line in open(path, errors='replace'):
        m=re.match(r'^(Vertex|Pixel|Fragment|Compute|Geometry)[^:]*Shader[^:]*:', line)
        if m: cur={'stage': line.strip().rstrip(':')}; out.append(cur); continue
        m=re.match(r'^([A-Za-z -]+): (-?\d+)$', line.strip())
        if m and cur is not None: cur[m.group(1)]=int(m.group(2))
    return out
for path in sys.argv[1:]:
    print(path)
    print('   # stage                     ' + ' '.join(f'{k[:11]:>11s}' for k in KEYS))
    for i,s in enumerate(shaders(path)):
        print(f'  {i:2d} {s["stage"][:25]:25s} ' + ' '.join(f'{s.get(k,-1):11d}' for k in KEYS))
