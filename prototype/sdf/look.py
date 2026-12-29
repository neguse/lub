# Throwaway. look.py <game dir> <out.png> <frames> [switches]: runs the game and takes one picture, and says how long the last frames took
import sys, os; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
g=Game(sys.argv[1],'look',*sys.argv[4:]); g.run(int(sys.argv[3])); print(g.run(1,capture=sys.argv[2])); l=[g.frame() for _ in range(60)]; show('frame from outside',l,'frames'); g.end()
print('\n'.join(x for x in g.log().split('\n') if 'error' in x.lower() or 'times:' in x)[:1500])
