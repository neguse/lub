// A shader: a function of the game that the GPU runs. This one runs for every pixel of the screen and answers its color.
// 00b_clear asks the same Wave once in a frame. Here every pixel asks it, with its own place.
// Run: lub samples/00d_shader/Shader00d.csproj
using Lub;
using Lubx;

class Shader00d : IGame
{
    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;
        // Gpu.Pixels makes a value of the function, and Fill.Paint gives it to the GPU with the numbers that it reads, like `time`.
        // The function gets a Vec2 and answers a Color.
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Shine(uv)));
    }

    // uv is where the pixel is: (0, 0) is the upper left corner of the screen, (1, 1) the lower right
    Color Shine(Vec2 uv) => new Color(Wave(time + uv.X * 3), Wave(time + 2 + uv.Y * 3), Wave(time + 4));

    // Goes up and down between 0 and 1
    static float Wave(float t) => 0.5f + 0.5f * Math.Sin(t);
}
