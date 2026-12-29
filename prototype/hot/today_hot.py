# Throwaway. today_hot.py: from a save to the end of the first frame that shows it. The harbor with shaders in Slang.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(S+'/hot/today','today'); g.run(60); e=Edits(g)
show('a frame without an edit', [g.frame() for _ in range(200)], 'frames')
e.time('C# only: the speed of a boat', lambda i: e.swap('Harbor.cs','dt * 1.5f',f'dt * 1.{50+i}1f'))
e.time('Slang only: the shine in the pixel shader', lambda i: e.swap('data/shade.fs.slang','* 0.6;',f'* 0.{60+i}1;'), cs=False)
def height(i):
    e.swap('Harbor.cs','size = 0.35f',f'size = 0.{35+i}1f'); e.swap('data/water.vs.slang','size = 0.35;',f'size = 0.{35+i}1;'); e.swap('data/hull.vs.slang','size = 0.35;',f'size = 0.{35+i}1;')
e.time('the height of the sea, in its three places at once', height)
print('\n'.join([l for l in g.log().split('\n') if 'reloaded' in l][-3:])); g.end()
