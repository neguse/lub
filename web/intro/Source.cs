// Bonus: the C# of this deck, read with Io.LoadText and colored by a small highlighter.
using Lub;

// IsQuote marks a line that lies inside of a """ text.
record struct SourceLine(string Text, bool IsQuote);

class SourceFile
{
    public required string Name;
    public List<SourceLine> Lines = [];
    // Which version of the file the lines are from
    public int Version = 0;
}

enum Ink { Plain, Comment, Keyword, Quote, Number, TypeName }

record struct Colored(string Text, Ink Ink);

class Source : IScene
{
    static readonly Area Panel = new Area(560, 128, 984, 672);
    static readonly Color Paper = new Color(0.045f, 0.052f, 0.065f, 0.95f);
    static readonly Color OtherTab = new Color(0.1f, 0.115f, 0.14f);
    // Of the code
    const float Size = 15;
    const float Leading = 21;

    static readonly HashSet<string> Keywords = [
        "and", "bool", "break", "byte", "case", "class", "const", "continue", "default", "else",
        "enum", "false", "float", "for", "foreach", "if", "in", "int", "interface", "is", "new",
        "not", "null", "or", "public", "readonly", "record", "required", "return", "static",
        "string", "struct", "switch", "this", "true", "union", "using", "var", "void", "while",
        "with",
    ];

    List<SourceFile> files = [
        new SourceFile { Name = "Intro.cs" },
        new SourceFile { Name = "Kit.cs" },
        new SourceFile { Name = "Cover.cs" },
        new SourceFile { Name = "Why.cs" },
        new SourceFile { Name = "PathScene.cs" },
        new SourceFile { Name = "Respect.cs" },
        new SourceFile { Name = "Stack.cs" },
        new SourceFile { Name = "Try.cs" },
        new SourceFile { Name = "Source.cs" },
    ];
    // The one that is shown
    int current = 0;
    // The first line that is shown, and where it is going to
    float scroll = 0;
    float goal = 0;
    // Where the pointer took hold of the text, and the goal at that time
    float? heldAt = null;
    float heldGoal = 0;

    public int Steps() => 1;

    public Shot Shot(int step) => new Shot(new Vec3(0, 0.5f, -12), Vec3.Zero);

    public void Load() { }

    public void Enter(Stage stage) { }

    // Reads the files, and later again each one that has been saved.
    void Read()
    {
        foreach (var file in files)
        {
            var loaded = Io.LoadText(file.Name);
            if (loaded.Text is not { } text || loaded.Version == file.Version) continue;
            file.Version = loaded.Version;
            file.Lines = [];
            var isQuote = false;
            foreach (var line in text.Replace("\r", "").SplitBy("\n"))
            {
                var isMark = line.Contains("\"\"\"") && !line.StartsWith("//");
                file.Lines.Add(new SourceLine(line, isQuote && !isMark));
                if (isMark) isQuote = !isQuote;
            }
        }
    }

    public void Draw(Stage stage)
    {
        var time = stage.Time;
        var center = new Vec3(-5.3f, -2.75f, 0);
        // A cube on its corner, and six small ones around it
        var onCorner = Mat4.RotateZ(Math.PI / 4) * Mat4.RotateX(0.6155f);
        stage.Draw(stage.Cube,
            Mat4.Translate(center) * Mat4.RotateY(time * 0.6f) * onCorner
                * Mat4.Scale(Vec3.Splat(0.45f)),
            new Color(3.2f, 1.25f, 0.34f));
        for (var i = 0; i < 6; i++)
        {
            var angle = time * 0.5f + i / 6f * Kit.Turn;
            var place = center + Kit.OnRing(angle, 1.9f, Math.Sin(angle * 2) * 0.35f);
            stage.Draw(stage.Cube,
                Mat4.Translate(place) * Mat4.RotateX(time + i) * Mat4.RotateY(time * 1.3f + i)
                    * Mat4.Scale(Vec3.Splat(0.16f + i % 3 * 0.04f)),
                new Color(0.45f, 0.48f, 0.55f));
        }
    }

    public void Overlay(Stage stage)
    {
        Read();
        var hud = stage.Hud;
        hud.Write(hud.Mono, "Bonus", 96, 150, 22, Hud.Accent);
        hud.Write(hud.Bold, "This intro,", 96, 222, 46, Hud.Fg);
        hud.Write(hud.Bold, "in lub.", 96, 278, 46, Hud.Fg);
        _ = hud.WriteLines(hud.Sans,
            """
            Every scene you just saw is the C# on the right: Renderer3d, Font.GlyphMesh, Sdf,
            Text and Png, exported to this page with lub export web.
            """,
            96, 340, 18, Hud.Soft, width: 400);
        var total = files.Sum(file => file.Lines.Count);
        hud.Write(hud.Mono, $"{files.Count} files · {total} lines", 96, 500, 17, Hud.Dim);
        hud.Write(hud.Sans, "Wheel, drag or ↑ ↓ to scroll.", 96, 530, 16, Hud.Dim);
        hud.Write(hud.Sans, "Fonts: IBM Plex Sans, JetBrains Mono (OFL).", 96, 556, 16, Hud.Dim);

        ShowTabs(hud);
        var count = files[current].Lines.Count;
        var last = Math.Max(0, count - Math.Floor((Panel.H - 40) / Leading));
        Scroll(hud, last, stage.Dt);
        hud.Fill(Panel, Paper);
        hud.Fill(Panel with { Y = Panel.Y + Panel.H - 2, H = 2 }, Hud.Line);
        // The bar on the right shows which part of the file this is
        var tall = Panel.H * Math.Min(1, Panel.H / Leading / Math.Max(1, count));
        var top = Panel.Y + (last > 0 ? (Panel.H - tall) * scroll / last : 0);
        var bar = new Area(Panel.X + Panel.W - 6, top, 4, tall);
        hud.Fill(bar, new Color(0.35f, 0.38f, 0.43f, 0.8f));
        WriteCode(hud, files[current].Lines);
    }

