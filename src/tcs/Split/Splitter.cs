using Bind;
using Common;
using Il;
using Layers;
using Shapes;

namespace Split;

record struct DrawKey(int Function, int Number); // which draw in which function

// A draw that was taken apart, with everything of the program that was read for it.
class Taken
{
    public required List<int> Signature; // what the call says about it
    public required Cutter Cut;
    public required string Corners; // the shaders
    public required string Pixels;
    public required Function Texts; // gives them
    public Span At = new Span(-1, -1);
    public List<float> Values = []; // the numbers that Host has
    public Function? Host = null;
}

// A function that draws, and what became of it.
record struct Rewritten(Function Was, Function Now);

// The layer between Bind and Emit. A draw with functions becomes one function for the CPU, which calculates what goes over and draws, and two stages for
// the GPU. Nobody calls the two lambdas any more, so the function takes the number of the one for the corners, and the number of the other one goes to
// a function that gives the two shaders as text. So numbers stay while the program is edited, and the text goes to the VM only when it is another one.
// A draw is taken apart again only when something that was read for it is another object now (see Shapes.cs).
class Splitter
{
    // A float in the source of the game goes over with the words of a draw. So turning one changes no shader.
    public bool AreNumbersSent = true;
    List<Facts?> facts = [];
    List<bool> draws = []; // of each function, whether it draws
    List<Function> seen = [];
    Found? found = null;
    Dictionary<DrawKey, Taken> taken = [];
    Dictionary<int, Rewritten> rewritten = [];
    List<Error> wrong = [];

    public Bound Split(Program program, List<Parsed> files)
    {
        if (found is not { } old || !old.IsStillIn(program)) found = Found.In(program);
        if (found is not { } known) return program;
        wrong = [];
        List<Function> functions = [.. program.Functions];
        List<int> drawing = [];
        for (var i = 0; i < program.Functions.Count; i++)
            if (Draws(program, i, IsOwn(program, files, i))) drawing.Add(i);
        foreach (var i in drawing)
        {
            var before = wrong.Count;
            Rewrite(program, known, files.Select(file => file.IsLibrary), i, functions);
            if (wrong.Count > before) rewritten.Remove(i);
        }
        if (wrong.Count > 0) return new Refused(wrong);
        return new Program
        {
            Files = program.Files,
            Types = program.Types,
            Statics = program.Statics,
            StaticOrder = program.StaticOrder,
            Functions = functions,
            Homes = program.Homes,
            Externals = program.Externals,
            Games = program.Games,
            Main = program.Main,
        };
    }

    // Whether it stands in the source of the game.
    static bool IsOwn(Program program, List<Parsed> files, int function) => program.Homes[function] is { } home && !files[home.File].IsLibrary;

    public static bool IsDraw(Program program, int function) => program.Functions[function].Name.StartsWith("Lub.Gpu.Draw");
    public static bool IsList(Program program, int function) => program.Functions[function].Name.StartsWith("Lub.Gpu.Fill") || program.Functions[function].Name.StartsWith("Lub.Gpu.Collect");
    static bool IsForGpu(Program program, int function) => IsDraw(program, function) || IsList(program, function);

    // Looks only at what is new.
    bool Draws(Program program, int number, bool isOwn)
    {
        var function = program.Functions[number];
        if (number < seen.Count && seen[number] == function) return draws[number];
        var about = Facts.About(function, isOwn && AreNumbersSent, number < facts.Count ? facts[number] : null);
        var does = !IsForGpu(program, number) && about.Calls.Any(call => IsForGpu(program, call));
        if (number == seen.Count)
        {
            seen.Add(function);
            draws.Add(does);
            facts.Add(about);
        }
        else
        {
            seen[number] = function;
            draws[number] = does;
            facts[number] = about;
        }
        return does;
    }

    void Rewrite(Program program, Found known, List<bool> isLibrary, int number, List<Function> functions)
    {
        var writer = new DrawWriter { Program = program, Found = known, Facts = facts, IsLibrary = isLibrary, Taken = taken, Number = number, Functions = functions, Wrong = wrong };
        var function = program.Functions[number];
        var body = writer.All(function.Body);
        if (rewritten.GetOrNull(number) is not { } last || last.Was != function)
        {
            last = new Rewritten(function, new Function { Name = function.Name, Locals = function.Locals, ParameterCount = function.ParameterCount, Result = function.Result, Body = body });
            rewritten[number] = last;
        }
        functions[number] = last.Now;
    }
}

