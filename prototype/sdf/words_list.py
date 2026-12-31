# Throwaway. words_list.py <dir made by words.py> <out dir> <n>: the same words, with a net that the GPU spreads from lists (Gpu.Fill, Gpu.Collect) in the place of ray marching.
import re,sys,os,shutil
S=os.path.dirname(os.path.abspath(__file__))+'/'; src,out,n=sys.argv[1:4]; how=sys.argv[4] if len(sys.argv)>4 else 'ask'
s=open(S+src+'/Words.cs').read(); os.makedirs(S+out,exist_ok=True); shutil.copy(S+src+'/Words.csproj',S+out+'/Words.csproj')
lists=[]
def one(m):
    k,f=int(m.group(1)),m.group(2)
    lists.append(f'''        var far{k} = Gpu.Fill("far {k}", field.Points(), i => Far(p => {f}, field.Point(i)));
        var net{k} = Gpu.Collect("net {k}", field.Edges(), {int(n)**2*12}, i => field.Square(far{k}, i));
''')
    if how=='sharp': lists.append(f'''        var tips{k} = Gpu.Fill("tips {k}", field.CellCount(), i => field.Tip(p => {f}, far{k}, i));
''')
    if how!='ask': return f'''            Gpu.Draw(net{k}.Most * 6, (i, k) => PutCorner({f"field.Sharp(p => {f}, tips{k}, net{k}, i)" if how=="sharp" else f"field.Dressed(p => {f}, far{k}, net{k}, i)"}, {k}, view), v => Lit(v.At, v.Normal.Normalize(), v.Rgb, v.MetalRough.X, v.MetalRough.Y), new DrawOptions {{ }});
'''
    return f'''            Gpu.Draw(net{k}.Most * 6, (i, k) => Put(i / 6 < net{k}.Count() ? field.Corner(far{k}, net{k}.At(i / 6), i % 6) : null, {k}, view), at => Skin(p => {f}, at), new DrawOptions {{ }});
'''
s=re.sub(r' {12}Gpu\.DrawWith\(SdfMarch\.Corners, Gpu\.Corners\(\(i, k\) => Placed\(SdfMarch\.Corner\(i, Low, High, view\), (\d+)\)\), Gpu\.Pixels<Vec3, Pixel>\(back => Seen\(SdfMarch\.Hit\(p => (.*), Low, High, Eye, back\), view\)\), new DrawOptions \{ \}\);\n',one,s)
b='        Gfx.BeginPass('; assert s.count(b)==1; s=s.replace(b,f'        var field = SdfField.Of(Low, High, {n});\n'+''.join(lists)+b)
s=s.replace('    static Pixel? Seen(',f'''    static float Far(Func<SdfPoint, SdfSurface> shape, Vec3 at) => shape(new SdfPoint(at)).Distance;
    static Corner<Vec3> Put(Vec3? at, int k, Mat4 view) => at is {{ }} there ? new Corner<Vec3>(Cell(view * Vec4.FromVec3(there, 1), k), there) : new Corner<Vec3>(new Vec4(0, 0, 2, 1), Vec3.Zero);

    static Corner<Vertex> PutCorner(MeshCorner c, int k, Mat4 view) => new Corner<Vertex>(Cell(view * Vec4.FromVec3(c.At, 1), k), new Vertex(c.At, c.Normal, c.Color, c.MetalRough));

    static Color? Skin(Func<SdfPoint, SdfSurface> shape, Vec3 at)
    {{
        var s = shape(new SdfPoint(at)).Paint(new Color(0.8f, 0.8f, 0.8f), 0, 0.8f);
        return Lit(at, SdfMarch.Normal(shape, at, 0.002f), s.Rgb, s.Metallic, s.Roughness);
    }}

    static Pixel? Seen(''',1)
print(len(lists),'words'); open(S+out+'/Words.cs','w').write(s)
