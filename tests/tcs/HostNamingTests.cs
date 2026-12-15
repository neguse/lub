namespace TinyCs.Tests;

// Naming rules (Names). Members of user types stay as C# identifiers,
// and reference-only types (--ref, host) are mapped to snake_case / UPPER_SNAKE and referenced by lowercase paths (the source of IL foreign names and C host function names).
public class HostNamingTests
{
    [Theory]
    [InlineData("BeginPass", "begin_pass")]
    [InlineData("beginPass", "begin_pass")]
    [InlineData("ColorEdit3", "color_edit3")]
    [InlineData("Fnv1a64", "fnv1a64")]
    [InlineData("OverlapAabb", "overlap_aabb")]
    [InlineData("InterleavePncmw", "interleave_pncmw")]
    [InlineData("X", "x")]
    [InlineData("_hp", "_hp")]
    [InlineData("_maxHp", "_max_hp")]
    [InlineData("End", "end")]
    [InlineData("Do", "do")]
    [InlineData("Rgba32f", "rgba32f")]
    public void HostMember_MapsToSnakeCase(string csharp, string host)
    {
        Assert.Equal(host, Tcs.Names.HostMember(csharp));
    }

    [Theory]
    [InlineData("Depth24Stencil8", "DEPTH24_STENCIL8")]
    [InlineData("Rgba32f", "RGBA32F")]
    [InlineData("TriangleStrip", "TRIANGLE_STRIP")]
    [InlineData("DontCare", "DONT_CARE")]
    [InlineData("None", "NONE")]
    [InlineData("End", "END")]
    public void HostConst_MapsToUpperSnake(string csharp, string host)
    {
        Assert.Equal(host, Tcs.Names.HostConst(csharp));
    }

    [Fact]
    public void UserMembers_EmitCSharpNames()
    {
        const string source = """
            public class Player
            {
                public int Hp = 3;
                public int maxHp { get; set; } = 10;
                public int XMLValue => Hp + maxHp;
                public int AddHp(int n) { Hp += n; return Hp; }
                public static int Twice(int n) { return n * 2; }
            }

            public static class Game
            {
                public static int Run()
                {
                    var p = new Player();
                    p.AddHp(2);
                    p.maxHp = 20;
                    return p.XMLValue + Player.Twice(1);
                }
            }
            """;
        Assert.Equal("27,3,10,4", TestHelper.CompileAndRunVm(source, "Game.Run() + \",\" + new Player().Hp + \",\" + new Player().maxHp + \",\" + Player.Twice(2)"));
    }

    [Fact]
    public void CustomProperty_AccessorsKeepPropertyName()
    {
        const string source = """
            public class Box
            {
                private int _w;
                public int Width
                {
                    get { return _w; }
                    set { _w = value * 2; }
                }
            }
            """;
        Assert.Equal("8", TestHelper.CompileAndRunVmMain(source, "var b = new Box(); b.Width = 4; System.Console.WriteLine(b.Width);"));
    }

    [Fact]
    public void EnumMembers_EmitCSharpNames()
    {
        const string source = """
            public enum Direction { Up, Down, LeftSide, RIGHT }

            public class Nav
            {
                public static int GetDir() { return (int)Direction.LeftSide; }
            }
            """;
        Assert.Equal("2,2,3", TestHelper.CompileAndRunVm(source, "Nav.GetDir() + \",\" + (int)Direction.LeftSide + \",\" + (int)Direction.RIGHT"));
    }

    [Fact]
    public void Record_PositionalFieldsKeepCSharpNames()
    {
        const string source = """
            public record Point(int PosX, int posY);

            public static class Geo
            {
                public static int Sum()
                {
                    var p = new Point(1, 2);
                    var q = p with { posY = 5 };
                    var (a, b) = q;
                    return p.PosX + q.posY + a + b;
                }
            }
            """;
        Assert.Equal("12,3,4", TestHelper.CompileAndRunVm(source, "Geo.Sum() + \",\" + new Point(3, 4).PosX + \",\" + new Point(3, 4).posY"));
    }

