# Throwaway. today_new.py: a new expression in the pixel shader of the harbor, in Slang.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
f=['sqrt(glint)','glint * glint','abs(glint)','sin(glint)','cos(glint)','floor(glint)','glint + light.z','glint - light.z','glint * light.z','glint / light.z','max(glint, light.z)','min(glint, light.z)']
g=Game(S+'/hot/today','today'); g.run(60); e=Edits(g)
show('a frame without an edit', [g.frame() for _ in range(200)], 'frames')
e.time('a new expression for the pixels, Slang', lambda i: e.swap('data/shade.fs.slang','float4(i.paint.rgb * light + glint, 1.0)',f'float4((i.paint.rgb * light + glint).xy, i.paint.b * light.z + {f[i]}, 1.0)'), cs=False); g.end()
