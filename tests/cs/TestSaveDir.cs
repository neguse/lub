// The save location save/<name>/....
// On native, the native gate runs it with --state-dir and checks that the save destination is save/lub-test/ of the state directory (it saves and reads in one run).
// On web, the verify (A9) opens the page twice with LUB_SAVE_TEST=write and read, and checks that the data persists across pages.
// write creates /save in the page's file system first (through the mount top, which the verify gives the top of that file system), and checks that the data still persists in IndexedDB.
// LUB_SAVE_TEST=mount-fails and load-fails are the cases where the save location cannot be set up, and check that both loading and saving are errors.
// mount-fails makes /save a file, and for load-fails the verify makes IndexedDB impossible to open.
// The web save location is Pending until reading from IndexedDB finishes, so both first wait until loading is no longer Pending.
// glTF reads the main file and external buffers from the save location, and returns the material image paths as save/ paths.
// An external buffer whose uri leaves the save location (with .., an absolute path, etc.) is an error for both .gltf and .glb.
// Paths without a name, paths without a file, and paths containing .. are errors.
using System;
using Lub;
using TinySystem.Text;

public static class TestSaveDir
{
    const string path = "save/lub-test/scores.txt";
    static readonly string? mode = Environment.GetEnvironmentVariable("LUB_SAVE_TEST");
    static int frame, step;

    public static void OnInit()
    {
        if (mode == "write")
            Io.SaveText("top/save/existing.txt", "x");
        else if (mode == "mount-fails")
            Io.SaveText("top/save", "x");
    }

    public static void OnFrame(float dt)
    {
        Check.Frame();
        frame++;
        if (mode == "mount-fails" || mode == "load-fails")
        {
            CheckUnavailable();
            return;
        }
        if (step == 0)
        {
            Io.LoadText(path, out var text, out _, out var status, out _);
            if (status == Io.Status.Pending)
            {
                if (frame > 600)
                    Check.Fail("the save directory stayed pending");
                return;
            }
            if (mode == "read")
            {
                Check.That(status == Io.Status.Ready && text == "saved", "the saved text must be read back, got " + status + " " + text);
                Check.Pass();
                return;
            }
            Io.SaveText(path, "saved");
            Io.LoadText(path, out var saved, out _, out var ready, out _);
            Check.That(ready == Io.Status.Ready && saved == "saved", "the saved text did not round trip");
            CheckGltf();
            Io.LoadText("save/lub-test/../escape.txt", out _, out _, out var outside, out _);
            Check.That(outside == Io.Status.Error, "a load out of the save directory must be an error");
            step = 1;
        }
        else if (step == 1)
        {
            step = 2;
            Check.Error("save path without a file", "io.save_text");
            Io.SaveText("save/lub-test", "x");
        }
        else if (step == 2)
        {
            step = 3;
            Check.Error("save path without a name", "io.save_text");
            Io.SaveText("save//scores.txt", "x");
        }
        else if (step == 3)
        {
            step = 4;
            Check.Error("save path out of the save directory", "io.save_text");
            Io.SaveText("save/lub-test/../escape.txt", "x");
        }
        else if (frame > 60 || mode == null)
        {
            // On web, wait a little for the write to IndexedDB to finish before closing
            Check.Pass();
        }
    }

    // 36 bytes: 3 vertices of VEC3 (float).
    // Make each byte of the floats ASCII so that SaveText can write it
    const string gltfBuffer = "????????????????????????????????????";

    static string GltfJson(string bufferUri)
    {
        return "{\"asset\":{\"version\":\"2.0\"},"
            + "\"buffers\":[{\"uri\":\"" + bufferUri + "\",\"byteLength\":36}],"
            + "\"bufferViews\":[{\"buffer\":0,\"byteLength\":36}],"
            + "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"}],"
            + "\"images\":[{\"uri\":\"texture.png\"}],"
            + "\"textures\":[{\"source\":0}],"
            + "\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}}}],"
            + "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"material\":0}]}]}";
    }

    // A GLB with the JSON chunk padded to 576 bytes.
    // So that SaveText can write it, each byte of the header lengths is also in the ASCII range (total 596 = 0x254, chunk 576 = 0x240).
    static string GltfBinary(string bufferUri)
    {
        var json = GltfJson(bufferUri);
        while (new Utf8Bytes(json).Length < 576)
            json += " ";
        return "glTF\u0002\0\0\0T\u0002\0\0@\u0002\0\0JSON" + json;
    }

    static void CheckGltf()
    {
        Io.SaveText("save/lub-test/model.bin", gltfBuffer);
        Io.SaveText("save/lub-test/model.gltf", GltfJson("model.bin"));
        Io.LoadGltf("save/lub-test/model.gltf", out var mesh, out _, out var status, out var error);
        Check.That(status == Io.Status.Ready && mesh != null && mesh.Mesh.VertCount == 3, "the saved glTF must load, got " + status + " " + error);
        Check.That(mesh!.Material!.BaseColorPath == "save/lub-test/texture.png", "the image path must stay under save/, got " + mesh.Material.BaseColorPath);
        Io.SaveText("save/lub-test/model.glb", GltfBinary("model.bin"));
        Io.LoadGltf("save/lub-test/model.glb", out var binary, out _, out var binaryStatus, out var binaryError);
        Check.That(binaryStatus == Io.Status.Ready && binary != null && binary.Mesh.VertCount == 3, "the saved GLB must load, got " + binaryStatus + " " + binaryError);

        Io.SaveText("save/lub-test-other/secret.bin", gltfBuffer);
        var uris = new string[]
        {
            "../lub-test-other/secret.bin",
            "sub/../model.bin",
            "%2e%2e%2flub-test-other%2fsecret.bin",
            "..\\/lub-test-other\\/secret.bin",
            "..\\\\lub-test-other\\\\secret.bin",
            "/lub-test-other/secret.bin",
            "C:/secret.bin",
        };
        foreach (var uri in uris)
        {
            Io.SaveText("save/lub-test/escape.gltf", GltfJson(uri));
            Io.LoadGltf("save/lub-test/escape.gltf", out _, out _, out var gltfStatus, out var gltfError);
            Check.That(gltfStatus == Io.Status.Error && gltfError != null && gltfError.Contains("external uri not allowed"), ".gltf buffer uri " + uri + " must be an error, got " + gltfStatus + " " + gltfError);
            Io.SaveText("save/lub-test/escape.glb", GltfBinary(uri));
            Io.LoadGltf("save/lub-test/escape.glb", out _, out _, out var glbStatus, out var glbError);
            Check.That(glbStatus == Io.Status.Error && glbError != null && glbError.Contains("external uri not allowed"), ".glb buffer uri " + uri + " must be an error, got " + glbStatus + " " + glbError);
        }
    }

    static void CheckUnavailable()
    {
        Io.LoadText(path, out _, out _, out var status, out var error);
        if (status == Io.Status.Pending)
        {
            if (frame > 600)
                Check.Fail("the save directory stayed pending");
            return;
        }
        if (step == 0)
        {
            step = 1;
            Check.That(status == Io.Status.Error && error == "the save directory is not available", "load: " + status + " " + error);
            Check.Error("save to an unavailable save directory", "io.save_text: the save directory is not available");
            Io.SaveText(path, "x");
            return;
        }
        Check.Pass();
    }


    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
