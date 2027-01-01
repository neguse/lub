# Throwaway. samples.py [name...]: runs every sample, the template and the samples of lider for a few frames on BACKEND, and says which of them stop
# with an error or log one. LUB is the lub to run (build-release-linux/lub without it), FRAMES how many frames (5).
import glob, json, os, re, subprocess, sys, time
REPO=os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LUB=os.environ.get('LUB', REPO+'/build-release-linux/lub'); BACKEND=os.environ.get('BACKEND', 'vulkan'); FRAMES=int(os.environ.get('FRAMES', '5'))
home=REPO+'/prototype/hot/home'; os.makedirs(home, exist_ok=True); env=dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CACHE_HOME=home)
projects=sorted(glob.glob(REPO+'/samples/*/*.csproj'))+glob.glob(REPO+'/templates/game/*.csproj')+sorted(glob.glob(REPO+'/lider/samples/*/*.csproj'))
projects=[p for p in projects if not sys.argv[1:] or any(n in p for n in sys.argv[1:])]
asked=json.dumps({'cmd':'run','frames':FRAMES})+'\n'+json.dumps({'cmd':'quit'})+'\n'; bad=0
print(f'{len(projects)} programs for {FRAMES} frames on {BACKEND}', flush=True)
for project in projects:
    name=os.path.relpath(os.path.dirname(project), REPO).replace(os.sep, '/'); t=time.perf_counter()
    try: done=subprocess.run([LUB, project, '--virtual', '--backend', BACKEND], input=asked, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=900, env=env)
    except subprocess.TimeoutExpired: print(f'{name:30s} ERROR  no end in 900 s', flush=True); bad+=1; continue
    said=[l for l in done.stdout.split('\n') if '"event":"error"' in l or '"ok":false' in l]
    logged=[l for l in done.stderr.split('\n') if re.search(r'^ERROR|\bERROR:|mt_make_pipeline:', l)]
    fine=done.returncode==0 and '"ok":true' in done.stdout and not said and not logged
    print(f'{name:30s} {"ok   " if fine else "ERROR"}  {time.perf_counter()-t:6.1f} s', flush=True)
    if not fine:
        bad+=1; print(f'    exit {done.returncode}')
        for l in (said+logged)[:4]: print('    '+l[:400])
        if not said and not logged: print('    '+done.stderr[-600:].replace('\n', '\n    '))
print(f'{len(projects)} programs, {bad} with an error', flush=True)
