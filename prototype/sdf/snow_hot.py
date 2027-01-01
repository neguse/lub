# Throwaway. snow_hot.py <snow-today|snow|snow-sharp> [switches]: the same edits in the snowman of samples/19_sdf, as it is and as a function with a net of the GPU. Save -> end of the first frame that shows it.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
way=sys.argv[1]; g=Game(f'{S}/sdf/{way}','hot6-'+way.replace('/','-'),*sys.argv[2:]); g.run(60); e=Edits(g); C='Sdf19.cs'; today='today' in way
print('==',way,*sys.argv[2:]); show('a frame without an edit',[g.frame() for _ in range(60)],'frames')
e.time('CPU only: how far the arms swing', lambda i: e.swap(C,'* 0.5f : 0',f'* 0.{50+i}1f : 0'), 12)
e.time('a number of the shape: the size of the head', lambda i: e.swap(C,'.Sphere(0.46f)' if not today else 'Sdf.Sphere(0.46f)',('.' if not today else 'Sdf.')+f'Sphere(0.4{i:02d}1f)'), 12)
ball=lambda k: f'Sdf.Sphere(0.1{k}f).Move(new Vec3({0.2*k-0.4:.1f}f, 0.95f, 0))' if today else f'p.Move(new Vec3({0.2*k-0.4:.1f}f, 0.95f, 0)).Sphere(0.1{k}f)'
e.time('new code of the shape: one more ball', lambda i: e.swap(C,'.Smin(right, 0.10f)','.Smin(right, 0.10f)'+''.join(f'.Smin({ball(k)}, 0.05f)' for k in range(i+1))), 5)
g.run(3,capture=f'{S}/sdf/out/hot6-{way.replace(chr(47),chr(45))}.png'); print([x for x in g.events if x.get('event')=='error'][:2]); g.end()
