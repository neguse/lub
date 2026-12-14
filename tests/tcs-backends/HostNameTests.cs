namespace TinyCs.Backends.Tests;

// --ref members whose C# names differ only where the host name keeps them apart (DrawRect and Draw_Rect are draw_rect and draw__rect)
// are two host functions. The VM side is tests/tcs-vm/host (the same two methods of Eng.Gfx)
public class HostNameTests
{
    [CFact]
    public void MembersWhoseHostNamesDiffer_AreSeparateHostFunctions()
    {
        const string stub = """
            namespace A { public static class F { public static int DrawRect(int x) => 0; public static int Draw_Rect(int x) => 0; } }
            """;
        const string source = """
            public static class G
            {
                public static void Main() { System.Console.WriteLine(A.F.DrawRect(1) + " " + A.F.Draw_Rect(2)); }
            }
            """;
        var c = SelfHostC.Emit([source], "G", referenceSources: [stub]);
        const string host = """

            int32_t tcs_host_a_f_draw_rect(int32_t x) { return x * 10 + 1; }
            int32_t tcs_host_a_f_draw__rect(int32_t x) { return x * 10 + 2; }
            """;
        Assert.Equal("11 22", Backends.CompileAndRunC(c + host));
    }
}
