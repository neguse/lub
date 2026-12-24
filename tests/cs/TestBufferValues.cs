// What Gfx.UseBuffer and Gfx.FrameData take: a value that is not made of numbers alone is an error in every way to run a game.
// It would lie in memory in another way from one to the other, or mean nothing to a shader.
using Lub;

enum BufferKind { Low, High }
record struct BufferPart(byte Small, float Large);
record struct BufferNumbers(BufferPart Part, BufferKind Kind, long Long, double Double, Vec3 At);
record struct BufferPair<T>(T A, T B);
record struct BufferWithBool(float A, bool B);
record struct BufferWithMaybe(int? A);
record struct BufferWithText(string A);
union BufferUnion(int, float);

class TestBufferValues : IGame
{
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        BindingsTestUtil.EmptyMainPass();
        frame++;
        switch (frame)
        {
            case 1:
                List<BufferNumbers> numbers = [new BufferNumbers(new BufferPart(1, 2), BufferKind.High, 3, 4, Vec3.One)];
                _ = Gfx.UseBuffer("numbers", numbers, 1);
                _ = Gfx.FrameData(numbers);
                List<BufferPair<int>> pairs = [new BufferPair<int>(1, 2)];
                _ = Gfx.UseBuffer("pairs", pairs, 1);
                break;
            case 2:
                List<BufferWithBool> bools = [new BufferWithBool(1, true)];
                Refused("a bool");
                _ = Gfx.UseBuffer("bad", bools, 1);
                break;
            case 3:
                List<BufferWithMaybe> maybes = [new BufferWithMaybe(5)];
                Refused("a T?");
                _ = Gfx.UseBuffer("bad", maybes, 1);
                break;
            case 4:
                List<(byte Low, float High)> tuples = [(1, 2)];
                Refused("a tuple");
                _ = Gfx.UseBuffer("bad", tuples, 1);
                break;
            case 5:
                List<BufferWithText> texts = [new BufferWithText("a")];
                Refused("a string");
                _ = Gfx.UseBuffer("bad", texts, 1);
                break;
            case 6:
                List<BufferUnion> unions = [1];
                Refused("a union");
                _ = Gfx.UseBuffer("bad", unions, 1);
                break;
            case 7:
                List<bool> flags = [true];
                Check.Error("a bool in FrameData", "Gfx.FrameData: data must hold numbers, or record structs of numbers alone");
                _ = Gfx.FrameData(flags);
                break;
            default:
                Check.Pass();
                break;
        }
    }

    static void Refused(string what) => Check.Error(what, "Gfx.UseBuffer: data must hold numbers, or record structs of numbers alone");
}
