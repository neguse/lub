# Throwaway. settle2.py: the reproduction of the issue, as it stands there, and what one more save does.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
K=('i => i + x)','i => i + x + y)'); U=(' {Math.Sin(x)}','')
def save(g,edits):
    p=g.dir+'/Game.cs'; s=open(p).read()
    for a,b in edits: assert s.count(a)==1,(a,s.count(a)); s=s.replace(a,b)
    open(p+'.new','w').write(s); os.replace(p+'.new',p); return g.ask(cmd='wait',timeout=10,**{'for':'reload'})['reload']
for name,edits in [('only the lambda',[K]),('only Math.Sin',[U]),('both',[K,U])]:
    g=Game(S+'/hot/settle2','settle2'); g.run(2); n=len(g.events); r=save(g,edits); g.run(3); out=[e.get('text',str(e))[:110].replace('\n',' | ') for e in g.events[n:]]
    print(f'{name}: {r} -> {out}')
    if name=='both':
        n=len(g.events); r=save(g,[('y = frame * 100','y = frame * 1000')]); g.run(2); print('   and one more save, of a number:',r,[e.get('text',str(e))[:80] for e in g.events[n:]]); print([e for e in g.events if e.get('event')=='error'][:1])
    g.end()
