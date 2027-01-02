// The lamps, and which of them each part of the picture needs.

using Lub;
using Lubx;
using TinySystem;

// At is seen from the camera: x to the right, y up and z into the screen. No light of the lamp comes farther than Reach.
record struct Lamp(Vec3 At, float Reach, Vec3 Color);

// A place that the lamps shine on, seen from the camera.
record struct Place(Vec3 At, Vec3 Normal, Vec3 Color, float Gloss);

// The lowest and the highest x, y and z of a piece of what the camera sees.
record struct Box(Vec3 Low, Vec3 High);

// What the camera sees is cut into 16 x 9 x 48 clusters, which get deeper with the distance. For each of them the GPU finds the lamps that reach it,
// and a pixel asks only for the lamps of the cluster that it shows. A lamp is one bit of an int, so a cluster has one int, a word, for every 32 lamps.
// That would be a test of every lamp for every cluster. So the GPU first finds the lamps of every block of 4 x 3 x 4 clusters, and a cluster tests only
// those of its block.
// `Lens` has the two numbers of the projection that make things smaller with the distance.
record struct Clusters(Vec2 Lens, int Lamps)
{
    const int Across = 16;
    const int Down = 9;
    const int Deep = 48;

    const int BlockWidth = 4;
    const int BlockHeight = 3;
    const int BlockDepth = 4;
    const int BlocksAcross = Across / BlockWidth;
    const int BlocksDown = Down / BlockHeight;
    const int BlocksDeep = Deep / BlockDepth;

    // Where the first layer of clusters ends, and where the last one begins
    const float First = 1;
    const float Last = 50;

    int Words() => (Lamps + 31) / 32;

    public int AllWords() => Across * Down * Deep * Words();

    public int AllBlockWords() => BlocksAcross * BlocksDown * BlocksDeep * Words();

    // ---- Which lamps are in which cluster

    // 32 lamps of a block: a bit is 1 if the light of the lamp comes into the block.
    public int BlockWord(GpuList<Lamp> lamps, int number)
    {
        var (block, word) = (number / Words(), number % Words());
        var (column, row, layer) = (block % BlocksAcross, block / BlocksAcross % BlocksDown, block / (BlocksAcross * BlocksDown));
        var box = BoxOf(column * BlockWidth, row * BlockHeight, layer * BlockDepth, BlockWidth, BlockHeight, BlockDepth);
        var there = Lamps - word * 32;
        return Reaching(box, lamps, word, there < 32 ? (1 << there) - 1 : -1);
    }

    // 32 lamps of a cluster. `blocks` has the words of the blocks.
    public int Word(GpuList<Lamp> lamps, GpuList<int> blocks, int number)
    {
        var (cluster, word) = (number / Words(), number % Words());
        var (column, row, layer) = (cluster % Across, cluster / Across % Down, cluster / (Across * Down));
        var block = (layer / BlockDepth * BlocksDown + row / BlockHeight) * BlocksAcross + column / BlockWidth;
        var near = blocks.At(block * Words() + word);
        return near == 0 ? 0 : Reaching(BoxOf(column, row, layer, 1, 1, 1), lamps, word, near);
    }

    // Of 32 lamps, those whose light comes into the box. Only the ones that are 1 in `among` are tested.
    static int Reaching(Box box, GpuList<Lamp> lamps, int word, int among)
    {
        var reaching = 0;
        for (var left = among; left != 0; left &= left - 1)
        {
            var lowest = left & -left;
            var lamp = lamps.At(word * 32 + PlaceOf(lowest));
            // A little more, so that a place at the very edge of a cluster is not missed when the numbers are rounded
            if (lamp.At.DistanceSq(lamp.At.Clamp(box.Low, box.High)) < lamp.Reach * lamp.Reach * 1.001f) reaching |= lowest;
        }
        return reaching;
    }

    // The box around some clusters: the first column, row and layer, and how many there are from there on.
    Box BoxOf(int column, int row, int layer, int across, int down, int deep)
    {
        var (front, back) = (Front(layer), Front(layer + deep));
        // At the depth 1. y goes up, and the rows go down.
        var (left, right) = ((column * 2f / Across - 1) / Lens.X, ((column + across) * 2f / Across - 1) / Lens.X);
        var (bottom, top) = ((1 - (row + down) * 2f / Down) / Lens.Y, (1 - row * 2f / Down) / Lens.Y);
        return new Box(
            new Vec3(Math.Min(left * front, left * back), Math.Min(bottom * front, bottom * back), front),
            new Vec3(Math.Max(right * front, right * back), Math.Max(top * front, top * back), back));
    }