// Goes through one function that draws.
class DrawWriter
{
    public required Program Program;
    public required Found Found;
    public required List<Facts?> Facts;
    public required List<bool> IsLibrary;
    public required Dictionary<DrawKey, Taken> Taken;
    public required int Number; // of the function
    public required List<Function> Functions; // of the program that comes out
    public required List<Error> Wrong;
    int count = 0;

    public List<Statement> All(List<Statement> statements) => statements.Select(statement => statement with { Form = One(statement) });

    StatementForm One(Statement statement)
    {
        switch (statement.Form)
        {
            case Evaluate x:
                if (x.Value is Call call && Splitter.IsDraw(Program, call.Function)) return new Evaluate(Draw(call, statement.At));
                return x;
            case StoreLocal x:
                if (x.Value is Call made && Splitter.IsList(Program, made.Function)) return x with { Value = Items(made, statement.At) };
                return x;
            case If x: return x with { Then = All(x.Then), Else = All(x.Else) };
            case Loop x: return x with { Body = All(x.Body) };
            case Switch x: return x with { Arms = x.Arms.Select(arm => arm with { Body = All(arm.Body) }), Else = x.Else is { } rest ? All(rest) : null };
            default: return statement.Form;
        }
    }

    // The call of the host function: how many corners, how many of them, what the two functions keep, the options.
    Expression Draw(Call call, Span at)
    {
        var isMany = Program.Functions[call.Function].Name.StartsWith("Lub.Gpu.DrawMany");
        var first = isMany ? 2 : 1;
        var key = new DrawKey(Number, count);
        count++;
        List<Expression> given = [call.Arguments[0], isMany ? call.Arguments[1] : new IntLiteral(1)];
        if (call.Arguments[first] is not NewFunc corner || call.Arguments[first + 1] is not NewFunc pixel)
        {
            if (Program.Homes[Number] is { } home) Wrong.Add(new Error(new Place(home.File, home.Start + at.Start, home.Start + at.End), "a draw takes its functions where it is written"));
            return call;
        }
        List<int> signature = [corner.Function, pixel.Function, isMany ? 1 : 0];
        foreach (var keep in corner.Keeps) signature.Add(Give(given, keep));
        signature.Add(-1);
        foreach (var keep in pixel.Keeps) signature.Add(Give(given, keep));
        given.Add(call.Arguments[first + 2]);
        foreach (var one in given) signature.Add(Types.Of(one).Number);
        var made = Taken.GetOrNull(key) is { } known && IsFresh(known, signature) ? known : Take(key, signature, given, corner, pixel, isMany, at);
        if (made.Cut.Wrong is { } wrong)
        {
            Wrong.Add(wrong);
            Taken.Remove(key);
            return call;
        }
        var values = ValuesOf(made.Cut);
        if (made.Host is not { } host || made.At != at || !IsSame(made.Values, values))
        {
            host = new HostWriter { Program = Program, Found = Found, Cut = made.Cut, Values = values, Texts = pixel.Function, At = at }.Write(Program.Functions[corner.Function].Name, $"{Program.Functions[Number].Name}#{key.Number}", given.Count);
            made.At = at;
            made.Values = values;
            made.Host = host;
        }
        Functions[corner.Function] = host;
        Functions[pixel.Function] = made.Texts;
        return new Call(corner.Function, given, Types.None);
    }

