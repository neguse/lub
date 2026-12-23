// A glTF is read when the vertices and indices that it speaks of stand in the bytes that it comes with, whatever else is in the file. When they do not,
// that is an error, because reading them would leave the lists. Each file here is the same triangle with something else in its text.
using Lub;

record struct Change(string From, string To);
// Want: the positions, the normals, the indices, and the texture coordinates and tangents if there are any, or a word of the error.
record struct GltfCase(string Name, List<Change> Changes, string Want);

class TestGltfDamaged : IGame
{
    const string directory = ".lub/gltf-damaged";
    // The buffer has 3 positions, 3 normals and the indices 0 1 2, and what a sparse accessor needs: the places 0 2, and 5 6 7 and 8 9 10 to be put there.
    const string whole = """
        {
        "asset": {"version": "2.0"},
        "buffers": [{"byteLength": 108, "uri": "data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAABAAAAAAAAAAAAAAEBAAAABAAIAAAAAAAIAAACgQAAAwEAAAOBAAAAAQQAAEEEAACBB"}],
        "bufferViews": [
        {"buffer": 0, "byteOffset": 0, "byteLength": 36},
        {"buffer": 0, "byteOffset": 36, "byteLength": 36},
        {"buffer": 0, "byteOffset": 72, "byteLength": 6},
        {"buffer": 0, "byteOffset": 80, "byteLength": 4},
        {"buffer": 0, "byteOffset": 84, "byteLength": 24},
        {"buffer": 0, "byteOffset": 0, "byteLength": 72, "byteStride": 24}
        ],
        "accessors": [
        {"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3"},
        {"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3"},
        {"bufferView": 2, "componentType": 5123, "count": 3, "type": "SCALAR"}
        ],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2}]}]
        }
        """;
    const string positions = """{"bufferView": 0, "componentType": 5126, "count": 3,""";
    const string normals = """{"bufferView": 1, "componentType": 5126, "count": 3,""";
    const string indices = """{"bufferView": 2, "componentType": 5123, "count": 3,""";
    const string lastAccessor = """3, "type": "SCALAR"}""";
    const string firstView = """{"buffer": 0, "byteOffset": 0, "byteLength": 36}""";
    const string mesh = """[{"primitives": [{""";
    const string sparse = """ "sparse": {"count": 2, "indices": {"bufferView": 3, "componentType": 5123}, "values": {"bufferView": 4}},""";

