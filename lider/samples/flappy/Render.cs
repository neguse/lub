// Drawing. Every object is drawn as a stretched unit cube, and each object calls Gfx.Draw in its own Draw.
// Non-VR draws to main_tex with a camera looking from the side; XR draws into the eye passes, scaled down and placed in front of the eyes.
using Lub;
using Lubx;

static class Render
{
    public static readonly List<float> BirdColor = [
        1.0f,
        0.8f,
        0.2f,
        1,
    ];
    public static readonly List<float> DeadColor = [
        0.9f,
        0.3f,
        0.25f,
        1,
    ];
    public static readonly List<float> PipeColor = [
        0.35f,
        0.8f,
        0.4f,
        1,
    ];
    public static readonly List<float> GroundColor = [
        0.45f,
        0.35f,
        0.25f,
        1,
    ];
    public static readonly DrawOptions Opts = new DrawOptions {
        Depth = true,
        Cull = GfxCull.None,
    };

    static readonly XrAnchor anchor = new XrAnchor { };
    static readonly List<float> eyeVp = Lists.Repeat(0.0f, 16);
    static readonly Color background = new Color(0.05f, 0.05f, 0.15f);

    // No vertex data; the face (6 vertices each) and corner are derived from the vertex index. Brightness varies per face
    const string Vs =
        """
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
    const string Fs =
        """
            struct FSIn { float4 color : COLOR; };
            [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return i.color; }

            """;

    public static List<Binding> Cube(Mat4 mvp, List<float> color)
    {
        List<Binding> bindings = [new Binding("mvp", mvp), new Binding("color", color)];
        return bindings;
    }

    public static void Frame()
    {
        var sh = Gfx.UseShader("flappy_cube", Vs, Fs, 1);
        // TODO(tcs): Shader of DrawOptions is gone
        Opts.Shader = sh;
        if (!Xr.Active())
        {
            var vp = Camera3d.Vp(
                new Camera3dOptions {
                    Eye = new Vec3(0, 0, -8),
                    Target = new Vec3(0, 0, 0),
                }
            );
            Gfx.BeginPass(
                new PassOptions { Target = Gfx.MainTex, ClearColor = background }
            );
            Flappy.Draw(vp);
            Gfx.EndPass();
            return;
        }
        var leftOrNull = Xr.View(XrEye.Left, 0.05f, 100);
        var rightOrNull = Xr.View(XrEye.Right, 0.05f, 100);
        if (leftOrNull is not { } left || rightOrNull is not { } right)
            return;
        if (!anchor.IsSet())
            anchor.Recenter(left, right);
        // In the reference space, -z is forward, as in OpenXR. 1 game unit is 0.18 m, placed slightly below eye height, 2.6 m ahead
        var world =
            Mat4.Translate(new Vec3(0, -0.15f, -2.6f))
            * Mat4.Scale(new Vec3(0.18f, 0.18f, 0.18f));
        List<XrView> views = [left, right];
        foreach (var view in views)
        {
            // TODO(tcs): var eyeVp = anchor.ViewProjection(view); gives a Mat4
            anchor.ViewProjection(view, eyeVp);
            List<float> values = [];
            foreach (var v in eyeVp)
                values.Add(v);
            var vp = Mat4.FromList(values, 0);
            Gfx.BeginPass(
                new PassOptions { Target = view.Target, ClearColor = background }
            );
            Flappy.Draw(vp * world);
            Gfx.EndPass();
        }
    }
}
