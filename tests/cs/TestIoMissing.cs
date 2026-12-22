// Loading a file that is not present is an error ("missing") on the first call, and the body is null.
// Neither native nor web returns pending (web places readable files in MEMFS before startup).
using Lub;

class TestIoMissing : IGame
{
    const string missing = "data/no_such_file";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var text = Io.LoadText($"{missing}.txt");
        Check.That(text.Text == null && text.Status == IoStatus.Error && text.Error == "missing", $"load_text: {text.Error ?? "no error"}");
        var bytes = Io.LoadBytes($"{missing}.bin");
        Check.That(bytes.Data == null && bytes.Status == IoStatus.Error && bytes.Error == "missing", $"load_bytes: {bytes.Error ?? "no error"}");
        var mesh = Io.LoadGltf($"{missing}.gltf");
        Check.That(mesh.Primitives.Count == 0 && mesh.Status == IoStatus.Error && mesh.Error == "missing", $"load_gltf: {mesh.Error ?? "no error"}");
        var png = Png.Load($"{missing}.png");
        Check.That(png.Pixels == null && png.Status == IoStatus.Error && png.Error == "missing", $"png.load: {png.Error ?? "no error"}");
        Check.Pass();
    }
}
