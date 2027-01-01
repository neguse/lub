# Throwaway. From starting lub with an empty home to the first picture, the two ways taking turns. Then once more with the home that is left.
import sys, os, tempfile; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
def start(source, home):
    env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home); t=time.perf_counter()
    p=subprocess.run([LUB, source+'/Harbor.csproj','--virtual','--backend','vulkan'],input='{"cmd":"run","frames":1}\n{"cmd":"quit"}\n',text=True,capture_output=True,env=env); assert '"frame":1' in p.stdout and 'error' not in p.stdout, p.stdout; return (time.perf_counter()-t)*1000
out={}
for i in range(7):
    for name,source in (('today',S+'/hot/today'),('melted',S+'/hot/melted')):
        home=f'{S}/hot/run/home-{name}-{os.getpid()}-{i}'; os.makedirs(home); out.setdefault((name,'empty home'),[]).append(start(source,home)); out.setdefault((name,'second time'),[]).append(start(source,home))
for (n,k),l in out.items(): show(f'{n}, {k}: start to the end of the first frame',l,'starts')
