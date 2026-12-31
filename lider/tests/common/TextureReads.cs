// Reads textures back, which takes some frames, and compares them.
using Lub;
using LiderCore;

// What came back of a texture
record struct Picture(int Width, int Height, int InkEnd, int Hash);

class TextureReads
{
    public required string Key;
    List<TextureRef> textures = [];
    // Only the pixels in it count (all if there is none)
    PixelRect? area = null;
    // What has come back, in the order of textures
    List<Picture> pictures = [];

    // Asks for the pixels. What came before is forgotten
    public void Ask(List<TextureRef> asked, PixelRect? area = null)
    {
        textures = asked;
        this.area = area;
        pictures = [];
        AskNext();
    }

    // One at a time: reading a picture through takes long, and a Frame may not
    void AskNext()
    {
        if (pictures.Count < textures.Count)
            Gfx.RequestRead(Key, textures[pictures.Count], pictures.Count);
    }

    // The layers of the one board, each beside that of the other. That in front of the text is there only while something covers this
    public const int Values = 6;
    public const int Cover = 8;
    public void AskLayers(PanelView one, PanelView other)
    {
        Test.Check(one.CoverTexture != null == (other.CoverTexture != null), "something covers the text of only one of the boards");
        List<TextureRef> both = [
            Drawn(one.FaceTexture), Drawn(other.FaceTexture),
            Drawn(one.FrontTexture), Drawn(other.FrontTexture),
            Drawn(one.BackTexture), Drawn(other.BackTexture),
            Drawn(one.ValuesTexture), Drawn(other.ValuesTexture),
        ];
        if (one.CoverTexture is { } cover)
            both = [.. both, cover, Drawn(other.CoverTexture)];
        Ask(both);
    }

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
        Test.Check(At(Values) == At(Values + 1), $"the values layer differs after {after}");
        Test.Check(pictures.Count <= Cover || At(Cover) == At(Cover + 1), $"what covers the text differs after {after}");
    }

    // The hash is made of every byte of the pixels that count. The ink ends at the last column that is not transparent
    Picture PictureOf(TextureRead read)
    {
        var bytes = read.Pixels.ToList();
        var hash = 17;
        var inkEnd = 0;
        var from = area ?? new PixelRect { X = 0, Y = 0, W = read.Width, H = read.Height };
        for (var y = (int)from.Y; y < Math.Min(read.Height, (int)(from.Y + from.H)); y++)
            for (var x = (int)from.X; x < Math.Min(read.Width, (int)(from.X + from.W)); x++)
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