    // Each layer is as much deeper than the one before it.
    static float Growth() => Math.Log(Last / First) / (Deep - 2);

    // The depth at which a layer begins. The last one goes on for ever.
    static float Front(int layer) => layer == 0 ? 0 : layer == Deep ? 1e6f : First * Math.Exp((layer - 1) * Growth());

    // ---- What a pixel asks

    // The cluster that a pixel shows. (0, 0) is the top left of the picture and (1, 1) the bottom right, and z is how deep the place is.
    public int Of(Vec2 uv, float z)
    {
        var layer = z < First ? 0 : Math.Min((int)(Math.Log(z / First) / Growth()) + 1, Deep - 1);
        return (layer * Down + (int)(uv.Y * Down)) * Across + (int)(uv.X * Across);
    }

    public int Count(GpuList<int> words, int cluster) => Each(words, cluster, 0, (count, lamp) => count + 1);

    // Goes through the lamps of a cluster, from the first to the last: `next` gets what it gave for the lamp before, and the number of this one.
    public A Each<A>(GpuList<int> words, int cluster, A start, Func<A, int, A> next)
    {
        var all = start;
        for (var word = 0; word < Words(); word++)
        {
            for (var left = words.At(cluster * Words() + word); left != 0; left &= left - 1) all = next(all, word * 32 + PlaceOf(left & -left));
        }
        return all;
    }

    // Which bit of an int is the one that is 1: a float keeps the power of two in its bits 23 to 30.
    static int PlaceOf(int bit) => (Bits.OfFloat((float)bit) >> 23 & 255) - 127;
}

static class Light
{
    static float Fraction(float x) => x - Math.Floor(x);

    // Each lamp floats around a place of its own. The places are spread evenly, however many there are.
    public static Lamp LampAt(int i, float time, Mat4 toView, float reach, float strength)
    {
        var home = new Vec3(
            (Fraction(i * 0.8191725f) * 2 - 1) * (Hall.HalfX - 1),
            0.4f + Fraction(i * 0.6710436f) * (Hall.Top - 1.2f),
            (Fraction(i * 0.5497005f) * 2 - 1) * (Hall.HalfZ - 1));
        var pace = 0.4f + Fraction(i * 0.37f) * 0.8f;
        var drift = new Vec3(Math.Sin(time * pace + i), 0.3f * Math.Sin(time * pace * 1.7f + i * 2), Math.Cos(time * pace * 0.8f + i));
        return new Lamp(toView.MulPoint(home + drift), reach * (0.7f + 0.6f * Fraction(i * 0.7320508f)), Hue(Fraction(i * 0.618034f)) * strength);
    }

    static Vec3 Hue(float turn)
    {
        var angle = turn * Math.PI * 2;
        var color = new Vec3(Math.Cos(angle), Math.Cos(angle - 2.1f), Math.Cos(angle + 2.1f)) * 0.5f + Vec3.Splat(0.5f);
        return color * color;
    }

    // The light of all lamps, one after the other.
    public static Vec3 OfAll(Place place, GpuList<Lamp> lamps, int count)
    {
        var light = Vec3.Zero;
        for (var i = 0; i < count; i++) light += Sent(place, lamps.At(i));
        return light;
    }

    // The same light, from the lamps of one cluster alone.
    public static Vec3 OfCluster(Place place, GpuList<Lamp> lamps, Clusters clusters, GpuList<int> words, int cluster) =>
        clusters.Each(words, cluster, Vec3.Zero, (light, lamp) => light + Sent(place, lamps.At(lamp)));

    // What a place sends to the eye of the light of one lamp: scattered as from chalk, and a highlight.
    static Vec3 Sent(Place place, Lamp lamp)
    {
        var way = lamp.At - place.At;
        var squared = way.LengthSq();
        if (squared >= lamp.Reach * lamp.Reach) return Vec3.Zero;
        var toLamp = way / Math.Sqrt(squared);
        var facing = place.Normal.Dot(toLamp);
        if (facing <= 0) return Vec3.Zero;
        // Weaker with the distance, and nothing where the light ends
        var near = 1 - squared / (lamp.Reach * lamp.Reach);
        var half = (toLamp - place.At.Normalize()).Normalize();
        var highlight = Math.Pow(Math.Max(place.Normal.Dot(half), 0), 8 + 120 * place.Gloss) * place.Gloss * 3;
        return lamp.Color * (place.Color + Vec3.Splat(highlight)) * (facing * near * near / (squared + 0.1f));
    }
}
