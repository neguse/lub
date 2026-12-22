// Reads textures back, which takes some frames, and compares them.
using Lub;
using LiderCore;

// What came back of a texture
record struct Picture(int Width, int Height, int InkEnd, int Hash);

class TextureReads
{
    // What the keys of the reads begin with
    public required string Key;
    int rounds = 0;
    List<TextureRef> textures = [];
    List<Picture?> pictures = [];

    // Asks for the pixels. What was asked for before is forgotten
    public void Ask(List<TextureRef> asked)
    {
        rounds++;
        textures = asked;
        pictures = [];
        for (var i = 0; i < asked.Count; i++)
        {
            _ = Gfx.RequestRead(KeyOf(i), asked[i], i);
            pictures.Add(null);
        }
    }

    // The face, the front and the back of the one board, each beside that of the other
    public void AskLayers(PanelView one, PanelView other) =>
        Ask([
            Drawn(one.FaceTexture), Drawn(other.FaceTexture),
            Drawn(one.FrontTexture), Drawn(other.FrontTexture),
            Drawn(one.BackTexture), Drawn(other.BackTexture),
        ]);

    public static TextureRef Drawn(TextureRef? texture) => texture ?? throw new Exception("the board is not drawn yet");

    // Takes what has come since the last frame. True when all has come
    public bool Done()
    {
        for (var i = 0; i < pictures.Count; i++)
            if (pictures[i] == null && Gfx.TakeRead(KeyOf(i)) is { } read)
                pictures[i] = PictureOf(read);
        return pictures.All(picture => picture != null);
    }

    public Picture At(int i) => pictures[i] ?? throw new Exception($"texture {i} has not come back");

    public void CheckLayers(string after)
    {
        Test.Check(At(0) == At(1), $"the face layer differs after {after}");
        Test.Check(At(2) == At(3), $"the front layer differs after {after}");
        Test.Check(At(4) == At(5), $"the back layer differs after {after}");
    }

    string KeyOf(int i) => $"{Key}_read_{rounds}_{i}";

    // The hash is made of every byte. The ink ends at the last column that is not transparent
    static Picture PictureOf(TextureRead read)
    {
        var hash = 17;
        var inkEnd = 0;
        for (var y = 0; y < read.Height; y++)
            for (var x = 0; x < read.Width; x++)
            {
                var at = y * read.Stride + x * 4;
                for (var i = 0; i < 4; i++)
                    hash = hash * 31 + read.Pixels.At(at + i);
                if (read.Pixels.At(at + 3) > 0)
                    inkEnd = Math.Max(inkEnd, x);
            }
        return new Picture(read.Width, read.Height, inkEnd, hash);
    }
}
