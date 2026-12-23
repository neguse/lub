// The values of a uniform arrive one by one in the order of its list, whatever its type: an element of an array and a row of a matrix begin at places of their own in the memory of the shader.
// Each value is its place in the list, from 1. The shader paints value y of member x at the pixel (x, y).
using System;
using System.Collections.Generic;
using Lub;

public static class TestUniformLayout
{
    const string Vs = @"
[shader(""vertex"")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
  return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
}";

    const string Fs = @"
struct Values {
  float scalars[4];
  float2 pairs[3];
  float3 triples[2];
  float4 quads[2];
  float nested[2][3];
  float2x2 m2x2;
  float3x3 m3x3;
  float4x3 m4x3;
  float3x4 m3x4;
  column_major float4x3 c4x3;
  column_major float3x4 c3x4;
  float4x4 m4x4;
  float2x2 many2x2[3];
  float3x3 many3x3[2];
  float3 triple;
  float last;
};
ConstantBuffer<Values> u;

float value(int member, int i) {
  switch (member) {
  case 0: return i < 4 ? u.scalars[i] : 0.0;
  case 1: return i < 6 ? u.pairs[i / 2][i % 2] : 0.0;
  case 2: return i < 6 ? u.triples[i / 3][i % 3] : 0.0;
  case 3: return i < 8 ? u.quads[i / 4][i % 4] : 0.0;
  case 4: return i < 6 ? u.nested[i / 3][i % 3] : 0.0;
  case 5: return i < 4 ? u.m2x2[i / 2][i % 2] : 0.0;
  case 6: return i < 9 ? u.m3x3[i / 3][i % 3] : 0.0;
  case 7: return i < 12 ? u.m4x3[i / 3][i % 3] : 0.0;
  case 8: return i < 12 ? u.m3x4[i / 4][i % 4] : 0.0;
  // The list of a column_major matrix goes down its columns
  case 9: return i < 12 ? u.c4x3[i % 4][i / 4] : 0.0;
  case 10: return i < 12 ? u.c3x4[i % 3][i / 3] : 0.0;
  case 11: return i < 16 ? u.m4x4[i / 4][i % 4] : 0.0;
  case 12: return i < 12 ? u.many2x2[i / 4][i % 4 / 2][i % 2] : 0.0;
  case 13: return i < 18 ? u.many3x3[i / 9][i % 9 / 3][i % 3] : 0.0;
  case 14: return i < 3 ? u.triple[i] : 0.0;
  default: return i < 1 ? u.last : 0.0;
  }
}

[shader(""fragment"")] float4 fs_main(float4 pos : SV_Position) : SV_Target {
  return float4(value(int(pos.x), int(pos.y)) / 255.0, 0.0, 0.0, 1.0);
}";

    static readonly string[] names = { "scalars", "pairs", "triples", "quads", "nested", "m2x2", "m3x3", "m4x3", "m3x4", "c4x3", "c3x4", "m4x4", "many2x2", "many3x3", "triple", "last" };
    static readonly int[] counts = { 4, 6, 6, 8, 6, 4, 9, 12, 12, 12, 12, 16, 12, 18, 3, 1 };

    static Readback? rb;
    static int frames;
    static bool requested;

    public static void OnInit()
    {
        rb = Gfx.Readback("uniform_layout");
    }

    public static void OnFrame(float dt)
    {
        frames++;
        Check.That(frames < 300, "test_uniform_layout: readback never became ready");
        var sh = Gfx.UseShader("sh", Vs, Fs, 1);
        if (sh == null)
            return;
        var rt = BindingsTestUtil.Target("rt", names.Length, 18);
        Gfx.BeginPass(new PassOpts { Target = rt, ClearColor = new float[] { 0, 0, 0, 1 } });
        var b = new Bindings();
        for (int i = 0; i < names.Length; i++)
        {
            var values = new List<float>();
            for (int n = 1; n <= counts[i]; n++) values.Add(n);
            b.Set(names[i], values);
        }
        Gfx.Draw(3, b, BindingsTestUtil.Opts(sh));
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        int? req = requested ? null : 1;
        requested = true;
        var bytes = BindingsTestRead.Read(rb!, rt, req, out var stride);
        if (bytes == null)
            return;
        var wrong = "";
        for (int i = 0; i < names.Length; i++)
            for (int n = 0; n < counts[i]; n++)
            {
                int got = bytes.Get(n * stride + i * 4);
                if (got != n + 1) wrong += $" {names[i]}[{n}]={got}";
            }
        Check.That(wrong == "", "test_uniform_layout: the shader reads other values than the list has:" + wrong);
        Check.Pass();
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
