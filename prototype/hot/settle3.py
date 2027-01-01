# Throwaway. settle3.py: which pairs of edits in one save stop the game, on the binary in LUB.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
from concurrent.futures import ThreadPoolExecutor
more=('i => i + x)','i => i + x + y)'); fewer=('i => i + x + y + z)','i => i + x)')
cases=[
 ('last use of Math.Sin goes, lambda keeps one more',[more,(' {Math.Sin(x)}','')]),
 ('first use of Math.Cos comes, lambda keeps one more',[more,(' {Math.Sin(x)}',' {Math.Sin(x)} {Math.Cos(x)}')]),
 ('one more use of Math.Sin, lambda keeps one more',[more,(' {Math.Sin(x)}',' {Math.Sin(x)} {Math.Sin(y)}')]),
 ('static record struct grows, lambda keeps one more',[more,('record struct Pair(int A);','record struct Pair(int A, float B, float C, float D);'),('new Pair(1)','new Pair(1, 2, 3, 4)')]),
 ('a static field comes, lambda keeps one more',[more,('public static int Second = 2;','public static int Second = 2;\n    public static int Third = 3;'),('{Table.Second}','{Table.Second} {Table.Third}')]),
 ('a class gets a field, lambda keeps one more',[more,('int frame = 0;','int frame = 0;\n    int other = 5;')]),
 ('only: first use of Math.Cos comes',[(' {Math.Sin(x)}',' {Math.Sin(x)} {Math.Cos(x)}')]),
 ('only: lambda keeps one more',[more]),
]
def run(c):
    name,edits=c; k=cases.index(c); d=f'{S}/hot/run/settle3-{k}'; shutil.rmtree(d,ignore_errors=True); shutil.copytree(S+'/hot/settle',d)
    g=Game(d,f'settle3-{k}'); g.run(2); n=len(g.events); p=g.dir+'/Settle.cs'; s=open(p).read()
    for a,b in edits: assert s.count(a)==1,(a,s.count(a)); s=s.replace(a,b)
    open(p+'.new','w').write(s); os.replace(p+'.new',p); r=g.ask(cmd='wait',timeout=10,**{'for':'reload'})['reload']; g.run(3)
    out=[e.get('text',str(e))[:90] for e in g.events[n:]]; g.end(); return f"{name:52s} {r}: {'STOPS, '+out[0] if any('keeps other' in o for o in out) else 'goes on, '+out[-1]}"
with ThreadPoolExecutor(4) as pool: print('\n'.join(pool.map(run,cases)))
