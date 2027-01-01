# Throwaway. monster_hot.py <march|march-list|today-march|today-mesh|frame/net-slang> [switches]: save -> end of the first frame that shows it, for the same edits written in the different ways.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
way=sys.argv[1]; g=Game(f'{S}/sdf/{way}', 'hot3-'+way.replace('/','-'), *sys.argv[2:]); kind='net-slang' if 'net-slang' in way else 'today-mesh' if 'mesh' in way else 'today-march' if 'today' in way else 'march'; label=way; g.run(60); e=Edits(g); N=12
C='Harbor.cs'; U='data/umibozu.slang'
print('==', label, *sys.argv[2:])
show('a frame without an edit', [g.frame() for _ in range(100)], 'frames')
e.time('CPU only: the speed of a boat', lambda i: e.swap(C,'dt * 1.5f',f'dt * 1.{50+i}1f'), N)
def number(i):
    if kind=='march': e.swap(C,'.Sphere(1.0f);',f'.Sphere(1.{i:02d}1f);')
    if kind=='net-slang': e.swap(C,'.Sphere(1.0f);',f'.Sphere(1.{i:02d}1f);'); e.swap(U,'- 1.0, skin)',f'- 1.{i:02d}1, skin)')
    if kind=='today-mesh': e.swap(C,'Sdf.Sphere(1.0f)',f'Sdf.Sphere(1.{i:02d}1f)')
    if kind=='today-march': e.swap(C,'.Length() - 1.0f;',f'.Length() - 1.{i:02d}1f;'); e.swap(U,'- 1.0, skin)',f'- 1.{i:02d}1, skin)')
e.time('a number of the shape: the size of the head', number, N)
# a new part, each time one that was not there before
def part(i):
    x=0.2+0.05*i; kinds=[('Sphere({r}f)','length({p}) - {r}','({p}).Length() - {r}f'),]
    n=i+1
    if kind in ('march','net-slang'):
        e.swap(C,'.Smin(right, 0.5f).Paint(', '.Smin(right, 0.5f)'+''.join(f'.Smin(here.Move(new Vec3({0.3*k-0.5:.2f}f, 3.8f, 0)).Sphere(0.{15+k}f), 0.1f)' for k in range(n))+'.Paint(')
    if kind=='today-mesh':
        e.swap(C,'.Smin(right, 0.5f).Paint(', '.Smin(right, 0.5f)'+''.join(f'.Smin(Sdf.Sphere(0.{15+k}f).Move(new Vec3({0.3*k-0.5:.2f}f, 3.8f, 0)), 0.1f)' for k in range(n))+'.Paint(')
    if kind in ('today-march','net-slang'):
        s='smooth_union(smooth_union(smooth_union(body, head, 0.8), left, 0.5),\n                         right, 0.5)'; c='Smooth(Smooth(Smooth(body, head, 0.8f), left, 0.5f), right, 0.5f)'
        a=s; b=c
        for k in range(n):
            a=f'smooth_union({a}, far(length(here - float3({0.3*k-0.5:.2f}, 3.8, 0.0)) - 0.{15+k}, skin), 0.1)'; b=f'Smooth({b}, (here - new Vec3({0.3*k-0.5:.2f}f, 3.8f, 0)).Length() - 0.{15+k}f, 0.1f)'
        e.swap(U, s, a)
        if kind=='today-march': e.swap(C, c, b)
e.time('new code of the shape: one more horn', part, 6)
g.run(3, capture=S+'/sdf/out/hot5-'+way.replace('/','-')+'.png'); print([x for x in g.events if x.get('event')=='error'][:2]); g.end()