    // IL names (the source of tcs2c's C names) also stay as C# identifiers
    [Fact]
    public void IlExport_UsesCSharpNames()
    {
        var result = IlExport.Export(["""
            public enum Kind { BigValue, small }
            public class Player
            {
                public int Hp;
                public static int MaxHp = 9;
                public int Level { get; set; }
                public int Clamped { get => Hp; set { Hp = value; } }
                public int AddHp(int n) { Hp += n; return Hp; }
                public void OnFrame() { }
            }
            public record Point(int PosX, int posY);
            """]);
        Assert.Empty(result.Diagnostics);
        var player = result.Classes.Single(c => result.Labels.Name(c.Id) == "Player");
        Assert.Equal(["Hp", "MaxHp", "Level"], player.Fields.Select(f => result.Labels.Name(f.Id)));
        Assert.Equal(["get_Clamped", "set_Clamped", "AddHp(int)", "OnFrame()"],
            player.Methods.Select(m => result.Labels.Name(m.Id)));
        Assert.Equal(["PosX", "posY"],
            result.Classes.Single(c => result.Labels.Name(c.Id) == "Point").Fields.Select(f => result.Labels.Name(f.Id)));
        Assert.Equal(["BigValue", "small"],
            result.EnumTypes.Single(e => result.Labels.Name(e.Id) == "Kind").MemberNames);
    }

    private const string LubStub = """
        public static class Lub
        {
            public const string Pending = "pending";

            public static void Config(ConfigOpts opts) { }

            public static class Gfx
            {
                public enum PixelFormat { Rgba8 = 1, Depth24Stencil8 = 10 }
                public enum LoadAction { Clear = 1, DontCare = 3 }
                public static TextureRef? MainTex;
                public static void BeginPass(PassOpts opts) { }
                public static Readback? Readback() { return null; }
                public static void Size(out int w, out int h) { w = 0; h = 0; }
            }
        }

        public class ConfigOpts { public int? Width; }
        public class TextureRef { public int Version; }
        public class PassOpts
        {
            public TextureRef? Target;
            public float[]? ClearColor;
            public int? Load;
        }
        public class Readback
        {
            public int ReadTexture(TextureRef tex) { return 0; }
        }
        """;

