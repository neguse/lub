// A glTF whose parts do not fit together is an error, because its vertices and indices could not be read without leaving its lists.
// All of the files hold one triangle: test_gltf_normals.gltf has 1 normal for the 3 positions, and test_gltf_indices.gltf an index of 300.
using Lub;

class TestGltfDamaged : IGame
{
    static readonly List<string> damaged = ["data/test_gltf_normals.gltf", "data/test_gltf_indices.gltf"];

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var whole = Io.LoadGltf("data/test_gltf_whole.gltf");
        Check.That(whole.Primitives.Count == 1 && whole.Primitives[0].Mesh.Normals.Count == 3, $"the whole one does not load: {whole.Error ?? "no error"}");
        foreach (var path in damaged)
        {
            var read = Io.LoadGltf(path);
            Check.That(read.Status == IoStatus.Error && read.Primitives.Count == 0, $"{path} loads");
            Check.That(read.Error is { } error && error.Contains("damaged"), $"{path}: {read.Error ?? "no error"}");
        }
        Check.Pass();
    }
}
