# Throwaway. cpu.py [name...]: how many instructions the CPU runs for a frame, for the programs as they are in BASE (shaders in Slang) and in the
# checkout (in C#). perf counts the instructions of lub and of the driver in its process, for a short run and for a long one, and the difference is
# what the frames between them take. Another process that draws with the GPU at the same time makes the count larger, so one program is counted at a time.
# GAMES=name=root[=cs-lib[=lub]],... as in passes.py. BASE names the checkout with the shaders in Slang. FRAMES=short,long.
import json, os, subprocess, sys, glob
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); RUN=HERE+'/run'; BASE=os.environ.get('BASE', RUN+'/base-67bb8ddd'); BACKEND=os.environ.get('BACKEND','vulkan')
SHORT,LONG=[int(n) for n in os.environ.get('FRAMES','200,1200').split(',')]
PROGRAMS=['samples/26_renderer3d','samples/18_coin_pusher','samples/19_sdf','samples/22_tonton','samples/23_crane_game','samples/24_baseball','samples/25_bowling','samples/12_sfb']

def counted(lub, root, lib, program, frames):
    home=RUN+'/home'; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
    project=glob.glob(f'{root}/{program}/*.csproj')[0]; out=f'{RUN}/cpu-perf.txt'
    asked=json.dumps({'cmd':'run','frames':frames})+'\n'+json.dumps({'cmd':'quit'})+'\n'
    done=subprocess.run(['perf','stat','-x,','-e','instructions:u','-o',out,lub,project,'--virtual','--backend',BACKEND,'--mount',f'cs-lib={lib}'], input=asked, capture_output=True, text=True, env=env)
    # A game that stops still answers every command, and its frames cost next to nothing
    if done.returncode!=0 or '"ok":true' not in done.stdout or '"event":"error"' in done.stdout: raise SystemExit(f'{program}: {done.stdout[-300:]} {done.stderr[-600:]}')
    for line in open(out):
        if 'instructions' in line: return int(line.split(',')[0])
    raise SystemExit('perf gave no count: '+open(out).read())

games=[]
for part in os.environ.get('GAMES','slang=base,cs=').split(','):
    name,root,lib,lub=(part.split('=')+['','',''])[:4]
    root=BASE if root=='base' else root or REPO
    games.append((name, root, lib or root+'/cs-lib', lub or LUB))
# A name with a / in it is a program itself (samples/13_sprites), and other names choose among PROGRAMS
args=sys.argv[1:]; wanted=[a for a in args if '/' in a] or [p for p in PROGRAMS if not args or any(n in p for n in args)]
print('instructions of the CPU for a frame, in thousands\n'+'program'.ljust(24)+''.join(name.rjust(12) for name,_,_,_ in games)+'   last / first')
for program in wanted:
    each=[]
    for name,root,lib,lub in games:
        each.append((counted(lub, root, lib, program, LONG)-counted(lub, root, lib, program, SHORT))/(LONG-SHORT))
    print(os.path.basename(program).ljust(24)+''.join(f'{n/1000:12.1f}' for n in each)+f'   {each[-1]/each[0]:.3f}', flush=True)