    // --ref types keep the host wire format (snake_case). Members of user types (Game)
    // use the C# names
    [Fact]
    public void RefType_NestedStaticAccess_LowercasePath()
    {
        var source = """
            using static Lub;

            public static class Game
            {
                public static string Run()
                {
                    Config(new ConfigOpts { Width = 640 });
                    Gfx.BeginPass(new PassOpts
                    {
                        Target = Gfx.MainTex,
                        ClearColor = new float[] { 0.5f, 1.0f },
                        Load = (int)Gfx.LoadAction.DontCare,
                    });
                    var rb = Gfx.Readback();
                    Gfx.Size(out var w, out var h);
                    var fmt = (int)Gfx.PixelFormat.Depth24Stencil8;
                    return rb.ReadTexture(Gfx.MainTex) + "," + w + "," + h
                        + "," + fmt + "," + Lub.Pending;
                }
            }
            """;
        var result = Checker.Check([source], null, [LubStub]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Empty(result.Warnings);
        var export = IlExport.Export([source], referenceSources: [LubStub]);
        Assert.Empty(export.Diagnostics);
        var names = export.ForeignMethods.Select(m => export.Labels.Full(m.Id)).ToList();
        Assert.Contains("lub.config", names);
        Assert.Contains("lub.gfx.begin_pass", names);
        Assert.Contains("lub.gfx.readback", names);
        Assert.Contains("lub.gfx.size", names);
        Assert.EndsWith(".read_texture", export.Labels.Full(export.ForeignMethods.Single(m => m.Receiver != null && export.Labels.Name(m.Receiver) == "Readback").Id));
    }

    [Fact]
    public void RefType_QualifiedAccess_LowercasePath()
    {
        var source = """
            public static class Game
            {
                public static int Run()
                {
                    return Lub.Gfx.MainTex.Version
                        + (int)Lub.Gfx.PixelFormat.Rgba8;
                }
            }
            """;
        var result = Checker.Check([source], null, [LubStub]);
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Empty(result.Warnings);
    }

    // The host names are not injective, and the host binds --ref declarations by them: of two --ref declarations with one host name,
    // the later one is refused where it is declared. A type has its path, a member of a data class or a struct its place in the layout,
    // and a member the program reaches its text in its type (a property with accessors, the names of its accessors)
    [Theory]
    [InlineData("namespace A { public static class F { public static int DrawRect(int x) => 0; public static int draw_rect(int x) => 0; } }",
        "(1,79): error TCS1001: unsupported syntax: HostNameCollision(draw_rect, A.F.DrawRect)")]
    [InlineData("namespace A { public class H { public int DrawRect(int x) => 0; public int draw_rect(int x) => 0; } }",
        "(1,65): error TCS1001: unsupported syntax: HostNameCollision(draw_rect, A.H.DrawRect)")]
    [InlineData("namespace A { public static class F { public static int DrawRect; public static int draw_rect() => 0; } }",
        "(1,67): error TCS1001: unsupported syntax: HostNameCollision(draw_rect, A.F.DrawRect)")]
    [InlineData("namespace A { public static class F { public static int X => 0; public static int GetX() => 0; } }",
        "(1,65): error TCS1001: unsupported syntax: HostNameCollision(get_x, A.F.X)")]
    [InlineData("namespace A { public class P { public int DrawRect; int draw_rect; } }",
        "(1,57): error TCS1001: unsupported syntax: HostNameCollision(draw_rect, A.P.DrawRect)")]
    [InlineData("namespace A { public struct V { public int DrawRect; public int draw_rect { get; set; } } }",
        "(1,54): error TCS1001: unsupported syntax: HostNameCollision(draw_rect, A.V.DrawRect)")]
    [InlineData("namespace A { public enum E { DrawRect, DRAW_RECT } }",
        "(1,41): error TCS1001: unsupported syntax: HostNameCollision(DRAW_RECT, A.E.DrawRect)")]
    [InlineData("namespace Gfx { public static class F { } }\nnamespace GFX { public static class F { } }",
        "(2,17): error TCS1001: unsupported syntax: HostNameCollision(gfx.f, Gfx.F)")]
    [InlineData("namespace A { public static class Gfx { public static class F { } } }\nnamespace A.gfx { public static class F { } }",
        "(2,19): error TCS1001: unsupported syntax: HostNameCollision(a.gfx.f, A.Gfx.F)")]
    [InlineData("namespace A { public class Box { } public class Box<T> { } }",
        "(1,36): error TCS1001: unsupported syntax: HostNameCollision(a.box, A.Box)")]
    [InlineData("namespace A { public static class B { public static void C_d() { } } public static class B_c { public static void D() { } } }",
        "(1,96): error TCS1001: unsupported syntax: HostCSymbolCollision(tcs_host_a_b_c_d, A.B.C_d)")]
    public void CollidingHostNames_AreRefusedAtTheDeclaration(string stub, string error)
    {
        var result = Checker.Check(["public static class G { public static void Main() { } }"], null, [stub]);

        Assert.Equal([error], result.Errors);
    }

    // What the host does not bind by one name is not refused: members of two enums under one container (bound within their enums),
    // a field in the layout and a method (a struct field and a host function), a private member and a public one (the host binds no private member),
    // and names the host keeps apart (DrawRect and Draw_Rect are draw_rect and draw__rect). Overloads are refused where they are called (MethodOverload)
    [Fact]
    public void HostNamesTheHostKeepsApart_AreAccepted()
    {
        const string stub = """
            namespace A
            {
                public enum E1 { None = 1 }
                public enum E2 { None = 2 }
                public class P { public int Width; public int width() => 0; }
                public static class F
                {
                    static int count;
                    public static int Count() => count;
                    public static int DrawRect(int x) => 0;
                    public static int Draw_Rect(int x) => 0;
                    public static int Use(int x) => 0;
                    public static int Use(float x) => 0;
                }
            }
            """;
        const string source = """
            public static class G
            {
                public static int Main() => (int)A.E1.None + (int)A.E2.None + new A.P().width() + A.F.Count() + A.F.DrawRect(1) + A.F.Draw_Rect(2);
            }
            """;
        var result = Checker.Check([source], null, [stub]);

        Assert.True(result.Success, string.Join("\n", result.Errors));
    }

    // The host binds no private member of a --ref type (written private, or with no access modifier in a class), and the program is outside the type
    [Fact]
    public void UsingAPrivateRefMember_IsCS0122()
    {
        var result = Checker.Check(["public static class G { public static int Main() => A.F.count + A.F.Count(); }"], null,
            ["namespace A { public static class F { static int count; private static int Count() => count; } }"]);

        Assert.Equal(["(1,53): error CS0122: 'A.F.count' is inaccessible due to its protection level",
            "(1,65): error CS0122: 'A.F.Count' is inaccessible due to its protection level"], result.Errors);
    }

    [Fact]
    public void ConstField_IsInlined()
    {
        const string source = """
            public static class Limits
            {
                public const int MaxHp = 99;
                public const string Name = "hero";
                public static string Describe() { return Name + ":" + MaxHp; }
            }
            """;
        Assert.Equal("hero:99", TestHelper.CompileAndRunVm(source, "Limits.Describe()"));
    }
}
