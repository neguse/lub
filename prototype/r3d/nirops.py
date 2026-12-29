# Throwaway. nirops.py <slang stderr> <cs stderr> [pairs like 5:5 ...]: stderr of lub with RADV_DEBUG=nir,shaderstats. Counts the operations in the code
# that the driver has left of every shader, and for a pair (number in the first file : number in the second) which operations there are more or fewer of.
import re, sys, collections
def shaders(path):
    out=[]; cur=None
    for line in open(path, errors='replace'):
        if line.startswith('shader: MESA_SHADER_'): cur={'stage': line.split('_')[-1].strip(), 'ops': collections.Counter(), 'n': 0}; out.append(cur); continue
        if cur is None: continue
        m=re.match(r'^Instructions: (\d+)', line)
        if m: cur['n']=int(m.group(1)); continue
        m=re.search(r'= (@?[a-z_0-9]+)', line)
        if m and line.lstrip().startswith(('32','1 ','8 ','16','64','con','vec','div','%')) or (m and ' %' in line.split('=')[0]):
            cur['ops'][m.group(1)]+=1
        elif re.match(r'^\s+@[a-z_0-9]+', line): cur['ops'][line.split()[0]]+=1
    return out
a=shaders(sys.argv[1]); b=shaders(sys.argv[2])
for name,s in (('first',a),('second',b)):
    print(name, ' '.join(f'{i}:{x["stage"][:1]}{x["n"]}' for i,x in enumerate(s)))
for pair in sys.argv[3:]:
    i,j=map(int,pair.split(':')); x,y=a[i],b[j]
    print(f'\n{pair}: {x["stage"]} instructions {x["n"]} -> {y["n"]}; nir operations {sum(x["ops"].values())} -> {sum(y["ops"].values())}')
    keys=sorted(set(x['ops'])|set(y['ops']), key=lambda k: -(abs(y['ops'][k]-x['ops'][k])))
    print('  '+'  '.join(f'{k} {x["ops"][k]}->{y["ops"][k]}' for k in keys if x['ops'][k]!=y['ops'][k]))
    print('  same: '+'  '.join(f'{k} {x["ops"][k]}' for k in keys if x['ops'][k]==y['ops'][k]))
