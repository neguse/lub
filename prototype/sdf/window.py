# Throwaway. window.py: the snowman in a window, the way a person works: lub at its own pace, no commands. A file is saved, and the log is watched for what comes of it.
import sys, os, re; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))+'/hot')
from drive import *
r,w=os.pipe(); xerr=open(S+'/hot/out/xvfb.txt','w'); x=subprocess.Popen(['Xvfb','-displayfd',str(w),'-screen','0','1280x720x24','-nolisten','tcp','-noreset'],pass_fds=[w],stderr=xerr); os.close(w); display=os.read(r,20).decode().strip()
def go(source,name,edits):
    d=f'{S}/hot/run/window-{name}-{os.getpid()}'; shutil.copytree(source,d); rt=d+'-rt'; os.makedirs(rt,mode=0o700); home=S+'/hot/home'
    env={k:v for k,v in os.environ.items() if k not in ('WAYLAND_DISPLAY','WAYLAND_SOCKET')}; env.update(DISPLAY=':'+display,SDL_VIDEO_DRIVER='x11',SDL_AUDIO_DRIVER='dummy',XDG_RUNTIME_DIR=rt,DBUS_SESSION_BUS_ADDRESS='unix:path=/dev/null',DBUS_SYSTEM_BUS_ADDRESS='unix:path=/dev/null',HOME=home,XDG_DATA_HOME=home,XDG_CACHE_HOME=home,MESA_SHADER_CACHE_DISABLE='true')
    log=d+'/stderr.txt'; p=subprocess.Popen([LUB,d+'/Sdf19.csproj','--backend','vulkan','--state-dir',rt+'/lub'],stdout=subprocess.DEVNULL,stderr=open(log,'w'),env=env); t=time.time()
    while 'pipeline' not in open(log).read() and time.time()-t<20 and p.poll() is None: time.sleep(0.05)
    time.sleep(1.5); out={}
    for label,file,a,b,marker in edits:
        times=[]; last=a; f=d+'/'+file
        for i in range(8):
            s=open(f).read(); assert last in s,(label,last); new=b(i); open(f+'.new','w').write(s.replace(last,new)); size=os.path.getsize(log); t0=time.perf_counter(); os.replace(f+'.new',f); last=new; end=None
            while time.perf_counter()-t0<0.3:  # until the last line that this save causes: the program is there, and every new shader
                now=os.path.getsize(log)
                if now!=size: size=now; end=time.perf_counter()
                time.sleep(0.0003)
            assert end,'nothing was told'; times.append((end-t0)*1000)
        print(f'{name}: {label}: from the save to the last thing that is made for it {st.median(times):.1f} ms ({min(times):.1f} to {max(times):.1f}, {len(times)} saves)', flush=True)
    subprocess.run(['import','-window','root',S+f'/hot/out/window-{name}.png'],env=env); print('   ',[l for l in open(log).read().split('\n') if 'stopped' in l or 'error' in l][:2],'still running' if p.poll() is None else 'ended'); p.terminate(); p.wait()
ball=lambda k,today: f'Sdf.Sphere(0.1{k}f).Move(new Vec3({0.1*k-0.4:.1f}f, 0.95f, 0))' if today else f'p.Move(new Vec3({0.1*k-0.4:.1f}f, 0.95f, 0)).Sphere(0.1{k}f)'
for name,src in [('snow-today',S+'/sdf/snow-today'),('snow-gpu',S+'/sdf/frame/snow-fit')]:
    today='today' in name
    go(src,name,[('a number of the shape','Sdf19.cs','Sphere(0.46f)',lambda i: f'Sphere(0.4{i}1f)',''),('a new part of the shape','Sdf19.cs','.Smin(right, 0.10f)',lambda i,today=today: '.Smin(right, 0.10f)'+f'.Smin({ball(i+1,today)}, 0.05f)'*(1+i%3),'')])
x.terminate(); x.wait()
