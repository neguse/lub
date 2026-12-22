// What the objects need to draw themselves. Each of them is a cube with sides of 1, stretched and colored.
// Each calls Gfx.Draw in a method of its own: lider shows that line for what is picked in the picture.
// The screen is seen by one camera. In XR there is a view for each eye, and the game stands small in front of the player.
using Lub;
using Lubx;

// Where a picture of the game goes, and from where it is seen
record struct View(TextureRef Target, Mat4 Camera, ShaderRef Shader)
{
    public List<Binding> Cube(Mat4 model, Color color) => [new Binding("mvp", Camera * model), new Binding("color", color)];
}

class Render
{
    public const int CubeVertices = 36;
    public static readonly DrawOptions Options = new DrawOptions { Cull = GfxCull.None };
    public static readonly Color Background = new Color(0.05f, 0.05f, 0.15f);

    // There are no vertices to read: the number of a vertex says on which side of the cube it is and in which corner.
    // The sides are not equally bright.
    const string Vs = """
        struct Uniforms { float4x4 mvp; float4 color; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float4 color : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          uint face = vid / 6;
          uint k = vid % 6;
          float a = (k == 1 || k == 4 || k == 5) ? 0.5 : -0.5;
          float b = (k == 2 || k == 3 || k == 5) ? 0.5 : -0.5;
          float s = (face & 1) != 0 ? 0.5 : -0.5;
          uint axis = face >> 1;
          float3 p = axis == 0 ? float3(s, a, b) : (axis == 1 ? float3(a, s, b) : float3(a, b, s));
          float shade = axis == 1 ? (s > 0 ? 1.0 : 0.45) : (axis == 0 ? 0.7 : 0.85);
          VSOut o;
          o.pos = mul(u.mvp, float4(p, 1.0));
          o.color = float4(u.color.rgb * shade, u.color.a);
          return o;
        }
        """;

    const string Fs = """
        struct FSIn { float4 color : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return i.color; }
        """;

    XrAnchor anchor = new XrAnchor { };

    // Where to draw in this frame: the screen, or both eyes. Empty when XR can not show this frame.
    public List<View> Views()
    {
        var shader = Gfx.UseShader("flappy_cube", Vs, Fs, 1);
        if (!Xr.Active())
        {
            var camera = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 0, -8), Target = Vec3.Zero });
            return [new View(Gfx.MainTex, camera, shader)];
        }

        if (Xr.View(XrEye.Left, 0.05f, 100) is not { } left || Xr.View(XrEye.Right, 0.05f, 100) is not { } right) return [];
        if (!anchor.IsSet()) anchor.Recenter(left, right);
        // 1 of the game is 0.18 m. It stands 2.6 m in front of the eyes, which is -z as in OpenXR, and a little lower.
        var world = Mat4.Translate(new Vec3(0, -0.15f, -2.6f)) * Mat4.Scale(Vec3.Splat(0.18f));
        return [
            new View(left.Target, anchor.ViewProjection(left) * world, shader),
            new View(right.Target, anchor.ViewProjection(right) * world, shader),
        ];
    }
}
