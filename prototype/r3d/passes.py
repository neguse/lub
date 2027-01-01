# Throwaway. passes.py [rounds] [name...]: the GPU time of every pass of a frame, for the programs as they are in BASE (shaders in Slang) and in the
# checkout (in C#). A copy of the game asks lub for the times of its passes (Sys.TakeGpuPasses) and writes their sums. Both run at once and take
# turns, 100 frames each. A pass is named by the line of the game that it comes from and by its target. LUB names another lub, BACKEND another backend.
# GAMES=name=root[=cs-lib[=lub]],... names what takes turns, in this order: root has the samples (base: BASE, nothing: the checkout), cs-lib another copy of
# the library, lub another build. Without it: slang=base,cs=. ROUND=n makes a turn n frames long. SIZE=WxH gives the game another size.
import json, os, re, shutil, subprocess, sys, glob, statistics as st
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; BASE=RUN+'/base-67bb8ddd'; BACKEND=os.environ.get('BACKEND','vulkan')
ROUND=int(os.environ.get('ROUND','100'))
PROGRAMS=['samples/26_renderer3d','samples/18_coin_pusher','samples/19_sdf','samples/22_tonton','samples/23_crane_game','samples/24_baseball','samples/25_bowling','samples/12_sfb']
PROBE='''using Lub;

// Sums the GPU time of the passes, by where they come from and by their target, and writes the sums when asked
static class PassProbe
{
    static int frames = 0;
    static List<string> names = [];
    static List<float> seconds = [];
    static List<int> draws = [];

    public static void Tick()
    {
        if (frames == 0) Sys.ProfileLines(App.Self, true);
        frames++;
        foreach (var pass in Sys.TakeGpuPasses(App.Self))
        {
            if (pass.Seconds is not { } taken) continue;
            var name = $"{pass.Site} -> {pass.Target}";
            var at = names.IndexOrNull(known => known == name) ?? -1;
            if (at < 0)
            {
                names.Add(name);
                seconds.Add(0);
                draws.Add(0);
                at = names.Count - 1;
            }
            seconds[at] += taken;
            draws[at] += pass.Draws;
        }
        if (frames % ROUNDFRAMES != 0) return;
        for (var i = 0; i < names.Count; i++) Console.WriteLine($"PASS|{names[i]}|{seconds[i] * 1000 / ROUNDFRAMES}|{draws[i] / ROUNDFRAMES}");
        Console.WriteLine("PASSES");
        names = [];
        seconds = [];
        draws = [];
    }
}
'''
class Game:
    def __init__(self, root, tag, program, lub=LUB, lib=None):
        to=f'{RUN}/passes-{tag}/{os.path.basename(program)}'; shutil.rmtree(to, ignore_errors=True); shutil.copytree(f'{root}/{program}', to)
        open(to+'/PassProbe.cs','w').write(PROBE.replace('ROUNDFRAMES', str(ROUND))); patched=0
        for p in glob.glob(to+'/*.cs'):
            s=open(p).read(); t=re.sub(r'(public void Frame\(float \w+\)\s*\{)', r'\1\n        PassProbe.Tick();', s, count=1)
            if t!=s and ': IGame' in s:
                if os.environ.get('SIZE'):
                    w,h=os.environ['SIZE'].split('x'); t,n=re.subn(r'Width = \d+, Height = \d+', f'Width = {w}, Height = {h}', t); assert n==1, (program, n)
                open(p,'w').write(t); patched+=1
        assert patched==1, (program, patched)
        home=RUN+'/home'; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
        self.p=subprocess.Popen([lub, glob.glob(to+'/*.csproj')[0], '--virtual', '--backend', BACKEND, '--mount', f'cs-lib={lib or root+"/cs-lib"}'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env)
    def ask(self, **c):
        self.p.stdin.write(json.dumps(c)+'\n'); self.p.stdin.flush(); logs=[]
        while True:
            line=self.p.stdout.readline()
            if not line: raise SystemExit('lub ended: '+self.p.stderr.read()[-800:])
            a=json.loads(line)
            if 'event' not in a:
                if not a.get('ok'): raise SystemExit(json.dumps(a)[:600])
                return a, logs
            logs.append(a)
    def frames(self, n):
        a, logs=self.ask(cmd='run', frames=n); passes={}
        for e in logs:
            text=str(e.get('text', e.get('message','')))
            if text.startswith('PASS|'):
                _, name, ms, draws=text.split('|'); passes[name]=(float(ms), int(draws))
        return passes
    def end(self): self.ask(cmd='quit'); self.p.wait()
def main():
    args=sys.argv[1:]; rounds=int(args.pop(0)) if args and args[0].isdigit() else 5
    # A name with a / in it is a program itself (samples/14_sponza), and other names choose among PROGRAMS
    for program in [a for a in args if '/' in a] or [p for p in PROGRAMS if not args or any(a in p for a in args)]:
        games={}
        for one in os.environ.get('GAMES', 'slang=base,cs=').split(','):
            name, root, lib, lub=(one.split('=')+['','',''])[:4]
            games[name]=Game(BASE if root=='base' else root or REPO, name, program, lub or LUB, lib or None)
        times={k:{} for k in games}
        for g in games.values(): g.frames(ROUND)
        for i in range(rounds):
            for k,g in games.items():
                for name,(ms,draws) in g.frames(ROUND).items(): times[k].setdefault(name, []).append((ms, draws))
        for g in games.values(): g.end()
        print(os.path.basename(program))
        for k in games:
            total=0
            for name,v in times[k].items():
                ms=st.median(x[0] for x in v); total+=ms
                print(f'  {k:8s} {ms:7.3f} ms  {v[0][1]:4d} draws  {name}')
            print(f'  {k:8s} {total:7.3f} ms  all passes')
if __name__=='__main__': main()
