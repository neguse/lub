# Throwaway. editor.py [rounds]: how many instructions the CPU runs for a frame of the editor (lub edit) while a code panel is open, for the checkout in
# BASE (its editor and its game draw with Slang) and for this checkout, or the one that CS names. Each editor opens its own lider/samples/flappy, and
# GAME names another game for the second. FILE names the file that the panel shows (Bird). perf counts a short run and a long one, and the difference is what the frames between them take. One editor is counted at a time.
# COUNT=<build dir> in the place of perf: both checkouts have a lub in that directory, built with vmcount.patch and -DCMAKE_C_FLAGS=-DVM_COUNT, and the
# counts come for every function of TinyC# and every function of lub that TinyC# calls. 0: is the editor, 1: is the game. MOST=<rows>.
import collections, json, os, shutil, subprocess, sys
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE)); RUN=HERE+'/run'
BASE=os.environ.get('BASE', RUN+'/base-67bb8ddd'); CS=os.environ.get('CS', REPO); BACKEND=os.environ.get('BACKEND','vulkan'); COUNT=os.environ.get('COUNT','')
SHORT,LONG=[int(n) for n in os.environ.get('FRAMES','200,700').split(',')]
KEY=lambda key, down: {'cmd':'key','key':key,'down':down}
OPEN=[{'cmd':'run','frames':30}, KEY('left ctrl',True), KEY('p',True), {'cmd':'run','frames':1}, KEY('p',False), KEY('left ctrl',False), {'cmd':'run','frames':3},
      {'cmd':'text','text':os.environ.get('FILE','Bird')}, {'cmd':'run','frames':4}, {'cmd':'text','text':'.cs\n'}, {'cmd':'run','frames':20}]

def ran(root, game, frames):
    home=RUN+'/home'; os.makedirs(home, exist_ok=True); copy=RUN+'/editor-game'; out=RUN+'/editor-count.txt'
    env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home, XDG_CONFIG_HOME=home, VM_COUNT_OUT=out)
    for name in ('DISPLAY','WAYLAND_DISPLAY'): env.pop(name, None)
    shutil.rmtree(copy, ignore_errors=True); shutil.copytree(game, copy)
    lub=f'{root}/{COUNT or "build-release-linux"}/lub'; asked=''.join(json.dumps(c)+'\n' for c in OPEN+[{'cmd':'run','frames':frames},{'cmd':'quit'}])
    run=[lub,'edit',copy+'/Flappy.csproj','--virtual','--backend',BACKEND,'--','--active']
    done=subprocess.run(run if COUNT else ['perf','stat','-x,','-e','instructions:u','-o',out]+run, input=asked, capture_output=True, text=True, env=env)
    if done.returncode!=0 or '"ok":false' in done.stdout or '"event":"error"' in done.stdout: raise SystemExit(f'{lub}: {done.stdout[-300:]} {done.stderr[-600:]}')
    if not COUNT: return {'all': [0, next(int(line.split(',')[0]) for line in open(out) if 'instructions' in line)]}
    rows=[line.rstrip('\n').split('\t') for line in open(out)]
    return {kind+' '+name: [int(calls), int(own)] for kind,name,calls,own,_ in rows if kind!='counting'}

def frame(root, game):
    few,many=ran(root, game, SHORT),ran(root, game, LONG)
    return {k: [(many.get(k,[0,0])[i]-few.get(k,[0,0])[i])/(LONG-SHORT) for i in (0,1)] for k in set(few)|set(many)}

sides=[('slang', BASE, BASE+'/lider/samples/flappy'), ('cs', CS, os.environ.get('GAME', CS+'/lider/samples/flappy'))]
if not COUNT:
    for _,root,game in sides: ran(root, game, 60)   # the driver compiles the shaders once
    for round in range(int(sys.argv[1]) if len(sys.argv)>1 else 2):
        each=[frame(root, game)['all'][1] for _,root,game in sides]
        print(f'round {round+1}: slang {each[0]/1000:.0f}  cs {each[1]/1000:.0f} thousand instructions a frame   {each[1]/each[0]:.3f}', flush=True)
else:
    slang,cs=[frame(root, game) for _,root,game in sides]
    print(f'sum: slang {sum(v[1] for v in slang.values())/1000:.0f}  cs {sum(v[1] for v in cs.values())/1000:.0f} thousand instructions a frame (the counting adds to both)')
    rows=sorted(((cs.get(k,[0,0])[1]-slang.get(k,[0,0])[1], k) for k in set(slang)|set(cs)), reverse=True); most=int(os.environ.get('MOST','25'))
    for more,k in rows[:most]+rows[-most:]:
        a,b=slang.get(k,[0,0]),cs.get(k,[0,0])
        print(f'{more/1000:+8.1f}  {a[1]/1000:7.1f} -> {b[1]/1000:7.1f} thousand   calls {a[0]:6.1f} -> {b[0]:6.1f}   {k}')