    const string triangle = "0 0 0, 1 0 0, 0 1 0 | 0 0 1, 0 0 2, 0 0 3 | 0 1 2";
    static readonly List<GltfCase> cases = [
        new GltfCase("the whole one", [], triangle),
        new GltfCase("weights without morph targets", [new Change(mesh, """[{"weights": [0.5], "primitives": [{""")], triangle),
        new GltfCase("names of morph targets that are not there", [new Change(mesh, """[{"extras": {"targetNames": ["a"]}, "primitives": [{""")], triangle),
        new GltfCase("an accessor that leaves its view and that nothing uses",
            [new Change(lastAccessor, """3, "type": "SCALAR"}, {"bufferView": 0, "componentType": 5126, "count": 99, "type": "VEC3"}""")], triangle),
        new GltfCase("1 color for the 3 positions, which nobody reads", [
            new Change(lastAccessor, """3, "type": "SCALAR"}, {"bufferView": 0, "componentType": 5126, "count": 1, "type": "VEC3"}"""),
            new Change("""{"POSITION": 0,""", """{"COLOR_0": 3, "POSITION": 0,"""),
        ], triangle),
        new GltfCase("positions that are 24 bytes apart", [new Change(positions, """{"bufferView": 5, "componentType": 5126, "count": 3,""")],
            "0 0 0, 0 1 0, 0 0 2 | 0 0 1, 0 0 2, 0 0 3 | 0 1 2"),
        new GltfCase("sparse positions", [new Change(positions, $"{positions}{sparse}")], "5 6 7, 1 0 0, 8 9 10 | 0 0 1, 0 0 2, 0 0 3 | 0 1 2"),
        new GltfCase("sparse positions over some that are 24 bytes apart",
            [new Change(positions, $"{positions}{sparse}"), new Change(positions, """{"bufferView": 5, "componentType": 5126, "count": 3,""")],
            "5 6 7, 0 1 0, 8 9 10 | 0 0 1, 0 0 2, 0 0 3 | 0 1 2"),
        new GltfCase("sparse positions over nothing",
            [new Change(positions, $"{positions}{sparse}"), new Change(positions, """{"componentType": 5126, "count": 3,""")],
            "5 6 7, 0 0 0, 8 9 10 | 0 0 1, 0 0 2, 0 0 3 | 0 1 2"),
        new GltfCase("sparse indices",
            [new Change(indices, $"{indices}{sparse}"), new Change("""{"bufferView": 4}""", """{"bufferView": 2, "byteOffset": 2}""")],
            "0 0 0, 1 0 0, 0 1 0 | 0 0 1, 0 0 2, 0 0 3 | 1 1 2"),
        new GltfCase("texture coordinates and tangents", [
            new Change(lastAccessor, """3, "type": "SCALAR"}, {"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC2"}, {"bufferView": 5, "componentType": 5126, "count": 3, "type": "VEC4"}"""),
            new Change("""{"POSITION": 0,""", """{"TEXCOORD_0": 3, "TANGENT": 4, "POSITION": 0,"""),
        ], $"{triangle} | 0 0, 1 0, 0 2 | 0 0 0 1, 0 1 0 0, 0 0 2 0"),
        new GltfCase("nothing at all", [new Change("""count": 3,""", """count": 0,""")], " |  | "),

        new GltfCase("1 normal for the 3 positions", [new Change(normals, """{"bufferView": 1, "componentType": 5126, "count": 1,""")], "NORMAL"),
        new GltfCase("texture coordinates of 3 numbers", [new Change(""", "NORMAL": 1}""", """, "TEXCOORD_0": 1}""")], "TEXCOORD_0"),
        new GltfCase("tangents of 3 numbers", [new Change(""", "NORMAL": 1}""", """, "TANGENT": 1}""")], "TANGENT"),
        new GltfCase("an index of a vertex that is not there", [
            new Change(positions, """{"bufferView": 0, "componentType": 5126, "count": 2,"""),
            new Change(normals, """{"bufferView": 1, "componentType": 5126, "count": 2,"""),
        ], "indices"),
        new GltfCase("more positions than the view has", [new Change(positions, """{"bufferView": 0, "componentType": 5126, "count": 4,""")], "POSITION"),
        new GltfCase("a view that leaves its buffer", [new Change(""": 72, "byteLength": 6}""", """: 104, "byteLength": 6}""")], "indices"),
        new GltfCase("positions so far apart that the end is before the beginning",
            [new Change(firstView, """{"buffer": 0, "byteOffset": 0, "byteLength": 36, "byteStride": 9223372036854775807}""")], "POSITION"),
        new GltfCase("a view that begins as far away as can be", [new Change(firstView, """{"buffer": 0, "byteOffset": 9223372036854775807, "byteLength": 36}""")], "POSITION"),
        new GltfCase("positions of 4 numbers", [new Change($"{positions} \"type\": \"VEC3\"", """{"bufferView": 0, "componentType": 5126, "count": 2, "type": "VEC4" """)], "POSITION"),
        new GltfCase("positions of 1 number", [new Change($"{positions} \"type\": \"VEC3\"", $"{positions} \"type\": \"SCALAR\"")], "POSITION"),
        new GltfCase("numbers of a kind that does not exist", [new Change(positions, """{"bufferView": 0, "componentType": 5127, "count": 3,""")], "POSITION"),
        new GltfCase("a place behind the last position",
            [new Change(positions, $"{positions}{sparse}"), new Change(positions, """{"bufferView": 0, "componentType": 5126, "count": 2,""")], "POSITION"),
        new GltfCase("values for the places that leave their view",
            [new Change(positions, $"{positions}{sparse}"), new Change("""{"bufferView": 4}""", """{"bufferView": 4, "byteOffset": 12}""")], "POSITION"),
        new GltfCase("places that are no whole numbers",
            [new Change(positions, $"{positions}{sparse}"), new Change("""{"bufferView": 3, "componentType": 5123}""", """{"bufferView": 4, "componentType": 5126}""")], "POSITION"),
        new GltfCase("indices that are no whole numbers", [new Change(indices, positions)], "indices"),
        new GltfCase("more indices than there is memory for", [new Change(indices, """{"componentType": 5125, "count": 4611686019501129729,""")], "memory"),
        new GltfCase("a buffer whose bytes are not there", [new Change("""uri": "data:""", """name": "data:""")], "POSITION"),
        new GltfCase("compressed vertices", [
            new Change(mesh, """[{"primitives": [{"extensions": {"KHR_draco_mesh_compression": {"bufferView": 0, "attributes": {"POSITION": 0}}}, """),
            new Change(positions, """{"componentType": 5126, "count": 3,"""),
            new Change(normals, """{"componentType": 5126, "count": 3,"""),
            new Change(indices, """{"componentType": 5123, "count": 3,"""),
        ], "compressed"),
        new GltfCase("compressed normals and indices, and positions that are not", [
            new Change(mesh, """[{"primitives": [{"extensions": {"KHR_draco_mesh_compression": {"bufferView": 0, "attributes": {"NORMAL": 0}}}, """),
            new Change(normals, """{"componentType": 5126, "count": 3,"""),
            new Change(indices, """{"componentType": 5123, "count": 3,"""),
        ], "compressed"),
        new GltfCase("indices that are compressed in another way", [
            new Change("""CBB"}],""", """CBB"}, {"byteLength": 6}],"""),
            new Change("""{"buffer": 0, "byteOffset": 72, "byteLength": 6}""",
                """{"buffer": 1, "byteLength": 6, "extensions": {"EXT_meshopt_compression": {"buffer": 0, "byteLength": 6, "byteStride": 2, "count": 3, "mode": "INDICES"}}}"""),
        ], "compressed"),
        new GltfCase("vertices that are compressed in another way", [
            new Change("""uri": "data:""", """name": "data:"""),
            new Change(firstView, """{"buffer": 0, "byteOffset": 0, "byteLength": 36, "extensions": {"EXT_meshopt_compression": {"buffer": 0, "byteLength": 36, "byteStride": 12, "count": 3, "mode": "ATTRIBUTES"}}}"""),
        ], "compressed"),
    ];

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        for (var i = 0; i < cases.Count; i++) Try(cases[i], $"{directory}/{i}.gltf");
        _ = Io.Remove(directory);
        Check.Pass();
    }

    static void Try(GltfCase one, string file)
    {
        var text = whole;
        foreach (var change in one.Changes)
        {
            Check.That(text.Contains(change.From), $"{one.Name}: there is no {change.From}");
            text = text.Replace(change.From, change.To);
        }
        if (Io.SaveText(file, text) is { } reason) Check.Fail($"{file}: {reason}");
        var read = Io.LoadGltf(file);
        var got = read.Status == IoStatus.Ready ? read.Primitives.Select(primitive => Shown(primitive.Mesh)).Join("; ") : $"{read.Status} {read.Error ?? "no error"}";
        Check.That(read.Status == IoStatus.Error ? read.Primitives.Count == 0 && got.Contains(one.Want) : got == one.Want, $"{one.Name}: want {one.Want}, got {got}");
        _ = Io.Remove(file);
    }

    static string Shown(MeshData read)
    {
        var shown = $"{Listed(read.Positions)} | {Listed(read.Normals)} | {read.Indices.Select(index => $"{index}").Join(" ")}";
        if (read.Uvs.Count + read.Tangents.Count == 0) return shown;
        return $"{shown} | {read.Uvs.Select(at => $"{at.X} {at.Y}").Join(", ")} | {read.Tangents.Select(at => $"{at.X} {at.Y} {at.Z} {at.W}").Join(", ")}";
    }

    static string Listed(List<Vec3> all) => all.Select(at => $"{at.X} {at.Y} {at.Z}").Join(", ");
}
