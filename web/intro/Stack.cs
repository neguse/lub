// The stack: blocks fall onto what they are built from. Pointing at one lights up its column.
using Lub;

// The face of a block, and what is written on it.
record struct Look(Color Face, Color Name, Color Note, string NoteFont = Fonts.Sans);

class Block
{
    // One line for each
    public required List<string> Names;
    // A small line below them
    public string Note = "";
    // How wide it is. The row is 10 wide.
    public float Span = 1;
    // What is said about it. Without this, the blocks over and under it are named.
    public string About = "";
    // Only a dashed frame: here is nothing between the game and the API
    public bool IsOpen = false;

    // Load works out the next ones from the table
    public int Level = 0;
    public float Left = 0;
    // When it begins to fall
    public float FallsAt = 0;

    // The height of its middle now, and how much it is lit, from 0 to 1
    public float Y = 0;
    public float Light = 0;

    public string Name() => Names.Join(" ");

    public bool IsNarrow() => Span < 3;

    public bool Shares(Block other) =>
        Left < other.Left + other.Span - 0.001f && other.Left < Left + Span - 0.001f;
}

class Row
{
    public required Look Look;
    public required List<Block> Blocks;
}

// What Count of the rows are together, from the row First upward.
record struct Rail(string Name, string Note, int First, int Count);

class Stack : IScene
{
    // A block that is 1 wide, the height and the depth of all, and the gap between two
    const float Unit = 1.5f;
    const float Tall = 0.74f;
    const float Deep = 1.2f;
    const float Gap = 0.1f;
    const float FallSeconds = 0.75f;
    // A block bounces: it first touches the ground after this part of its fall
    const float Down = 0.36f;

    static readonly Color Dark = new Color(0.07f, 0.08f, 0.1f);
    static readonly Color DarkNote = new Color(0.22f, 0.25f, 0.3f);
    static readonly Color Bright = new Color(1.05f, 1.03f, 1);
    static readonly Color BrightNote = new Color(0.72f, 0.76f, 0.82f);
    static readonly Color OpenName = new Color(0.6f, 0.64f, 0.7f);
    static readonly Color Ember = new Color(2.4f, 0.95f, 0.28f);
    static readonly Area Again = new Area(1320, 742, 184, 42);

    // The rows whose blocks name each other in what is said about them
    const int Libraries = 0;
    const int Api = 4;
    const int Lubx = 5;

