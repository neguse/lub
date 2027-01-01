# Throwaway. melted_hot.py: from a save to the end of the first frame that shows it. The harbor in C# only.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(S+'/hot/melted','melted'); g.run(60); e=Edits(g)
show('a frame without an edit', [g.frame() for _ in range(200)], 'frames')
e.time('CPU only: the speed of a boat', lambda i: e.swap('Harbor.cs','dt * 1.5f',f'dt * 1.{50+i}1f'))
e.time('a number of the pixels: the shine', lambda i: e.swap('Harbor.cs','* 0.6f;',f'* 0.{60+i}1f;'))
e.time('the height of the sea, in its one place', lambda i: e.swap('Harbor.cs','size = 0.35f',f'size = 0.{35+i}1f'))
forms=['Math.Sqrt(glint)','glint * glint','Math.Abs(glint)','Math.Sin(glint)','Math.Cos(glint)','Math.Floor(glint)','glint + light','glint - light','glint * light','glint / light','Math.Max(glint, light)','Math.Min(glint, light)']
e.time('new code for the pixels', lambda i: e.swap('Harbor.cs','spot.Paint.B * blue + glint',f'spot.Paint.B * blue + {forms[i]}'))
e.time('new code for the corners and the CPU: the sea', lambda i: e.swap('Harbor.cs','return height;',f'return height{"".join(" + 0" if False else f" * Math.Cos(height * 0.0{k+1}f)" for k in range(i%6+1))}{" - size" if i>5 else ""};'))
print('\n'.join([l for l in g.log().split('\n') if 'reloaded' in l][-3:])); print([x for x in g.events if x.get('event')=='error'][:2]); g.end()
