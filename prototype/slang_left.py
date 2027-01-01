# Throwaway. slang_left.py: how much Slang the checkout still holds, by place. Counts the tracked `.slang` files, and the stage functions
# (`[shader("...")]`) that stand in strings of C# files.
import collections, os, re, subprocess, sys
REPO=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
def place(path):
    parts=path.split('/')
    if parts[0] in ('samples','templates') and len(parts)>2: return '/'.join(parts[:2])
    if parts[0] in ('tests','cs-lib') and len(parts)>2: return '/'.join(parts[:2])
    return parts[0]
files=collections.Counter(); stages=collections.Counter()
for path in subprocess.run(['git','-C',REPO,'ls-files'], capture_output=True, text=True, check=True).stdout.splitlines():
    if path.startswith('third_party/'): continue
    if path.endswith('.slang'): files[place(path)]+=1
    elif path.endswith('.cs'):
        found=len(re.findall(r'\[shader\("', open(os.path.join(REPO,path), errors='replace').read()))
        if found: stages[place(path)]+=found
print('place'.ljust(34)+'.slang files'.rjust(14)+'stages in C# strings'.rjust(24))
for name in sorted(set(files)|set(stages)): print(name.ljust(34)+str(files[name]).rjust(14)+str(stages[name]).rjust(24))
print('all'.ljust(34)+str(sum(files.values())).rjust(14)+str(sum(stages.values())).rjust(24))
