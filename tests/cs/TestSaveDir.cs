// The save location save/<name>/....
// On native, the native gate runs it with --state-dir and checks that the save destination is save/lub-test/ of the state directory (it saves and reads in one run).
// On web, the verify (A9) opens the page twice with the words save=write and save=read, and checks that the data persists across pages.
// write creates /save in the page's file system first (through the mount top, which the verify gives the top of that file system), and checks that the data still persists in IndexedDB.
// save=mount-fails and save=load-fails are the cases where the save location cannot be set up, and check that both loading and saving are errors.
// mount-fails makes /save a file, and for load-fails the verify makes IndexedDB impossible to open.
// The web save location is Pending until reading from IndexedDB finishes, so both first wait until loading is no longer Pending.
// glTF reads the main file and external buffers from the save location, and returns the material image paths as save/ paths.
// An external buffer whose uri leaves the save location (with .., an absolute path, etc.) is an error for both .gltf and .glb.
// Paths without a name, paths without a file, and paths containing .. are errors.
using Lub;

class TestSaveDir : IGame
{
    const string Path = "save/lub-test/scores.txt";
    string mode = "";
    int frame = 0;
    int step = 0;

    static void Save(string path, string text)
    {
        if (Io.SaveText(path, text) is { } error) Check.Fail($"save to {path}: {error}");
    }

    static void SaveFails(string what, string path, string text)
    {
        var error = Io.SaveText(path, "x") ?? "saved";
        Check.That(error.Contains(text), $"{what}: want an error with '{text}', got '{error}'");
    }

    public void Init()
    {
        mode = Words.Value("save") ?? "";
        if (mode == "write")
            Save("top/save/existing.txt", "x");
        else if (mode == "mount-fails")
            Save("top/save", "x");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (mode == "mount-fails" || mode == "load-fails")
        {
            CheckUnavailable();
            return;
        }
        if (step == 0)
        {
            var file = Io.LoadText(Path);
            if (file.Status == IoStatus.Pending)
            {
                if (frame > 600)
                    Check.Fail("the save directory stayed pending");
                return;
            }
            if (mode == "read")
            {
                Check.That(file.Status == IoStatus.Ready && file.Text == "saved", $"the saved text must be read back, got {file.Status} {file.Text ?? ""}");
                Check.Pass();
                return;
            }
            Save(Path, "saved");
            var savedFile = Io.LoadText(Path);
            Check.That(savedFile.Status == IoStatus.Ready && savedFile.Text == "saved", "the saved text did not round trip");
            CheckGltf();
            var outside = Io.LoadText("save/lub-test/../escape.txt").Status;
            Check.That(outside == IoStatus.Error, "a load out of the save directory must be an error");
            SaveFails("save path without a file", "save/lub-test", "invalid save path");
            SaveFails("save path without a name", "save//scores.txt", "invalid save path");
            SaveFails("save path out of the save directory", "save/lub-test/../escape.txt", "invalid save path");
            step = 1;
        }
        else if (frame > 60 || mode == "")
        {
            // On web, wait a little for the write to IndexedDB to finish before closing
            Check.Pass();
        }
    }

    // 36 bytes: 3 vertices of VEC3 (float).
    // Make each byte of the floats ASCII so that SaveText can write it
    const string GltfBuffer = "????????????????????????????????????";

    static string GltfJson(string bufferUri)
    {
        return $"{{\"asset\":{{\"version\":\"2.0\"}},\"buffers\":[{{\"uri\":\"{bufferUri}\",\"byteLength\":36}}],\"bufferViews\":[{{\"buffer\":0,\"byteLength\":36}}],\"accessors\":[{{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"}}],\"images\":[{{\"uri\":\"texture.png\"}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{\"pbrMetallicRoughness\":{{\"baseColorTexture\":{{\"index\":0}}}}}}],\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0}},\"material\":0}}]}}]}}";
    }

    // A GLB with the JSON chunk padded to 576 bytes.
    // So that SaveText can write it, each byte of the header lengths is also in the ASCII range (total 596 = 0x254, chunk 576 = 0x240).
    static string GltfBinary(string bufferUri)
    {
        var json = GltfJson(bufferUri);
        while (json.ByteCount() < 576)
            json = $"{json} ";
        return $"glTF\u0002\0\0\0T\u0002\0\0@\u0002\0\0JSON{json}";
    }

    static bool IsTriangle(LoadedGltf file) =>
        file.Status == IoStatus.Ready && file.Primitives.Count == 1 && file.Primitives.All(primitive => primitive.Mesh.Positions.Count == 3);

    static void CheckGltf()
    {
        Save("save/lub-test/model.bin", GltfBuffer);
        Save("save/lub-test/model.gltf", GltfJson("model.bin"));
        var meshFile = Io.LoadGltf("save/lub-test/model.gltf");
        Check.That(IsTriangle(meshFile), $"the saved glTF must load, got {meshFile.Status} {meshFile.Error ?? "no error"}");
        foreach (var primitive in meshFile.Primitives)
        {
            var image = primitive.Material is { } material ? material.BaseColorPath ?? "" : "";
            Check.That(image == "save/lub-test/texture.png", $"the image path must stay under save/, got {image}");
        }
        Save("save/lub-test/model.glb", GltfBinary("model.bin"));
        var binaryFile = Io.LoadGltf("save/lub-test/model.glb");
        Check.That(IsTriangle(binaryFile), $"the saved GLB must load, got {binaryFile.Status} {binaryFile.Error ?? "no error"}");

        Save("save/lub-test-other/secret.bin", GltfBuffer);
        List<string> uris = [
            "../lub-test-other/secret.bin",
            "sub/../model.bin",
            "%2e%2e%2flub-test-other%2fsecret.bin",
            "..\\/lub-test-other\\/secret.bin",
            "..\\\\lub-test-other\\\\secret.bin",
            "/lub-test-other/secret.bin",
            "C:/secret.bin",
        ];
        foreach (var uri in uris)
        {
            Save("save/lub-test/escape.gltf", GltfJson(uri));
            var gltf = Io.LoadGltf("save/lub-test/escape.gltf");
            Check.That(gltf.Status == IoStatus.Error && (gltf.Error ?? "").Contains("external uri not allowed"), $".gltf buffer uri {uri} must be an error, got {gltf.Status} {gltf.Error ?? "no error"}");
            Save("save/lub-test/escape.glb", GltfBinary(uri));
            var glb = Io.LoadGltf("save/lub-test/escape.glb");
            Check.That(glb.Status == IoStatus.Error && (glb.Error ?? "").Contains("external uri not allowed"), $".glb buffer uri {uri} must be an error, got {glb.Status} {glb.Error ?? "no error"}");
        }
    }

    void CheckUnavailable()
    {
        var file = Io.LoadText(Path);
        if (file.Status == IoStatus.Pending)
        {
            if (frame > 600)
                Check.Fail("the save directory stayed pending");
            return;
        }
        Check.That(file.Status == IoStatus.Error && file.Error == "the save directory is not available", $"load: {file.Status} {file.Error ?? "no error"}");
        SaveFails("save to an unavailable save directory", Path, "the save directory is not available");
        Check.Pass();
    }

}
