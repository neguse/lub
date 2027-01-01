# Throwaway. mistakes.py: mistakes in the lists of the GPU. The game goes on, the place is told, the mended source goes on.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(S+'/sdf/snow-sharp','mistakes2'); g.run(30); F='Sdf19.cs'; src=open(g.dir+'/'+F).read()
def put(s): open(g.dir+'/'+F+'.new','w').write(s); os.replace(g.dir+'/'+F+'.new',g.dir+'/'+F)
M=[('the function of the list changes a field','i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance','i => { time += 1; return Model(new SdfPoint(field.Point(i)), swing, nod).Distance; }'),
 ('an item that is a text','i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);','i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);\n        var names = Gpu.Fill("names", 10, i => "a");'),
 ('the CPU reads a list of the GPU','        mesh.SetList(corners);','        time += far.At(3) * 0;\n        mesh.SetList(corners);'),
 ('the function was made before','        var far = Gpu.Fill("far", field.Points(), i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance);','        Func<int, float> how = i => Model(new SdfPoint(field.Point(i)), swing, nod).Distance;\n        var far = Gpu.Fill("far", field.Points(), how);'),
 ('one key for two lists','Gpu.Fill("tips"','Gpu.Fill("far"'),
 ('inside of a pass','        mesh.SetList(corners);','        mesh.SetList(corners);\n        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });\n        var more = Gpu.Fill("more", 10, i => i * swing);\n        Gfx.EndPass();'),
 ('a list that is too short','20000, i','500, i')]
for name,a,b in M:
    assert src.count(a)==1,(name,src.count(a)); n=len(g.events); put(src.replace(a,b)); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); g.run(3); bad=[e.get('text',str(e)) for e in g.events[n:] if e.get('event')=='error']
    put(src); r2=g.ask(cmd='wait',timeout=10,**{'for':'reload'}); n=len(g.events); g.run(2); after=[e for e in g.events[n:] if e.get('event')=='error']
    told=str(r.get('errors') or ''); print(f"{name}: {r.get('reload')}; frames that stopped {len(bad)}; mended: {r2.get('reload')}, stopped then {len(after)}\n      "+'\n      '.join(x[:330] for x in (told or (bad[0] if bad else 'nothing is told')).split('\n')[:3]))
