# Throwaway. between.py: what happens between two saves when one change needs both files, C# and Slang.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
def after(g, what, cs):
    n=len(g.events)
    if cs: a=g.ask(cmd='wait', timeout=10, **{'for':'reload'}); r=a.get('reload')
    else: r='-'
    g.run(3); bad=[e['text'].split('\n')[0] for e in g.events[n:] if e['event']=='error']
    print(f'  after {what}: reload {r}; {len(bad)} of 3 frames stopped' + (f': {bad[0][:150]}' if bad else ''))
def uniform(first):
    g=Game(S+'/hot/today','between'); g.run(30); print(f'a new value for the pixel shader, {first} saved first')
    def cs(): g.edit('Harbor.cs','new Binding("shine", 60f)','new Binding("fog", 0.02f), new Binding("shine", 60f)'); g.edit('Harbor.cs','new Binding("shine", 8f)','new Binding("fog", 0.02f), new Binding("shine", 8f)'); after(g,'Harbor.cs',True)
    def sl(): g.edit('data/shade.fs.slang','  float shine;\n','  float shine;\n  float fog;\n'); g.edit('data/shade.fs.slang','return float4(i.paint.rgb * light + glint, 1.0);','return float4((i.paint.rgb * light + glint) * exp(-f.fog * distance(f.eye, i.at)), 1.0);'); after(g,'shade.fs.slang',False)
    (cs(),sl()) if first=='C#' else (sl(),cs()); print('  log:', [l for l in g.log().split('\n') if 'fog' in l][:2]); g.end()
uniform('C#'); uniform('Slang')
g=Game(S+'/hot/today','between'); g.run(30); print('a new field of a boat for the vertex shader, C# saved first')
g.edit('Harbor.cs','record struct HullData(Vec2 At, float Heading, float Height, Color Paint);','record struct HullData(Vec2 At, float Heading, float Height, Color Paint, float Load, float P0, float P1, float P2);'); g.edit('Harbor.cs','b.Height, b.Paint)','b.Height, b.Paint, 1, 0, 0, 0)'); after(g,'Harbor.cs',True)
g.edit('data/hull.vs.slang','  float4 paint;\n};','  float4 paint;\n  float load;\n  float p0;\n  float p1;\n  float p2;\n};'); after(g,'hull.vs.slang',False); print('  log:', [l[:200] for l in g.log().split('\n')[4:] if 'reloaded' not in l and l.strip()][:3]); g.end()