    // The call of the host function that has the GPU calculate a list: its key, how many items, how many have room, what the function keeps.
    Expression Items(Call call, Span at)
    {
        var isSome = Program.Functions[call.Function].Name.StartsWith("Lub.Gpu.Collect");
        var key = new DrawKey(Number, count);
        count++;
        List<Expression> given = [call.Arguments[0], call.Arguments[1], isSome ? call.Arguments[2] : call.Arguments[1]];
        if (call.Arguments[isSome ? 3 : 2] is not NewFunc item)
        {
            if (Program.Homes[Number] is { } home) Wrong.Add(new Error(new Place(home.File, home.Start + at.Start, home.Start + at.End), "a list of the GPU takes its function where it is written"));
            return call;
        }
        List<int> signature = [item.Function, isSome ? 1 : 0];
        foreach (var keep in item.Keeps) signature.Add(Give(given, keep, 3));
        foreach (var one in given) signature.Add(Types.Of(one).Number);
        var made = Taken.GetOrNull(key) is { } known && IsFresh(known, signature) ? known : TakeItems(key, signature, given, item, isSome, at);
        if (made.Cut.Wrong is { } wrong)
        {
            Wrong.Add(wrong);
            Taken.Remove(key);
            return call;
        }
        var values = ValuesOf(made.Cut);
        if (made.Host is not { } host || made.At != at || !IsSame(made.Values, values))
        {
            host = new HostWriter { Program = Program, Found = Found, Cut = made.Cut, Values = values, Texts = -1, At = at }.WriteItems(Program.Functions[item.Function].Name, $"{Program.Functions[Number].Name}#{key.Number}", given.Count, made.Corners, call.Type, isSome);
            made.At = at;
            made.Values = values;
            made.Host = host;
        }
        Functions[item.Function] = host;
        return new Call(item.Function, given, call.Type);
    }

    Taken TakeItems(DrawKey key, List<int> signature, List<Expression> given, NewFunc item, bool isSome, Span at)
    {
        var cut = new Cutter { Program = Program, Found = Found, Known = Facts, IsLibrary = IsLibrary };
        foreach (var one in given) _ = cut.NewHostLocal(Types.Of(one));
        List<Held> keeps = [];
        for (var i = 0; i < item.Keeps.Count; i++) keeps.Add(Given(cut, signature[2 + i], item.Keeps[i]));
        cut.CutItems(Number, at, new Fun(item.Function, keeps), 1, isSome ? 2 : null);
        var made = new Taken { Signature = signature, Cut = cut, Corners = cut.Wrong == null ? new SpirvWriter { Stage = cut.Items, Found = Found }.Write() : "", Pixels = "", Texts = Program.Functions[item.Function] };
        Taken[key] = made;
        return made;
    }

    List<float> ValuesOf(Cutter cut) => cut.Turnables.Select(one => Facts[one.Function] is { } facts ? facts.Values[one.Which] : 0);

    static bool IsSame(List<float> ones, List<float> others)
    {
        if (ones.Count != others.Count) return false;
        for (var i = 0; i < ones.Count; i++)
            if (Bits.OfFloat(ones[i]) != Bits.OfFloat(others[i])) return false;
        return true;
    }

    // The place among what is given. The same expression is given once.
    static int Give(List<Expression> given, Expression keep, int from = 2)
    {
        for (var i = from; i < given.Count; i++)
            if (SameIl.IsSame(given[i], keep)) return i;
        given.Add(keep);
        return given.Count - 1;
    }

    bool IsFresh(Taken known, List<int> signature)
    {
        if (known.Signature.Count != signature.Count) return false;
        for (var i = 0; i < signature.Count; i++)
            if (known.Signature[i] != signature[i]) return false;
        return known.Cut.ReadFunctions.All(one => Facts[one.Number] is { } facts && facts.Same == one.Was) && known.Cut.ReadTypes.All(one => Program.Types[one.Type.Number] == one.Was);
    }

    Taken Take(DrawKey key, List<int> signature, List<Expression> given, NewFunc corner, NewFunc pixel, bool isMany, Span at)
    {
        var cut = new Cutter { Program = Program, Found = Found, Known = Facts, IsLibrary = IsLibrary };
        foreach (var one in given) _ = cut.NewHostLocal(Types.Of(one));
        List<Held> cornerKeeps = [];
        for (var i = 0; i < corner.Keeps.Count; i++) cornerKeeps.Add(Given(cut, signature[3 + i], corner.Keeps[i]));
        List<Held> pixelKeeps = [];
        for (var i = 0; i < pixel.Keeps.Count; i++) pixelKeeps.Add(Given(cut, signature[4 + corner.Keeps.Count + i], pixel.Keeps[i]));
        cut.Cut(Number, at, new Fun(corner.Function, cornerKeeps), new Fun(pixel.Function, pixelKeeps), isMany);
        var corners = "";
        var pixels = "";
        if (cut.Wrong == null)
        {
            corners = new SpirvWriter { Stage = cut.Corners, Found = Found }.Write();
            pixels = new SpirvWriter { Stage = cut.Pixels, Found = Found }.Write();
        }
        var texts = Taken.GetOrNull(key) is { } last && last.Corners == corners && last.Pixels == pixels && last.Texts.Name == Program.Functions[pixel.Function].Name ? last.Texts : TextsOf(Program.Functions[pixel.Function].Name, corners, pixels);
        var made = new Taken { Signature = signature, Cut = cut, Corners = corners, Pixels = pixels, Texts = texts };
        Taken[key] = made;
        return made;
    }

