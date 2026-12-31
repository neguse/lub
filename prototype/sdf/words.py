# Throwaway. words.py: writes words/Words.cs from the cases of same/Same.cs. Every word of the vocabulary, drawn by ray marching on the GPU, and the same function asked by the CPU for some of the pixels.
import os, re
S=os.path.dirname(os.path.abspath(__file__))+'/'
cases=[]
for l in open(S+'same/Same.cs'):
    m=re.match(r'\s*Case\("(\w+)", (.*), p => (.*)\);\s*$', l)
    if m: cases.append(m.groups())
import sys
hard=[
 ('twist_hard','Sdf.Box(half).Twist(4)','p.Twist(4).Box(half)'),
 ('bend_hard','Sdf.Box(new Vec3(0.9f, 0.15f, 0.3f)).Bend(1.6f)','p.Bend(1.6f).Box(new Vec3(0.9f, 0.15f, 0.3f))'),
 ('displace_hard','Sdf.Sphere(0.7f).Displace(0.2f, 5, 3, 2)','p.Displace(0.2f, 5, 3, 2, q => q.Sphere(0.7f))'),
 ('repeat_off','Sdf.Sphere(0.1f).Move(new Vec3(0.15f, 0.1f, 0.1f)).Repeat(new Vec3(0.5f, 0.5f, 0.5f), 2, 1, 2)','p.Repeat(new Vec3(0.5f, 0.5f, 0.5f), 2, 1, 2).Move(new Vec3(0.15f, 0.1f, 0.1f)).Sphere(0.1f)'),
 ('polar_off','Sdf.Box(new Vec3(0.05f, 0.4f, 0.05f)).Move(new Vec3(0.7f, 0, 0.3f)).PolarRepeat(5)','p.PolarRepeat(5).Move(new Vec3(0.7f, 0, 0.3f)).Box(new Vec3(0.05f, 0.4f, 0.05f))'),
 ('pipe_in_chamfer','one.Pipe(two, 0.08f).IntersectChamfer(Sdf.Sphere(0.6f), 0.05f)','One(p).Pipe(Two(p), 0.08f).IntersectChamfer(p.Sphere(0.6f), 0.05f)'),
]
if 'hard' in sys.argv: cases=hard
careful='careful' in sys.argv; out=[a[4:] for a in sys.argv if a.startswith('out=')][0]
print(len(cases),'words')
draw=''.join(f'        Gpu.DrawWith(SdfMarch.Corners, Gpu.Corners((i, k) => Placed(SdfMarch.Corner(i, Low, High, view), {k})), Gpu.Pixels<Vec3, Pixel>(back => Seen(SdfMarch.Hit(p => {f}, Low, High, Eye, back), view)), new DrawOptions {{ }});\n' for k,(n,t,f) in enumerate(cases))
ask=''.join(f'            case {k}: Ask({k}, "{n}", back => Seen(SdfMarch.Hit(p => {f}, Low, High, Eye, back), view)); break;\n' for k,(n,t,f) in enumerate(cases))
mesh=''.join(f'            {k} => {t},\n' for k,(n,t,f) in enumerate(cases))
names=''.join(l for l in open(S+'same/Same.cs') if re.match(r'        var (a|b|by|axis|red|blue|half|one|two) = ',l))
light=''.join(l for l in names.splitlines(True) if 'Sdf.' not in l)
import os,shutil
os.makedirs(S+out,exist_ok=True); shutil.copy(S+'march/Harbor.csproj',S+out+'/Words.csproj')
text='''// Throwaway, written by words.py.
using Lub;
using Lubx;
using TinySystem;

class Words : IGame
{
    static readonly Vec3 Eye = new Vec3(1.6f, 1.9f, -4.4f);
    static readonly Vec3 Low = new Vec3(-1.5f, -1.5f, -1.5f);
    static readonly Vec3 High = new Vec3(1.5f, 1.5f, 1.5f);
    const int Columns = 10;
    const int Rows = 6;
    const int Rays = 24;
    int frame = 0;
    bool isMesh = false; // drawn from the mesh of the tree and not by ray marching
    List<Mesh3d> meshes = [];

    public void Init() { }

    static Mat4 View() => Mat4.PerspectiveLh(0.62f, 128f / 120, 0.1f, 50) * Mat4.LookAtLh(Eye, Vec3.Zero, Vec3.Up);

    // Into the cell of the picture
    static Vec4 Cell(Vec4 at, int k) => new Vec4((at.X + at.W * (2 * (k % Columns) + 1 - Columns)) / Columns, (at.Y + at.W * (Rows - 1 - 2 * (k / Columns))) / Rows, at.Z, at.W);

    static Corner<Vec3> Placed(Corner<Vec3> corner, int k) => corner with { At = Cell(corner.At, k) };

    static Color Lit(Vec3 at, Vec3 normal, Vec3 rgb, float metallic, float roughness)
    {
        var sun = new Vec3(0.5f, 0.7f, -0.5f).Normalize();
        var halfway = ((Eye - at).Normalize() + sun).Normalize();
        var light = Math.Max(normal.Dot(sun), 0) * 0.75f + 0.25f;
        var glint = Math.Pow(Math.Max(normal.Dot(halfway), 0), 4 + 60 * (1 - roughness)) * (0.15f + 0.4f * metallic);
        return new Color(rgb.X * light + glint, rgb.Y * light + glint, rgb.Z * light + glint);
    }

    static Pixel? Seen(SdfHit? hit, Mat4 view)
    {
        if (hit is not { } there) return null;
        var s = there.Surface.Paint(new Color(0.8f, 0.8f, 0.8f), 0, 0.8f);
        return new Pixel(Lit(there.At, there.Normal, s.Rgb, s.Metallic, s.Roughness), SdfMarch.Depth(there.At, view));
    }

    // Asks on the CPU for the middle of some pixels
    void Ask(int k, string name, Func<Vec3, Pixel?> pixel)
    {
        var far = View().Inverse();
        for (var j = 0; j < Rays; j++)
        {
            for (var i = 0; i < Rays; i++)
            {
                var (x, y) = (i * 5 + 4, j * 5 + 2);
                var on = far * new Vec4((x + 0.5f) / 64 - 1, 1 - (y + 0.5f) / 60, 1, 1);
                var way = new Vec3(on.X / on.W, on.Y / on.W, on.Z / on.W) - Eye;
                var a = (Low - Eye) / way;
                var b = (High - Eye) / way;
                var (enter, leave) = (a.Min(b), a.Max(b));
                var last = Math.Min(leave.X, Math.Min(leave.Y, leave.Z));
                if (Math.Max(enter.X, Math.Max(enter.Y, enter.Z)) > last) continue;
                if (pixel(Eye + way * last) is { } there) Console.WriteLine($"{name} {k % Columns * 128 + x} {k / Columns * 120 + y} {there.Color.R} {there.Color.G} {there.Color.B}");
                else Console.WriteLine($"{name} {k % Columns * 128 + x} {k / Columns * 120 + y} none");
            }
        }
    }

    static SdfSurface One(SdfPoint p) => p.Box(new Vec3(0.5f, 0.3f, 0.4f)).Paint(new Color(0.9f, 0.2f, 0.1f), 1, 0.3f);
    static SdfSurface Two(SdfPoint p) => p.Move(new Vec3(0.2f, -0.1f, 0.3f)).Sphere(0.45f).Paint(new Color(0.1f, 0.3f, 0.8f), 0, 0.6f);

    public void Frame(float dt)
    {
'''+light+'''        var view = View();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(1, 0, 1) });
        if (isMesh) DrawMeshes(view);
        else
        {
'''+draw.replace('        Gpu','            Gpu')+'''        }
        Gfx.EndPass();
        switch (frame)
        {
'''+ask+'''            default: break;
        }
        frame++;
    }

    void DrawMeshes(Mat4 view)
    {
        for (var k = meshes.Count; k < '''+str(len(cases))+'''; k++)
        {
            var mesh = new Mesh3d { Key = $"word {k}" };
            mesh.SetSdf(Tree(k), 64);
            meshes.Add(mesh);
        }
        for (var n = 0; n < meshes.Count; n++)
        {
            if (meshes[n].Data is not { } data) continue;
            Gpu.Draw(data.Indices.Count, (i, k) => Placed3(data.Positions[data.Indices[i]], data.Normals[data.Indices[i]], data.Colors[data.Indices[i]], data.MetalRough[data.Indices[i]], view, n),
                v => Lit(v.At, v.Normal.Normalize(), v.Rgb, v.MetalRough.X, v.MetalRough.Y), new DrawOptions { Cull = GfxCull.None });
        }
    }

    static Corner<Vertex> Placed3(Vec3 at, Vec3 normal, Vec3 rgb, Vec2 metalRough, Mat4 view, int k) => new Corner<Vertex>(Cell(view * Vec4.FromVec3(at, 1), k), new Vertex(at, normal, rgb, metalRough));

    static SdfShape Tree(int k)
    {
'''+names+'''        return k switch
        {
'''+mesh+'''            _ => Sdf.Sphere(0.1f),
        };
    }
}

record struct Vertex(Vec3 At, Vec3 Normal, Vec3 Rgb, Vec2 MetalRough);
'''
if careful: text=text.replace('SdfMarch.Hit(','Careful.Hit(')+'''
// The same ray, in steps so small that it can not jump over anything
static class Careful
{
    static float? March(Func<SdfPoint, SdfSurface> shape, Vec3 from, Vec3 way, float near, float far)
    {
        var t = near;
        for (var i = 0; i < 6000; i++)
        {
            if (t > far) return null;
            var gap = shape(new SdfPoint(from + way * t)).Distance;
            if (gap < t * 0.0004f) return t;
            t += Math.Max(Math.Min(gap * 0.1f, 0.004f), 0.0004f);
        }
        return null;
    }

    public static SdfHit? Hit(Func<SdfPoint, SdfSurface> shape, Vec3 low, Vec3 high, Vec3 eye, Vec3 back)
    {
        var to = back - eye;
        var far = to.Length();
        var way = to * (1 / far);
        var a = (low - eye) / way;
        var b = (high - eye) / way;
        var near = a.Min(b);
        if (March(shape, eye, way, Math.Max(Math.Max(near.X, 0.05f), Math.Max(near.Y, near.Z)), far) is not { } t) return null;
        var at = eye + way * t;
        return new SdfHit(at, SdfMarch.Normal(shape, at, t * 0.0005f), shape(new SdfPoint(at)));
    }
}
'''
open(S+out+'/Words.cs','w').write(text)
