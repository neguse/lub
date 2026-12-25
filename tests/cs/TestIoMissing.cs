// Loading a file that is not present is an error ("missing") on the first call, and the body is null.
// Neither native nor web returns pending (web places readable files in MEMFS before startup).
using Lub;

class TestIoMissing : IGame
{
    const string Missing = "data/no_such_file";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var text = Io.LoadText($"{Missing}.txt");
        Check.That(text.Text == null && text.Status == IoStatus.Error && text.Error == "missing", $"load_text: {text.Error ?? "no error"}");
        var bytes = Io.LoadBytes($"{Missing}.bin");
        Check.That(bytes.Data == null && bytes.Status == IoStatus.Error && bytes.Error == "missing", $"load_bytes: {bytes.Error ?? "no error"}");
        var mesh = Io.LoadGltf($"{Missing}.gltf");
        Check.That(mesh.Primitives.Count == 0 && mesh.Status == IoStatus.Error && mesh.Error == "missing", $"load_gltf: {mesh.Error ?? "no error"}");
        var png = Png.Load($"{Missing}.png");
        Check.That(png.Pixels == null && png.Status == IoStatus.Error && png.Error == "missing", $"png.load: {png.Error ?? "no error"}");
        Check.Pass();
    }
}
