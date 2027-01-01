# Throwaway. shaders.py <file.tcsb> <dir>: takes the SPIR-V texts out of the bytes for the VM, checks them, and writes them as text.
import re, sys, subprocess, os
b=open(sys.argv[1],'rb').read(); d=sys.argv[2]; os.makedirs(d, exist_ok=True)
for i,m in enumerate(re.finditer(rb'//tcs (\d+) (\d) (\d+) \d+\n(?:(?!//spirv\n)[^\n]*\n)*?//spirv\n([0-9a-f]+)\n', b)):
    w=bytes.fromhex(m.group(4).decode()); raw=b''.join(w[k:k+4][::-1] for k in range(0,len(w),4)); p=f'{d}/{i}.spv'; open(p,'wb').write(raw)
    v=subprocess.run(['spirv-val','--target-env','vulkan1.1',p],capture_output=True,text=True); dis=subprocess.run(['spirv-dis','--no-color',p],capture_output=True,text=True).stdout; open(f'{d}/{i}.spvasm','w').write(dis)
    print(i, f'rows={m.group(1).decode()} words={m.group(2).decode()} pictures={m.group(3).decode()}', len(raw),'bytes', dis.count('\n'),'lines', 'valid' if v.returncode==0 else 'INVALID: '+v.stderr.strip()[:600])