    void ShowTabs(Hud hud)
    {
        var x = Panel.X;
        for (var i = 0; i < files.Count; i++)
        {
            var name = files[i].Name;
            var tab = new Area(x, Panel.Y - 40, hud.WidthOf(hud.Mono, name, 15) + 26, 36);
            if (hud.Pressed(tab))
            {
                current = i;
                goal = 0;
                scroll = 0;
            }
            var isCurrent = i == current;
            hud.Fill(tab, isCurrent ? Paper : OtherTab with { A = hud.Over(tab) ? 0.95f : 0.7f });
            if (isCurrent) hud.Fill(tab with { H = 2 }, Hud.Accent);
            hud.Write(hud.Mono, name, x + 13, Panel.Y - 16, 15, isCurrent ? Hud.Fg : Hud.Dim);
            x += tab.W + 4;
        }
    }

    // last is the first line when the end is shown.
    void Scroll(Hud hud, float last, float dt)
    {
        if (Input.KeyPressed(Key.Down)) goal += 3;
        if (Input.KeyPressed(Key.Up)) goal -= 3;
        foreach (var e in Input.Events())
        {
            if (e is MouseWheelEvent wheel) goal -= wheel.Delta.Y * 3;
        }
        if (hud.Pressed(Panel))
        {
            heldAt = hud.Pointer.Y;
            heldGoal = goal;
        }
        if (!Input.MouseDown()) heldAt = null;
        if (heldAt is { } held) goal = heldGoal - (hud.Pointer.Y - held) / Leading;
        goal = Math.Clamp(goal, 0, last);
        scroll = Kit.Toward(scroll, goal, 14, dt);
    }

    void WriteCode(Hud hud, List<SourceLine> lines)
    {
        var first = (int)Math.Floor(scroll);
        var rows = (int)Math.Floor((Panel.H - 30) / Leading);
        for (var i = first; i < Math.Min(first + rows, lines.Count); i++)
        {
            var y = Panel.Y + 26 + (i - scroll) * Leading;
            // This one has gone out of the panel at the top
            if (y < Panel.Y + 14) continue;
            var number = $"{i + 1}";
            var left = Panel.X + 46 - hud.WidthOf(hud.Mono, number, 13);
            hud.Write(hud.Mono, number, left, y, 13, Color.Hex(0x4A5260));
            var x = Panel.X + 62;
            foreach (var part in Highlight(lines[i]))
            {
                var width = hud.WidthOf(hud.Mono, part.Text, Size);
                if (x + width > Panel.X + Panel.W) break;
                hud.Write(hud.Mono, part.Text, x, y, Size, ColorOf(part.Ink));
                x += width;
            }
        }
    }

    // ---- the highlighter

    static Color ColorOf(Ink ink) => ink switch
    {
        Ink.Comment => Color.Hex(0x6B7480),
        Ink.Keyword => Color.Hex(0xF08A3C),
        Ink.Quote => Color.Hex(0xE6C29C),
        Ink.Number => Color.Hex(0xD9A877),
        Ink.TypeName => Color.Hex(0x8FB8DE),
        Ink.Plain => Color.Hex(0xC9CFD8),
    };

    static bool IsDigit(byte c) => c >= '0' && c <= '9';

    static bool IsCapital(byte c) => c >= 'A' && c <= 'Z';

    static bool IsWord(byte c) => c >= 'a' && c <= 'z' || IsCapital(c) || IsDigit(c) || c == '_';

    // Whether this one still belongs to the word or the number before it
    static bool GoesOn(byte c, bool isNumber) => IsWord(c) || isNumber && c == '.';

    // Whether something else than plain text may begin here
    static bool IsMark(byte c) => IsWord(c) || c == '"' || c == '\'' || c == '/';

    // Splits a line where its color changes.
    static List<Colored> Highlight(SourceLine source)
    {
        var line = source.Text;
        if (source.IsQuote) return [new Colored(line, Ink.Quote)];
        List<Colored> parts = [];
        var from = 0;
        while (from < line.ByteCount())
        {
            var part = Next(line, from);
            parts.Add(part);
            from += part.Text.ByteCount();
        }
        return parts;
    }

    // The part of the line that begins at from
    static Colored Next(string line, int from)
    {
        var end = line.ByteCount();
        var first = line.ByteAt(from);
        var to = from + 1;
        if (first == '/' && to < end && line.ByteAt(to) == '/')
        {
            return new Colored(line.Slice(from), Ink.Comment);
        }
        if (first == '"' || first == '\'')
        {
            // A backslash takes the next one with it
            while (to < end && line.ByteAt(to) != first) to += line.ByteAt(to) == '\\' ? 2 : 1;
            return new Colored(line.Slice(from, Math.Min(end, to + 1) - from), Ink.Quote);
        }
        if (IsWord(first))
        {
            var isNumber = IsDigit(first);
            while (to < end && GoesOn(line.ByteAt(to), isNumber)) to++;
            var word = line.Slice(from, to - from);
            if (isNumber) return new Colored(word, Ink.Number);
            if (Keywords.Contains(word)) return new Colored(word, Ink.Keyword);
            return new Colored(word, IsCapital(first) ? Ink.TypeName : Ink.Plain);
        }
        while (to < end && !IsMark(line.ByteAt(to))) to++;
        return new Colored(line.Slice(from, to - from), Ink.Plain);
    }
}
