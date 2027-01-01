# Throwaway. frame.py [rounds] [name...]: the time of a frame, for the programs as they are in BASE (shaders in Slang) and in the checkout (in C#).
# Both run at once and take turns, 100 frames each, so that what else the machine does hits both alike. The time is taken from outside, from the
# command to its answer, so it has the work of the CPU and the wait for the GPU in it. LUB names another lub, BACKEND another backend, BASE another checkout with the shaders in Slang.
import json, os, subprocess, sys, time, glob, statistics as st
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; BASE=os.environ.get('BASE', RUN+'/base-67bb8ddd'); BACKEND=os.environ.get('BACKEND','vulkan')
PROGRAMS=['samples/26_renderer3d','samples/18_coin_pusher','samples/19_sdf','samples/22_tonton','samples/23_crane_game','samples/24_baseball','samples/25_bowling','samples/12_sfb']
class Game:
    def __init__(self, root, program):
        home=RUN+'/home'; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
        self.p=subprocess.Popen([LUB, glob.glob(f'{root}/{program}/*.csproj')[0], '--virtual', '--backend', BACKEND, '--mount', f'cs-lib={root}/cs-lib'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, env=env)
    def ask(self, **c):
        self.p.stdin.write(json.dumps(c)+'\n'); self.p.stdin.flush()
        while True:
            line=self.p.stdout.readline()
            if not line: raise SystemExit('lub ended')
            a=json.loads(line)
            if a.get('event')=='error': raise SystemExit('the game stopped: '+a.get('text',''))
            if 'event' not in a: return a
    def frames(self, n):
        t=time.perf_counter(); self.ask(cmd='run', frames=n); return (time.perf_counter()-t)*1000/n
    def end(self): self.ask(cmd='quit'); self.p.wait()
def main():
    args=sys.argv[1:]; rounds=int(args.pop(0)) if args and args[0].isdigit() else 7
    # A name with a / in it is a program itself (samples/13_sprites), and other names choose among PROGRAMS
    for program in [a for a in args if '/' in a] or [p for p in PROGRAMS if not args or any(a in p for a in args)]:
        games={'slang': Game(BASE, program), 'cs': Game(REPO, program)}; times={k:[] for k in games}
        for g in games.values(): g.frames(60)
        for i in range(rounds):
            for k,g in games.items(): times[k].append(g.frames(100))
        for g in games.values(): g.end()
        a,b=st.median(times['slang']), st.median(times['cs'])
        print(f'{os.path.basename(program):18s} slang {a:6.2f} ms ({min(times["slang"]):.2f} to {max(times["slang"]):.2f})   cs {b:6.2f} ms ({min(times["cs"]):.2f} to {max(times["cs"]):.2f})   cs / slang {b/a:.2f}   ({rounds} rounds of 100 frames)', flush=True)
main()
