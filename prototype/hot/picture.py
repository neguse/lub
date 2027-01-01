# Throwaway. picture.py <dir> <png> [frames] [switches]
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(sys.argv[1],'picture',*sys.argv[4:]); a=g.run(int(sys.argv[3]) if len(sys.argv)>3 else 60, capture=sys.argv[2]); print(a, [e for e in g.events if e.get('event')=='error'][:2]); print(g.log()[-900:]); g.end()
