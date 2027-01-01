# Throwaway. The same scene with N kinds of boats, each with its own corner function and its own draw, and one Shade for all of them. How long a save takes as N grows, in both ways.
import sys, os, re; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
def kind(k): return ''.join((' + ' if k>>b&1 else ' - ')+t for b,t in enumerate(['box.X','box.Y','box.Z','box.X * box.Y','box.Y * box.Z','box.Z * box.X','box.X * box.X']))  # another sum for each
def melted(n):
    d=f'{S}/hot/scale/melted{n}'; os.makedirs(d,exist_ok=True); shutil.copy(S+'/hot/melted/Harbor.csproj',d); s=open(S+'/hot/melted/Harbor.cs').read()
    draw='        Gpu.Draw(36, (i, k) => Hull(i, boats[k], camera.ViewProjection()), spot => Shade(spot, 8), new DrawOptions { }, many: boats.Count);\n'; assert draw in s
    a=s.index('    Corner<Spot> Hull('); b=s.index('    /// Sun, lamps and a shine.'); hull=s[a:b]
    s=s.replace(hull, ''.join(hull.replace('Hull(',f'Hull{k}(').replace('pose.Turn(box * scale);',f'pose.Turn(box * scale) + new Vec3(0, (Math.Sin(box.X){kind(k)}) * 0.02f, 0);') for k in range(n))).replace(draw, ''.join(draw.replace('Hull(',f'Hull{k}(') for k in range(n)))
    open(d+'/Harbor.cs','w').write(s); return d
def today(n):
    d=f'{S}/hot/scale/today{n}'; os.makedirs(d+'/data',exist_ok=True); src=S+'/hot/today'
    for f in ('Harbor.csproj','data/water.vs.slang','data/shade.fs.slang'): shutil.copy(f'{src}/{f}',f'{d}/{f}')
    s=open(src+'/Harbor.cs').read(); a=s.index('        if (Assets.Shader("hull"'); b=s.index('        Gfx.EndPass();'); block=s[a:b]
    lines=(s[:a]+''.join(block.replace('"hull"',f'"hull{k}"').replace('hull.vs.slang',f'hull{k}.vs.slang').replace('is { } hull)',f'is {{ }} hull{k})').replace('Draw(hull,',f'Draw(hull{k},') for k in range(n))+s[b:]).split('\n')
    open(d+'/Harbor.cs','w').write('\n'.join(lines)); h=open(src+'/data/hull.vs.slang').read()
    for k in range(n):
        t=h.replace('+ right * scaled.z;',f'+ right * scaled.z + float3(0.0, (sin(box.x){kind(k).lower()}) * 0.02, 0.0);'); assert t!=h; open(f'{d}/data/hull{k}.vs.slang','w').write(t)
    return d
forms=['Math.Sqrt(glint)','glint * glint','Math.Abs(glint)','Math.Sin(glint)','Math.Cos(glint)','Math.Floor(glint)','glint + light','glint - light']
slang=['sqrt(glint)','glint * glint','abs(glint)','sin(glint)','cos(glint)','floor(glint)','glint + light.z','glint - light.z']
corner=['Math.Sqrt','Math.Abs','Math.Cos','Math.Floor','Math.Ceiling','Math.Tan','Math.Exp','Math.Sin']; corner_slang=['sqrt','abs','cos','floor','ceil','tan','exp','sin']
def parts(log):
    r={k:[float(x) for x in re.findall(p,log)] for k,p in (('tcs','reloaded .*?\\((.*?) ms\\)'),('shader','times: shader (.*?) ms'),('pipeline','times: pipeline (.*?) ms'))}; return '; '.join(f"{k} {len(v)}x, median {st.median(v):.2f}, sum {sum(v):.1f}" for k,v in r.items() if v)
def go(way,n):
    d=(melted if way=='melted' else today)(n); g=Game(d,f'scale-{way}{n}'); g.run(30); e=Edits(g); t=lambda name,f,cs: (at:=len(g.log()), e.time(f'{way:7s}{n:4d} kinds: {name}',f,n=6,cs=cs), print('      ',parts(g.log()[at:])))
    if way=='melted':
        t('a number of Shade',lambda i:e.swap('Harbor.cs','* 0.6f;',f'* 0.{61+i}f;'),True)
        t('new code in Shade, for all',lambda i:e.swap('Harbor.cs','spot.Paint.B * blue + glint',f'spot.Paint.B * blue + {forms[i]}'),True)
        t('new code in one Hull',lambda i:e.swap('Harbor.cs','(Math.Sin(box.X) - box.X - box.Y - box.Z - box.X * box.Y - box.Y * box.Z - box.Z * box.X -',f'({corner[i]}(box.X) - box.X - box.Y - box.Z - box.X * box.Y - box.Y * box.Z - box.Z * box.X -'),True)
        t('only the CPU',lambda i:e.swap('Harbor.cs','(dt * 1.5f)',f'(dt * 1.{51+i}f)'),True)
    else:
        t('a number of Shade',lambda i:e.swap('data/shade.fs.slang','* 0.6;',f'* 0.{61+i};'),False)
        t('new code in Shade, for all',lambda i:e.swap('data/shade.fs.slang','float4(i.paint.rgb * light + glint, 1.0)',f'float4((i.paint.rgb * light + glint).xy, i.paint.b * light.z + {slang[i]}, 1.0)'),False)
        t('new code in one Hull',lambda i:e.swap('data/hull0.vs.slang','(sin(box.x)',f'({corner_slang[i]}(box.x)'),False)
        t('only the CPU',lambda i:e.swap('Harbor.cs','(dt * 1.5f)',f'(dt * 1.{51+i}f)'),True)
    bad=[x for x in g.events if x.get('event')=='error']; print('      errors:',bad[:1]) if bad else None; g.end()
for n in [int(x) for x in sys.argv[1:]]:
    for way in ('melted','today'): go(way,n)