    // From the ground up
    static readonly List<Row> Rows = [
        new Row
        {
            Look = new Look(Color.Hex(0x262C35), Bright, BrightNote),
            Blocks = [
                new Block { Names = ["SDL3"] },
                new Block { Names = ["stb", "tess2"] },
                new Block
                {
                    Names = ["RenderBackend"],
                    Note = "D3D12 · Vulkan · Metal · SDL GPU · WebGPU",
                    Span = 2,
                },
                new Block { Names = ["cgltf"], Note = "surface nets", Span = 2 },
                new Block { Names = ["ImGui"] },
                new Block { Names = ["miniaudio"] },
                new Block { Names = ["Box2D", "Box3D"] },
                new Block { Names = ["OpenXR"] },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0x1F242C), Bright, BrightNote),
            Blocks = [
                new Block
                {
                    Names = ["Core"],
                    Note = "frame · input snapshot · resources & reload · diagnostics",
                    Span = 10,
                    About = "frame · input snapshot · resources & reload · diagnostics",
                },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0x2A3039), Bright, Ember, Fonts.MonoBold),
            Blocks = [
                new Block
                {
                    Names = ["C API"],
                    Note = "lub_api.h",
                    Span = 10,
                    About = "lub_api.h, generated from one C# stub",
                },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0xD9D4CA), Dark, DarkNote),
            Blocks = [
                new Block
                {
                    Names = ["tcs VM"],
                    Note = "dev + release · hot reload",
                    Span = 10 / 3f,
                    About = """
                        the same bytecode while you develop and in what you ship, with hot reload
                        """,
                },
                new Block
                {
                    Names = [".NET"],
                    Note = "P/Invoke",
                    Span = 10 / 3f,
                    About = "the same C# through P/Invoke",
                },
                new Block
                {
                    Names = ["tcs C"],
                    Note = "heavy math · Android",
                    Span = 10 / 3f,
                    About = "the game as one C file, for heavy math and Android",
                },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0xFBFAF7), Dark, DarkNote),
            Blocks = [
                new Block { Names = ["App", "Input"] },
                new Block { Names = ["Font"] },
                new Block { Names = ["Gfx"], Span = 2 },
                new Block { Names = ["Mesh"], Span = 2 },
                new Block { Names = ["Ui"] },
                new Block { Names = ["Audio"] },
                new Block { Names = ["Phys2d", "Phys3d"] },
                new Block { Names = ["Xr"] },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0xF3DEC9), Dark, DarkNote),
            Blocks = [
                new Block { Names = ["Util"], About = "FixedStep · Assets · Rect · FpsMeter" },
                new Block { Names = ["2D"], Note = "SpriteBatch · Text · Camera2d", Span = 2 },
                new Block { Names = ["3D"], Note = "Renderer3d · Camera3d", Span = 2 },
                new Block { Names = ["SDF"], Note = "Sdf · SdfPanel", Span = 2 },
                new Block { Names = ["Sfx"] },
                new Block
                {
                    Names = ["direct"],
                    About = "physics has no wrapper: the game calls Phys2d / Phys3d directly",
                    IsOpen = true,
                },
                new Block { Names = ["Xr", "Anchor"] },
            ],
        },
        new Row
        {
            Look = new Look(Color.Hex(0xE6C29C), Dark, DarkNote),
            Blocks = [
                new Block
                {
                    Names = ["Your game"],
                    Note = "your C#, hot-reloaded",
                    Span = 10,
                    About = "C# on top of all of it, hot-reloaded",
                },
            ],
        },
    ];

    static readonly List<Rail> Rails = [
        new Rail("Runtime", "C / C++", 0, 2),
        new Rail("Contract", "one stub", 2, 3),
        new Rail("You write", "C#", 5, 2),
    ];

    float clock = 0;
    // The one that was pointed at last
    Block? chosen = null;

    public int Steps() => 1;

    public Shot Shot(int step) =>
        new Shot(new Vec3(1.2f, 5.6f, -16.5f), new Vec3(-1.7f, 2.9f, 0));

    public void Load()
    {
        for (var level = 0; level < Rows.Count; level++)
        {
            var left = 0f;
            foreach (var block in Rows[level].Blocks)
            {
                block.Level = level;
                block.Left = left;
                // Row after row, and each from the left
                block.FallsAt = level * 0.38f + left / 10 * 0.3f;
                left += block.Span;
            }
        }
    }

    public void Enter(Stage stage)
    {
        clock = 0;
        chosen = null;
    }

    // ---- what a block is and does

    // The height of the bottom of a row
    static float Floor(int level) => level * (Tall + Gap);

    // A lit one comes forward and up
    static Vec3 Middle(Block block)
    {
        var x = (block.Left + block.Span * 0.5f - 5) * Unit;
        return new Vec3(x, block.Y + block.Light * 0.14f, -block.Light * 0.3f);
    }

    static float LandsAt(Block block) => block.FallsAt + FallSeconds * Down;

    // A narrow one lights up its column, and a wide one only itself
    bool IsLit(Block block)
    {
        if (chosen is not { } picked) return false;
        return picked.IsNarrow() ? block.IsNarrow() && block.Shares(picked) : block == picked;
    }

    // The names of a row that stand over or under a block
    static List<string> Neighbors(Block block, int level) => Rows[level].Blocks
        .Where(other => other.IsNarrow() && !other.IsOpen && other.Shares(block))
        .Select(other => other.Name());

    static string Describe(Block block)
    {
        if (block.About != "") return block.About;
        var api = Neighbors(block, Api).Join(" + ");
        if (block.Level == Libraries) return $"backs {api}";
        if (block.Level == Lubx) return $"= {api}";
        var users = Neighbors(block, Lubx);
        var use = users.Count > 0 ? $"used by {users.Join(", ")}" : "called directly";
        return $"→ {Neighbors(block, Libraries).Join(" + ")} · {use}";
    }

    // ---- drawing

    public void Draw(Stage stage)
    {
        clock += stage.Dt;
        // When the pointer rests, the last one stays lit
        var isAsked = stage.IsPointing || Input.MousePressed();
        if (stage.IsCurrent && isAsked) chosen = PointedAt(stage);
        stage.DrawOutlines();
        var floor = new Color(0.07f, 0.075f, 0.09f);
        stage.DrawBox(new Vec3(-1.2f, -0.06f, 0), new Vec3(15, 0.05f, 8), floor);
        foreach (var row in Rows)
        {
            foreach (var block in row.Blocks) DrawBlock(stage, row.Look, block);
        }
        foreach (var rail in Rails) DrawRail(stage, rail);
    }

    Block? PointedAt(Stage stage)
    {
        Block? nearest = null;
        var least = 1000f;
        foreach (var row in Rows)
        {
            foreach (var block in row.Blocks)
            {
                if (clock < LandsAt(block)) continue;
                var half = new Vec3(block.Span * Unit, Tall, Deep) * 0.5f;
                if (stage.Ray.Hit(Middle(block), half) is not { } far || far >= least) continue;
                nearest = block;
                least = far;
            }
        }
        return nearest;
    }

    void DrawBlock(Stage stage, Look look, Block block)
    {
        if (clock <= block.FallsAt) return;
        var part = (clock - block.FallsAt) / FallSeconds;
        block.Y = Floor(block.Level) + Tall * 0.5f + (1 - Kit.Bounce(part)) * 10;
        block.Light = Kit.Toward(block.Light, IsLit(block) ? 1 : 0, 12, stage.Dt);
        var middle = Middle(block);
        var half = new Vec3(block.Span * Unit - Gap, Tall, Deep) * 0.5f;
        if (stage.Passed(clock, LandsAt(block))) Land(stage, block, half);

        var light = block.Light;
        if (block.IsOpen)
        {
            var dash = new Color(0.5f + light * 3, 0.5f + light * 1.2f, 0.55f + light * 0.3f);
            DrawDashes(stage, middle, half, dash);
            WriteOn(stage, look with { Name = OpenName }, block, middle, half);
            return;
        }
        var bright = (chosen == null || IsLit(block) ? 1 : 0.55f) * (1 + light * 0.3f);
        var face = look.Face.Times(bright);
        stage.DrawBox(middle, half,
            face with { R = face.R + light * 0.14f, G = face.G + light * 0.05f });
        if (light > 0.02f)
        {
            var edge = middle - new Vec3(0, half.Y + 0.012f, half.Z);
            var glow = new Color(4, 1.6f, 0.45f).Times(light);
            stage.DrawBox(edge, new Vec3(half.X, 0.012f, 0.012f), glow);
        }
        WriteOn(stage, look, block, middle, half);
    }

    static void Land(Stage stage, Block block, Vec3 half)
    {
        stage.Shake(block.IsNarrow() ? 0.06f : 0.14f);
        var dust = new Shower
        {
            Count = (int)(8 + block.Span * 5),
            Speed = 2.2f + block.Span * 0.3f,
            Up = 0.8f,
            Gravity = 5,
            Seconds = 0.7f,
            Size = 0.035f,
            Width = half.X * 2,
            Tint = new Color(1.5f, 1.15f, 0.85f),
        };
        var middle = Middle(block);
        stage.Throw(dust, new Vec3(middle.X, Floor(block.Level) + 0.05f, middle.Z - half.Z));
    }

    // The outline of the front, 6 dashes wide and 3 high
    static void DrawDashes(Stage stage, Vec3 middle, Vec3 half, Color tint)
    {
        var front = middle - new Vec3(0, 0, half.Z);
        for (var i = 0; i < 6; i++)
        {
            var x = half.X * ((i + 0.5f) / 3 - 1);
            var dash = new Vec3(half.X / 13, 0.015f, 0.015f);
            stage.DrawBox(front + new Vec3(x, half.Y, 0), dash, tint);
            stage.DrawBox(front + new Vec3(x, -half.Y, 0), dash, tint);
        }
        for (var i = 0; i < 3; i++)
        {
            var y = half.Y * ((i + 0.5f) / 1.5f - 1);
            var dash = new Vec3(0.015f, half.Y / 7, 0.015f);
            stage.DrawBox(front + new Vec3(-half.X, y, 0), dash, tint);
            stage.DrawBox(front + new Vec3(half.X, y, 0), dash, tint);
        }
    }

    const float NameLine = 0.3f;
    const float NoteLine = 0.2f;

    // The names and the note, one under the other around the middle of the front
    static void WriteOn(Stage stage, Look look, Block block, Vec3 middle, Vec3 half)
    {
        var tall = block.Names.Count * NameLine + (block.Note == "" ? 0 : NoteLine);
        // The baseline, and a little in front of the face
        var place = middle + new Vec3(0, tall * 0.5f, -half.Z - 0.012f);
        var room = half.X * 2 - 0.16f;
        var size = block.Names.Count > 1 ? 0.24f : 0.27f;
        foreach (var name in block.Names)
        {
            place -= Vec3.Up * NameLine;
            var words = new Words(name, size, Fonts.Bold, 0.01f, 0.5f);
            WriteFit(stage, words, place + Vec3.Up * 0.054f, room, look.Name);
        }
        if (block.Note == "") return;
        place -= Vec3.Up * NoteLine;
        var note = new Words(block.Note, 0.18f, look.NoteFont, 0.01f, 0.5f);
        WriteFit(stage, note, place + Vec3.Up * 0.036f, room, look.Note);
    }

    // Makes the words smaller when they are wider than the room for them.
    static void WriteFit(Stage stage, Words words, Vec3 place, float room, Color color)
    {
        var width = stage.WidthOf(words);
        var fit = width > room ? words with { Size = words.Size * room / width } : words;
        stage.Write(fit, Mat4.Translate(place), color);
    }

    void DrawRail(Stage stage, Rail rail)
    {
        var part = MathUtil.Saturate((clock - rail.First * 0.38f) / 0.5f);
        if (part <= 0) return;
        var tall = rail.Count * (Tall + Gap) - Gap;
        var middle = new Vec3(-5 * Unit - 0.35f, Floor(rail.First) + tall * 0.5f, -Deep * 0.5f);
        var half = new Vec3(0.035f, tall * 0.5f * part, 0.035f);
        stage.DrawBox(middle, half, new Color(3.2f, 1.25f, 0.35f));
        stage.Write(new Words(rail.Name, 0.3f, Fonts.Bold, 0.03f, 1),
            Mat4.Translate(middle + new Vec3(-0.2f, 0.04f, 0)), Ember);
        stage.Write(new Words(rail.Note, 0.22f, Fonts.Sans, 0.03f, 1),
            Mat4.Translate(middle + new Vec3(-0.2f, -0.32f, 0)), BrightNote);
    }

    public void Overlay(Stage stage)
    {
        var hud = stage.Hud;
        hud.Shade(230, 200);
        hud.Write(hud.Mono, "The stack", 96, 104, 22, Hud.Accent);
        hud.Write(hud.Bold, "Each block sits on what it is built from.", 96, 160, 44, Hud.Fg);
        if (chosen is { } block)
        {
            var name = block.Name();
            hud.Write(hud.Bold, name, 96, 770, 26, Hud.Accent);
            var x = 96 + hud.WidthOf(hud.Bold, name, 26) + 16;
            hud.Write(hud.Mono, Describe(block), x, 770, 19, Hud.Fg);
        }
        else hud.Write(hud.Sans, "Point at a block to trace its column.", 96, 770, 19, Hud.Soft);

        var isOver = hud.Over(Again);
        var paper = isOver ? new Color(0.2f, 0.16f, 0.13f) : Hud.Button;
        hud.Fill(Again, paper with { A = 0.95f });
        hud.Fill(Again with { Y = 782, H = 2 }, isOver ? Hud.Accent : Color.Hex(0x3A414C));
        hud.Write(hud.Mono, "Drop again", 1352, 770, 18, isOver ? Hud.Accent : Hud.Fg);
        if (hud.Pressed(Again)) Enter(stage);
        // On this page a press is for the blocks, so it never turns the page
        _ = hud.TakePress();
    }
}
