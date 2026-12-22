// Reads textures back, which takes some frames, and compares them.
using Lub;
using LiderCore;

// What came back of a texture
record struct Picture(int Width, int Height, int InkEnd, int Hash);

class TextureReads
{
    public required string Key;
    List<TextureRef> textures = [];
    // What has come back, in the order of textures
    List<Picture> pictures = [];

    // Asks for the pixels. What came before is forgotten
    public void Ask(List<TextureRef> asked)
    {
        textures = asked;
        pictures = [];
        AskNext();
    }

    // One at a time: reading a picture through takes long, and a Frame may not
    void AskNext()
    {
        if (pictures.Count < textures.Count)
            Gfx.RequestRead(Key, textures[pictures.Count], pictures.Count);
    }

    // The face, the front, the back and the values of the one board, each beside that of the other
    public void AskLayers(PanelView one, PanelView other) =>
        Ask([
            Drawn(one.FaceTexture), Drawn(other.FaceTexture),
            Drawn(one.FrontTexture), Drawn(other.FrontTexture),
            Drawn(one.BackTexture), Drawn(other.BackTexture),
            Drawn(one.ValuesTexture), Drawn(other.ValuesTexture),
        ]);

    public static TextureRef Drawn(TextureRef? texture) => texture ?? throw new Exception("the board is not drawn yet");

    // Takes what has come since the last frame. True when all has come
    public bool Done()
    {
        if (pictures.Count < textures.Count && Gfx.TakeRead(Key) is { } read)
        {
            pictures.Add(PictureOf(read));
            AskNext();
        }
        return pictures.Count == textures.Count;
    }

    public Picture At(int i) => pictures[i];

    public void CheckLayers(string after)
    {
        Test.Check(At(0) == At(1), $"the face layer differs after {after}");
        Test.Check(At(2) == At(3), $"the front layer differs after {after}");
        Test.Check(At(4) == At(5), $"the back layer differs after {after}");
        Test.Check(At(6) == At(7), $"the values layer differs after {after}");
    }

    // The hash is made of every byte. The ink ends at the last column that is not transparent
    static Picture PictureOf(TextureRead read)
    {
        var bytes = read.Pixels.ToList();
        var hash = 17;
        var inkEnd = 0;
        for (var y = 0; y < read.Height; y++)
            for (var x = 0; x < read.Width; x++)
            {
                var at = y * read.Stride + x * 4;
                for (var i = 0; i < 4; i++)
                    hash = hash * 31 + bytes[at + i];
                if (bytes[at + 3] > 0)
                    inkEnd = Math.Max(inkEnd, x);
            }
        return new Picture(read.Width, read.Height, inkEnd, hash);
    }
}
