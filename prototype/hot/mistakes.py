# Throwaway. What happens at a mistake: the game goes on, the place is told, and the mended source goes on from where the game is.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(S+'/hot/melted','mistakes'); g.run(60); src=open(g.dir+'/Harbor.cs').read()
def put(s): open(g.dir+'/Harbor.cs.new','w').write(s); os.replace(g.dir+'/Harbor.cs.new',g.dir+'/Harbor.cs')
M=[('a C# mistake in the pixels','var glint = ','var glint = nothing + '),
 ('a list is changed on the GPU','        var glint = ','        boats.Clear();\n        var glint = '),
 ('a field is changed on the GPU','        var glint = ','        time += 1;\n        var glint = '),
 ('text on the GPU','        var glint = ','        light += $"{spot.At.X}".ByteCount();\n        var glint = '),
 ('a double on the GPU','        var glint = ','        light += (float)((double)spot.At.X * 2.0);\n        var glint = '),
 ('a list in a list','        var glint = ','        foreach (var lamp in lamps) light += lamp.Steps[(int)spot.At.X];\n        var glint = '),
 ('a function that calls itself','    /// Sun, lamps and a shine.','    static float Deep(float x) => x > 1 ? Deep(x - 1) : x;\n\n    /// Sun, lamps and a shine.')]
for name,a,b in M:
    s=src.replace(a,b)
    if 'Steps' in b: s=s.replace('    public required Color Light;','    public required Color Light;\n    public List<float> Steps = [1];')
    if 'Deep' in b: s=s.replace('        var glint = ','        light += Deep(spot.At.X);\n        var glint = ')
    n=len(g.events); put(s); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(3); bad=[e for e in g.events[n:] if e.get('event')=='error']; t=g.ask(cmd='inspect',path='game(Harbor).time')
    put(src); r2=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(1)
    told=r.get('errors') or ''; told=told if isinstance(told,str) else '\n'.join(map(str,told))
    print(f"{name}: {r.get('reload')}; frames that stopped {len(bad)}; mended: {r2.get('reload')}\n    " + '\n    '.join(x.replace(g.dir+'/','')[:400] for x in told.split('\n')[:3]))
print([n['text'][:40] for n in g.ask(cmd='inspect',path='')['nodes']]); g.end()
