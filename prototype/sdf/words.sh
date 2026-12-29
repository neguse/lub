#!/bin/bash
# Throwaway. words.sh: draws the 54 words of the vocabulary in every way and says how many pixels are missing, against ray marching in tiny steps.
# words: ray marching. words-mesh: the mesh of today, its box as Sdf chooses it. words-mesh-same: the same with cells as large as those of the GPU. words-net: the net of the GPU. words-sharp: with corners.
cd "$(dirname "$0")"
python3 words.py out=words; python3 words.py careful out=words-careful
python3 words_list.py words words-net 64 plain; python3 words_list.py words words-sharp 64 sharp
rm -rf words-mesh words-mesh-same; cp -r words words-mesh; sed -i 's/bool isMesh = false;/bool isMesh = true;/' words-mesh/Words.cs; cp -r words-mesh words-mesh-same
python3 - <<'END'
p='words-mesh-same/Words.cs'; s=open(p).read(); a='            mesh.SetSdf(Tree(k), 64);\n'; assert s.count(a)==1
open(p,'w').write(s.replace(a,a+'''            if (mesh.Data is { } first)
            {
                var low = first.Positions[0];
                var high = low;
                foreach (var at in first.Positions)
                {
                    low = low.Min(at);
                    high = high.Max(at);
                }
                var size = high - low;
                mesh.SetSdf(Tree(k), (int)(Math.Max(size.X, Math.Max(size.Y, size.Z)) / (3f / 64) + 3.5f));
            }
'''))
END
for w in words-careful words words-mesh words-mesh-same words-net words-sharp; do PYTHONPATH=../hot python3 -c "
import sys; from drive import *
w=sys.argv[1]; g=Game(S+'/sdf/'+w,w); a=g.run(1,capture=S+'/sdf/out/'+w+'.png'); assert a.get('ok'),a; g.end()" $w || exit 1; done
python3 net_quality.py words-careful words words-mesh words-mesh-same words-net words-sharp