    // The text of the shader for the corners with 0, and otherwise the one for the pixels.
    static Function TextsOf(string name, string corners, string pixels)
    {
        var at = new Span(0, 0);
        var isFirst = new Compare(Relation.Equal, NumberKind.Int, new LoadLocal(0, Types.Int), new IntLiteral(0));
        List<Statement> body = [new Statement(at, new If(isFirst, [new Statement(at, new Return(new StringLiteral(corners)))], [])), new Statement(at, new Return(new StringLiteral(pixels)))];
        return new Function { Name = name, Locals = [new Local("which", Types.Int)], ParameterCount = 1, Result = Types.String, Body = body };
    }

    static Held Given(Cutter cut, int local, Expression keep) => new Once(cut.Host.Local(local, Types.Of(keep)), HostCode.None);
}

// Writes the function that the CPU runs in the place of a draw.
class HostWriter
{
    public required Program Program;
    public required Found Found;
    public required Cutter Cut;
    public required List<float> Values; // of the numbers in the source
    public required int Texts; // the function that gives the shaders
    public required Span At;
    List<Local> locals = [];
    List<Statement> body = [];

    public Function Write(string name, string key, int given)
    {
        locals = [.. Cut.Locals];
        var nothing = new Return(new NewValue([], Types.None));
        Do(new If(new Or(IsNone(0), IsNone(1)), [new Statement(At, nothing)], []));
        Begin();
        var corners = Words(Cut.Corners);
        var pixels = Words(Cut.Pixels);
        List<Expression> arguments = [new StringLiteral(key), Text(0), Text(1), Get(0), Get(1), Get(corners), Get(pixels), Textures(Cut.Corners), Textures(Cut.Pixels), Buffers(Cut.Corners), Buffers(Cut.Pixels), Get(given - 1)];
        Do(new Evaluate(new Call(Found.Draw, arguments, Types.None)));
        Do(nothing);
        return new Function { Name = name, Locals = locals, ParameterCount = given, Result = Types.None, Body = body };
    }

    // Gives the list: its buffer, how many items have room, and none for the CPU.
    public Function WriteItems(string name, string key, int given, string text, TypeId list, bool isSome)
    {
        locals = [.. Cut.Locals];
        Begin();
        var words = Words(Cut.Items);
        List<Expression> arguments = [Get(0), new StringLiteral(key), new StringLiteral(text), Get(1), Get(2), new IntLiteral(Cut.Items.Result.Count), new BoolLiteral(isSome), new IntLiteral(NumberOf(text)), Get(words), Textures(Cut.Items), Buffers(Cut.Items)];
        if (Program.Types[list.Number].Shape is ValueShape shape) Do(new Return(new NewValue([new Call(Found.Fill, arguments, shape.Parts[0].Type), Get(2), new BoolLiteral(isSome), new NewList([], shape.Parts[3].Type)], list)));
        return new Function { Name = name, Locals = locals, ParameterCount = given, Result = list, Body = body };
    }

    // One for each text, so that nobody has to go through it while the game runs.
    static int NumberOf(string text)
    {
        var number = -2128831035;
        foreach (var one in text.Utf8()) number = (number ^ one) * 16777619;
        return number;
    }

    // What is calculated before anything is sent. The locals are a copy, because what the cutter found is used again when the draw only moves.
    void Begin()
    {
        for (var i = 0; i < Values.Count; i++) Do(new StoreLocal(Cut.Turnables[i].Local, new FloatLiteral(Values[i])));
        for (var i = 0; i < Cut.Lets.Count; i++) Do(new StoreLocal(Cut.LetLocals[i], Cut.Host.Nodes[Cut.Lets[i]]));
    }

