# Throwaway. logs.py <game dir> <frames>: what the game wrote
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(sys.argv[1],'logs',*sys.argv[3:]); g.run(int(sys.argv[2])); g.end()
for e in g.events: print(e.get('text', e))
