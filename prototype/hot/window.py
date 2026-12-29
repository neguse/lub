# Throwaway. The way a person works: lub in a window at its own pace, no commands. A file is saved, and the log is watched for what comes of it.
import sys, os, re; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
r,w=os.pipe(); xerr=open(S+'/hot/out/xvfb.txt','w'); x=subprocess.Popen(['Xvfb','-displayfd',str(w),'-screen','0','1280x720x24','-nolisten','tcp','-noreset'],pass_fds=[w],stderr=xerr); os.close(w); display=os.read(r,20).decode().strip()
def go(source,name,edits):
    d=f'{S}/hot/run/window-{name}-{os.getpid()}'; shutil.copytree(source,d); rt=d+'-rt'; os.makedirs(rt,mode=0o700); home=S+'/hot/home'
    env={k:v for k,v in os.environ.items() if k not in ('WAYLAND_DISPLAY','WAYLAND_SOCKET')}; env.update(DISPLAY=':'+display,SDL_VIDEO_DRIVER='x11',SDL_AUDIO_DRIVER='dummy',XDG_RUNTIME_DIR=rt,DBUS_SESSION_BUS_ADDRESS='unix:path=/dev/null',DBUS_SYSTEM_BUS_ADDRESS='unix:path=/dev/null',HOME=home,XDG_DATA_HOME=home,XDG_CACHE_HOME=home,MESA_SHADER_CACHE_DISABLE='true')
    log=d+'/stderr.txt'; p=subprocess.Popen([LUB,d+'/Harbor.csproj','--backend','vulkan','--state-dir',rt+'/lub'],stdout=subprocess.DEVNULL,stderr=open(log,'w'),env=env); t=time.time()
    while 'pipeline' not in open(log).read() and time.time()-t<20 and p.poll() is None: time.sleep(0.05)
    time.sleep(1.5); out={}
    for label,file,a,b,marker in edits:
        times=[]; last=a
        for i in range(8):
            f=d+'/'+file; s=open(f).read(); assert last in s,(label,last); new=b.replace('#',str(61+i)); open(f+'.new','w').write(s.replace(last,new)); size=os.path.getsize(log); t0=time.perf_counter(); os.replace(f+'.new',f); last=new
            while time.perf_counter()-t0<3:
                if re.search(marker,open(log).read()[size:]): break
                time.sleep(0.0003)
            times.append((time.perf_counter()-t0)*1000); time.sleep(0.25)
        print(f'{name}: {label}: from the save to the log line {st.median(times):.1f} ms ({min(times):.1f} to {max(times):.1f}, {len(times)} saves)', flush=True)
    subprocess.run(['import','-window','root',S+f'/hot/out/window-{name}.png'],env=env); print('   ',[l for l in open(log).read().split('\n') if 'stopped' in l or 'error' in l][:2],'still running' if p.poll() is None else 'ended'); p.terminate(); p.wait()
go(S+'/hot/melted','melted',[('a number of the pixels','Harbor.cs','* 0.6f;','* 0.#f;','reloaded .*\n'),('new code for the pixels','Harbor.cs','spot.Paint.B * blue + glint','spot.Paint.B * blue + glint + (int)(glint * 9) % #','(?s)reloaded.*pipeline.*pipeline.*\n')])
go(S+'/hot/today','today',[('a number of the pixels','data/shade.fs.slang','* 0.6;','* 0.#;','(?s)pipeline.*pipeline.*\n')])
x.terminate(); x.wait()
