# Throwaway. sfb_buffers.py: a copy of samples/12_sfb whose things go to the GPU as one buffer and a list of numbers (order), in the place of the C#
# lists that its functions read. Prints the root of the copy, for GAMES of cpu.py and passes.py: GAMES=slang=base,cs=,buffers=<root>=<cs-lib>.
import os, shutil
HERE=os.path.dirname(os.path.abspath(__file__)); REPO=os.path.dirname(os.path.dirname(HERE)); ROOT=HERE+'/run/sfb-root'; TO=ROOT+'/samples/12_sfb'
shutil.rmtree(ROOT, ignore_errors=True); shutil.copytree(REPO+'/samples/12_sfb', TO)
p=TO+'/Sfb12.cs'; s=open(p).read()
def rep(a, b):
    global s
    assert s.count(a)==1, a[:70]; s=s.replace(a, b)
rep('''        var (thingPlaces, thingNormals, thingColors, thingOrder) = (things.Positions, things.Normals, things.Colors, things.Indices);
''','''        var made = Versions.Next();
        var thingCorners = new GpuList<ThingVertex>(Gfx.UseBuffer("sfb_things", Mesh.Interleave(things, MeshLayout.PositionNormalColor), made), things.Positions.Count, false, []);
        var thingOrder = new GpuList<int>(Gfx.UseIndices("sfb_thing_order", things.Indices, made), things.Indices.Count, false, things.Indices);
''')
rep('''        Gpu.Draw(thingOrder.Count, (i, k) => Effects.Cast(Vec4.FromVec3(thingPlaces[thingOrder[i]], 1), toSun), depth => Effects.Packed(depth), Solid);
''','''        Gpu.Draw(thingOrder.Most, (i, k) => Effects.Cast(Vec4.FromVec3(thingCorners.At(i).Position, 1), toSun), depth => Effects.Packed(depth), Solid, order: thingOrder);
''')
rep('''            thingOrder.Count,
            Gpu.Corners((i, k) => Effects.ThingCorner(thingPlaces[thingOrder[i]], thingNormals[thingOrder[i]], thingColors[thingOrder[i]], toView, proj, toSun)),
            Gpu.Pixels<SeenThing, Surface>(seen => Effects.ThingSurface(seen, sun, shadow, texel)),
            Solid);
''','''            thingOrder.Most,
            Gpu.Corners((i, k) => Effects.ThingCorner(thingCorners.At(i).Position, thingCorners.At(i).Normal, thingCorners.At(i).Color, toView, proj, toSun)),
            Gpu.Pixels<SeenThing, Surface>(seen => Effects.ThingSurface(seen, sun, shadow, texel)),
            Solid,
            order: thingOrder);
''')
rep('record struct HeroVertex(', 'record struct ThingVertex(Vec3 Position, float Pad0, Vec3 Normal, float Pad1, Vec3 Color, float Pad2, Vec2 MetalRough, Vec2 Pad3);\nrecord struct HeroVertex(')
open(p,'w').write(s)
open(TO+'/Versions.cs','w').write('static class Versions\n{\n    static int made = 0;\n    public static int Next()\n    {\n        made += 1;\n        return made;\n    }\n}\n')
print(ROOT)
