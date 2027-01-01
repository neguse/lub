# Throwaway. settle4.py: the lambda reads fewer variables, and the edit taken back, on the binary in LUB.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
def go(name,first,then):
    d=f'{S}/hot/run/settle4-{name}'; shutil.rmtree(d,ignore_errors=True); shutil.copytree(S+'/hot/settle2',d); p=d+'/Game.cs'; s=open(p).read()
    for a,b in first: assert a in s; s=s.replace(a,b)
    open(p,'w').write(s); g=Game(d,'settle4-'+name); g.run(2)
    def save(t): open(g.dir+'/Game.cs.new','w').write(t); os.replace(g.dir+'/Game.cs.new',g.dir+'/Game.cs'); n=len(g.events); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'})['reload']; g.run(2); return r,[e.get('text',str(e))[:70] for e in g.events[n:]]
    t=s
    for a,b in then: assert a in t; t=t.replace(a,b)
    print(name,'saved:',*save(t)); print(name,'taken back:',*save(s)); g.end()
go('fewer',[('i => i + x)','i => i + x + y)')],[('i => i + x + y)','i => i + x)'),(' {Math.Sin(x)}','')])
go('more',[],[('i => i + x)','i => i + x + y)'),(' {Math.Sin(x)}','')])