    Expression Text(int which) => new Call(Texts, [new IntLiteral(which)], Types.String);

    int NewLocal(TypeId type)
    {
        locals.Add(new Local("", type));
        return locals.Count - 1;
    }

    Expression Textures(Stage stage) => new NewList(stage.Textures.Select(node => Cut.Host.Nodes[node]), Found.Textures);

    Expression Buffers(Stage stage) => new NewList(stage.Lists.Select(node => Cut.Host.Nodes[node]), Found.Buffers);

    // The local with all that the stage reads.
    int Words(Stage stage)
    {
        var words = NewLocal(Found.Fours);
        if (stage.Sent.Count == 0)
        {
            Do(new StoreLocal(words, new NewList(Rows(stage.Slots), Found.Fours)));
            return words;
        }
        var rows = NewLocal(Found.Fours);
        Do(new StoreLocal(rows, new NewList([], Found.Fours)));
        foreach (var list in stage.Sent) Send(list, rows, stage.Slots.Count);
        // Last, because the start of each list is among them
        Do(new StoreLocal(words, new NewList(Rows(stage.Slots), Found.Fours)));
        Do(new AddItems(Get(words), Get(rows)));
        return words;
    }

    void Do(StatementForm form) => body.Add(new Statement(At, form));
    Expression Get(int local) => new LoadLocal(local, locals[local].Type);
    Expression IsNone(int local) => new Compare(Relation.LessOrEqual, NumberKind.Int, Get(local), new IntLiteral(0));
    static Expression Sum(Expression a, Expression b) => new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, a, b);

    // What the GPU reads of each item, one item behind the other. A list without items has one row of zeros, so that there is something to read.
    void Send(Listed list, int rows, int slots)
    {
        var from = Cut.Host.Nodes[list.List];
        var at = NewLocal(Types.Int);
        Do(new StoreLocal(list.Start, Sum(new LoadCount(Get(rows)), new IntLiteral((slots + 3) / 4))));
        Do(new StoreLocal(at, new IntLiteral(0)));
        List<Statement> each =
        [
            new Statement(At, new If(new Compare(Relation.GreaterOrEqual, NumberKind.Int, Get(at), new LoadCount(from)), [new Statement(At, new Break(0))], [])),
            new Statement(At, new StoreLocal(list.Item, new LoadItem(from, Get(at), locals[list.Item].Type))),
        ];
        foreach (var row in Rows(list.Columns)) each.Add(new Statement(At, new AddItem(Get(rows), row)));
        Do(new Loop(0, each, [new Statement(At, new StoreLocal(at, Sum(Get(at), new IntLiteral(1))))]));
        List<Statement> none = [];
        for (var i = 0; i < list.Columns.Count; i += 4) none.Add(new Statement(At, new AddItem(Get(rows), new NewValue([new FloatLiteral(0), new FloatLiteral(0), new FloatLiteral(0), new FloatLiteral(0)], Found.Four))));
        Do(new If(new Compare(Relation.Equal, NumberKind.Int, new LoadCount(from), new IntLiteral(0)), none, []));
    }

    List<Expression> Rows(List<int> nodes)
    {
        List<Expression> rows = [];
        for (var i = 0; i < nodes.Count; i += 4)
        {
            List<Expression> parts = [];
            for (var k = i; k < i + 4; k++) parts.Add(k < nodes.Count ? Word(Cut.Host.Nodes[nodes[k]]) : new FloatLiteral(0));
            rows.Add(new NewValue(parts, Found.Four));
        }
        return rows;
    }

    // Everything goes over as floats.
    Expression Word(Expression value)
    {
        var type = Types.Of(value);
        if (type == Types.Float) return value;
        if (type == Types.Bool) return new Conditional(value, new FloatLiteral(1), new FloatLiteral(0));
        var whole = type == Types.Byte ? new Convert(NumberKind.Byte, NumberKind.Int, value) : type == Types.Int ? value : new EnumNumber(value);
        return new CallExternal(Found.FloatOf, [whole], Types.Float);
    }
}
