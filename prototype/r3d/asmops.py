# Throwaway. asmops.py <stderr of lub with RADV_DEBUG=asm,shaderstats> <the same of another version> [i:j ...]: the machine instructions of shader i of the
# first and shader j of the second, counted by name, and what differs. Without pairs: the shaders of both, with how many instructions each has.
import re, sys, collections
def shaders(path):
    out=[]; cur=None
    for line in open(path, errors='replace'):
        if re.match(r'^(Vertex|Pixel|Fragment|Compute)[^:]*Shader[^:]*:?\s*$', line) and 'disasm' not in line:
            if cur is None or cur['ops'] or cur.get('stats'): cur={'stage': line.strip().rstrip(':'), 'ops': collections.Counter(), 'stats': {}}; out.append(cur)
            continue
        if cur is None: continue
        m=re.match(r'^\t([a-z_0-9]+)\b', line)
        if m: cur['ops'][m.group(1)]+=1; continue
        m=re.match(r'^([A-Za-z -]+): (-?\d+)$', line.strip())
        if m: cur['stats'][m.group(1)]=int(m.group(2))
    return [s for s in out if s['ops']]
a,b=shaders(sys.argv[1]),shaders(sys.argv[2])
for name,ss in (('first',a),('second',b)): print(name, ' '.join(f'{i}:{s["stage"][0]}{sum(s["ops"].values())}' for i,s in enumerate(ss)))
for pair in sys.argv[3:]:
    i,j=map(int,pair.split(':')); x,y=a[i]['ops'],b[j]['ops']
    print(f'\n{pair}: {a[i]["stage"]} instructions {sum(x.values())} -> {sum(y.values())}')
    diff=sorted(((y[k]-x[k],k) for k in set(x)|set(y) if x[k]!=y[k]), key=lambda t:(-abs(t[0]),t[1]))
    print('  '+'  '.join(f'{k} {x[k]}->{y[k]}' for d,k in diff))
