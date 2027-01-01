# Throwaway. hidden_hot.py: what it costs when sprites come back after lub has discarded their shader (prototype/hot/hidden).
# The first frame makes the shader for the first time. After 130 hidden frames lub has discarded it, and the frame that shows the sprites again makes it anew.
import sys, os, re; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
SHOWN,ROUND=20,150
g=Game(S+'/hot/hidden','hidden')
def made(since): return [float(ms) for ms in re.findall(r'times: shader ([0-9.]+) ms', g.log()[since:])]
first=g.frame(); start=made(0); print(f'the first frame: {first:.1f} ms, lub made {len(start)} shaders in {sum(start):.2f} ms', flush=True)
g.run(SHOWN-2); still=[]; back=[]; again=[]
for i in range(12):
    still.append(g.frame()); g.run(ROUND-SHOWN); read=len(g.log()); back.append(g.frame()); again.append(made(read)); g.run(SHOWN-2)
show('a frame that shows the sprites', still, 'frames')
show('the frame in which they come back', back, 'frames')
print(f'    lub made {st.median(len(m) for m in again):.0f} shaders in it, in {st.median(sum(m) for m in again):.2f} ms ({min(sum(m) for m in again):.2f} to {max(sum(m) for m in again):.2f})', flush=True)
print([x for x in g.events if x.get('event')=='error'][:2]); g.end()
