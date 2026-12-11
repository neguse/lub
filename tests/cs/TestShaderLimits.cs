// A declaration that exceeds the number of bindings one shader can have (2 uniform blocks, 8 textures, 4 storage buffers, 4 storage textures; vertex and fragment combined) is an error that names the limit.
// A shader exactly at the limit can be created.
using System;
using System.Collections.Generic;
using Lub;

public static class TestShaderLimits
{
    static int frame;

    const string Vs = @"
struct VSOut { float4 pos : SV_Position; };
[shader(""vertex"")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  VSOut o;
  o.pos = float4(0.0, 0.0, 0.0, 1.0);
  return o;
}
";

    const string VsUb = @"
struct U0 { float4 v; };
ConstantBuffer<U0> u0;
struct VSOut { float4 pos : SV_Position; };
[shader(""vertex"")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  VSOut o;
  o.pos = u0.v;
  return o;
}
";

    static string FsUb(int n)
    {
        string decl = "";
        string sum = "float4 c = float4(0.0, 0.0, 0.0, 0.0);\n";
        for (int i = 0; i < n; i++)
        {
            decl += "struct F" + i + " { float4 v; };\nConstantBuffer<F" + i + "> fb" + i + ";\n";
            sum += "  c += fb" + i + ".v;\n";
        }
        return decl + "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n  " + sum + "  return c;\n}\n";
    }

    static string CsUb(int n)
    {
        string decl = "RWStructuredBuffer<float4> out_buf;\n";
        string sum = "float4 c = float4(0.0, 0.0, 0.0, 0.0);\n";
        for (int i = 0; i < n; i++)
        {
            decl += "struct C" + i + " { float4 v; };\nConstantBuffer<C" + i + "> cb" + i + ";\n";
            sum += "  c += cb" + i + ".v;\n";
        }
        return decl + "[shader(\"compute\")][numthreads(1, 1, 1)] void cs_main(uint3 tid : SV_DispatchThreadID) {\n  " + sum + "  out_buf[tid.x] = c;\n}\n";
    }

    // Fragment shader that declares n textures and reads all of them (names are prefix0, prefix1, ...)
    static string Fs(string prefix, int n)
    {
        string decl = "";
        string sum = "float4 c = float4(0.0, 0.0, 0.0, 0.0);\n";
        for (int i = 0; i < n; i++)
        {
            decl += "LUB_TEXTURE2D(" + prefix + i + ");\n";
            sum += "  c += LUB_SAMPLE_LOD(" + prefix + i + ", float2(0.5, 0.5));\n";
        }
        return decl + "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n  " + sum + "  return c;\n}\n";
    }

    // Vertex shader that reads 2 textures
    const string VsTex = @"
LUB_TEXTURE2D(vt0);
LUB_TEXTURE2D(vt1);
struct VSOut { float4 pos : SV_Position; };
[shader(""vertex"")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  VSOut o;
  o.pos = LUB_SAMPLE_LOD(vt0, float2(0.5, 0.5)) + LUB_SAMPLE_LOD(vt1, float2(0.5, 0.5));
  return o;
}
";

    // Compute shader that writes to n storage buffers or storage textures
    static string Cs(bool textures, int n)
    {
        string decl = "";
        string body = "";
        for (int i = 0; i < n; i++)
        {
            if (textures)
            {
                decl += "RWTexture2D<float4> o" + i + ";\n";
                body += "  o" + i + "[tid.xy] = float4(1.0, 1.0, 1.0, 1.0);\n";
            }
            else
            {
                decl += "RWStructuredBuffer<float> o" + i + ";\n";
                body += "  o" + i + "[tid.x] = 1.0;\n";
            }
        }
        return decl + "[shader(\"compute\")][numthreads(1, 1, 1)] void cs_main(uint3 tid : SV_DispatchThreadID) {\n" + body + "}\n";
    }

    public static void OnInit()
    {
        App.Config(new ConfigOpts { Backend = Environment.GetEnvironmentVariable("LUB_BACKEND") ?? "sdlgpu", Width = 64, Height = 64 });
    }

    public static void OnFrame(float dt)
    {
        frame++;
        Check.Frame();
        if (frame == 1)
        {
            Check.Error("9 textures in the fragment shader", "at most 8 textures");
            Gfx.UseShader("limit_fs", Vs, Fs("t", 9), 1);
        }
        else if (frame == 2)
        {
            Check.Error("2 + 7 textures in the vertex and fragment shaders", "at most 8 textures");
            Gfx.UseShader("limit_vs_fs", VsTex, Fs("t", 7), 1);
        }
        else if (frame == 3)
        {
            Check.Error("5 storage buffers", "at most 4 storage buffers");
            Gfx.UseShaderCompute("limit_sbuf", Cs(false, 5), 1);
        }
        else if (frame == 4)
        {
            Check.Error("5 storage textures", "at most 4 storage textures");
            Gfx.UseShaderCompute("limit_stex", Cs(true, 5), 1);
        }
        else if (frame == 5)
        {
            Check.Error("3 uniform blocks in the fragment shader", "at most 2 uniform blocks");
            Gfx.UseShader("limit_ub_fs", Vs, FsUb(3), 1);
        }
        else if (frame == 6)
        {
            Check.Error("1 + 2 uniform blocks in the vertex and fragment shaders", "at most 2 uniform blocks");
            Gfx.UseShader("limit_ub_vs_fs", VsUb, FsUb(2), 1);
        }
        else if (frame == 7)
        {
            Check.Error("3 uniform blocks in a compute shader", "at most 2 uniform blocks");
            Gfx.UseShaderCompute("limit_ub_cs", CsUb(3), 1);
        }
        else if (frame == 8)
        {
            Check.That(Gfx.UseShader("limit_ok", Vs, Fs("t", 8), 1) != null, "8 textures must compile");
            Check.That(Gfx.UseShader("limit_ok_ub", VsUb, FsUb(1), 1) != null, "1 + 1 uniform blocks must compile");
            Check.That(Gfx.UseShaderCompute("limit_ok_ub_cs", CsUb(2), 1) != null, "2 compute uniform blocks must compile");
            Check.That(Gfx.UseShaderCompute("limit_ok_sbuf", Cs(false, 4), 1) != null, "4 storage buffers must compile");
            Check.That(Gfx.UseShaderCompute("limit_ok_stex", Cs(true, 4), 1) != null, "4 storage textures must compile");
        }
        else
        {
            Check.Pass();
        }
        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0, 0, 0, 1 } });
        Gfx.EndPass();
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
