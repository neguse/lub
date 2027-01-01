using Bind;
using Common;
using Il;
using Layers;
using Shapes;

namespace Split;

record struct DrawKey(int Function, int Number); // which draw in which function

// A function for the GPU that was taken apart, with everything of the program that was read for it.
class Taken
{
    public required List<int> Signature; // what the call says about it
    public required Cutter Cut;
    public required string Text; // the shader
    public required int Version; // of the text
    public required string Name; // of the shader, from the text
    public Span At = new Span(-1, -1);
    public List<float> Values = []; // the numbers that Host has
    public Function? Host = null;
}

// A function that draws, and what became of it.
record struct Rewritten(Function Was, Function Now);

// The layer between Bind and Emit. A function that is handed to the GPU becomes a stage for the GPU and a function for the CPU, which calculates what
// goes over and gives it with the shader as a value. Nobody calls the lambda any more, so the function for the CPU takes its number, and numbers stay
// while the program is edited. A draw that takes its two functions where it is written is a draw with these two values.
// A function is taken apart again only when something that was read for it is another object now (see Shapes.cs).
class Splitter
{
    // A float in the source of the game goes over with the words of a draw. So turning one changes no shader.
    public bool AreNumbersSent = true;
    public List<Form> Forms = [Form.Spirv]; // that a stage is written in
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

    public bool WritesAs(Splitter other)
    {
        if (Forms.Count != other.Forms.Count) return false;
        for (var i = 0; i < Forms.Count; i++)
            if (Forms[i] != other.Forms[i]) return false;
        return true;
    }

    // Whether it stands in the source of the game.
    static bool IsOwn(Program program, List<Parsed> files, int function) => program.Homes[function] is { } home && !files[home.File].IsLibrary;

    // What a function of Lub.Gpu does with the function that it takes. A draw with values takes none.
    public static Taking TakingOf(Program program, int number)
    {
        var name = program.Functions[number].Name;
        // A lambda that stands in one of them has its name before a #
        if (!name.StartsWith("Lub.Gpu.") || name.Contains("#")) return Taking.Nothing;
        if (name.StartsWith("Lub.Gpu.Fill")) return Taking.Fill;
        if (name.StartsWith("Lub.Gpu.Collect")) return Taking.Collect;
        if (name.StartsWith("Lub.Gpu.Corners")) return Taking.Corners;
        if (name.StartsWith("Lub.Gpu.ManyCorners")) return Taking.ManyCorners;
        if (name.StartsWith("Lub.Gpu.Pixels") || name.StartsWith("Lub.Gpu.DeepPixels")) return Taking.Pixels;
        if (name.StartsWith("Lub.Gpu.TargetPixels")) return Taking.TargetPixels;
        if (name.StartsWith("Lub.Gpu.DepthOnly")) return Taking.DepthOnly;
        if (!name.StartsWith("Lub.Gpu.Draw") || name.StartsWith("Lub.Gpu.DrawWith")) return Taking.Nothing;
        return name.StartsWith("Lub.Gpu.DrawMany") ? Taking.DrawMany : Taking.Draw;
    }

    static bool IsForGpu(Program program, int function) => TakingOf(program, function) != Taking.Nothing;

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
        var writer = new DrawWriter { Program = program, Found = known, Forms = Forms, Facts = facts, IsLibrary = isLibrary, Taken = taken, Number = number, Functions = functions, Wrong = wrong };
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

enum Taking { Nothing, Draw, DrawMany, Corners, ManyCorners, Pixels, TargetPixels, DepthOnly, Fill, Collect }

// Goes through one function that hands functions to the GPU.
class DrawWriter
{
    public required Program Program;
    public required Found Found;
    public required List<Form> Forms;
    public required List<Facts?> Facts;
    public required List<bool> IsLibrary;
    public required Dictionary<DrawKey, Taken> Taken;
    public required int Number; // of the function
    public required List<Function> Functions; // of the program that comes out
    public required List<Error> Wrong;
    int count = 0;

    public List<Statement> All(List<Statement> statements) => statements.Select(statement => statement with { Form = Form(statement.Form, statement.At) });
    List<Expression> Every(List<Expression> all, Span at) => all.Select(one => In(one, at));

    StatementForm Form(StatementForm form, Span at) => form switch
    {
        StoreLocal x => x with { Value = In(x.Value, at) },
        StoreStatic x => x with { Value = In(x.Value, at) },
        StoreField x => x with { Object = In(x.Object, at), Value = In(x.Value, at) },
        StoreItem x => new StoreItem(In(x.List, at), In(x.At, at), In(x.Value, at)),
        AddItem x => new AddItem(In(x.List, at), In(x.Value, at)),
        AddItems x => new AddItems(In(x.List, at), In(x.From, at)),
        AddMemory x => new AddMemory(In(x.List, at), In(x.From, at)),
        InsertItem x => new InsertItem(In(x.List, at), In(x.At, at), In(x.Value, at)),
        RemoveItem x => new RemoveItem(In(x.List, at), In(x.At, at)),
        ClearList x => new ClearList(In(x.List, at)),
        Evaluate x => new Evaluate(In(x.Value, at)),
        If x => new If(In(x.Condition, at), All(x.Then), All(x.Else)),
        Switch x => new Switch(In(x.On, at), x.Arms.Select(arm => arm with { Body = All(arm.Body) }), x.Else is { } rest ? All(rest) : null),
        Loop x => x with { Body = All(x.Body), Step = All(x.Step) },
        Break x => x,
        Continue x => x,
        Return x => new Return(In(x.Value, at)),
        Stop x => new Stop(In(x.Text, at)),
    };

    // A function is handed to the GPU anywhere in an expression. `at` is the statement, for the place of what is wrong.
    Expression In(Expression code, Span at) => code switch
    {
        IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral or LoadLocal or LoadStatic => code,
        LoadField x => x with { Object = In(x.Object, at) },
        LoadPart x => x with { Value = In(x.Value, at) },
        LoadItem x => x with { List = In(x.List, at), At = In(x.At, at) },
        LoadCount x => new LoadCount(In(x.List, at)),
        LoadCase x => x with { Union = In(x.Union, at) },
        Arithmetic x => x with { Left = In(x.Left, at), Right = In(x.Right, at) },
        Negate x => x with { Of = In(x.Of, at) },
        Convert x => x with { Of = In(x.Of, at) },
        Compare x => x with { Left = In(x.Left, at), Right = In(x.Right, at) },
        Equal x => new Equal(In(x.Left, at), In(x.Right, at)),
        Not x => new Not(In(x.Of, at)),
        And x => new And(In(x.Left, at), In(x.Right, at)),
        Or x => new Or(In(x.Left, at), In(x.Right, at)),
        Conditional x => new Conditional(In(x.Condition, at), In(x.Then, at), In(x.Else, at)),
        NewValue x => x with { Parts = Every(x.Parts, at) },
        NewCase x => x with { Of = In(x.Of, at) },
        NewObject x => x with { Fields = x.Fields.Select(field => field with { Value = In(field.Value, at) }) },
        NewList x => x with { Items = Every(x.Items, at) },
        NewFilled x => x with { Item = In(x.Item, at), Count = In(x.Count, at) },
        NewString x => new NewString(Every(x.Pieces, at)),
        NewFunc x => x with { Keeps = Every(x.Keeps, at) },
        IsCase x => x with { Union = In(x.Union, at) },
        EnumNumber x => new EnumNumber(In(x.Of, at)),
        AsInterface x => x with { Object = In(x.Object, at) },
        Call x => Called(x with { Arguments = Every(x.Arguments, at) }, at),
        CallExternal x => x with { Arguments = Every(x.Arguments, at) },
        CallInterface x => x with { Object = In(x.Object, at), Arguments = Every(x.Arguments, at) },
        CallFunc x => x with { Func = In(x.Func, at), Arguments = Every(x.Arguments, at) },
        Sequence x => new Sequence(All(x.First), In(x.Then, at)),
    };

    Expression Called(Call call, Span at)
    {
        var taking = Splitter.TakingOf(Program, call.Function);
        switch (taking)
        {
            case Taking.Nothing: return call;
            case Taking.Fill or Taking.Collect: return Items(call, at);
            case Taking.Draw or Taking.DrawMany: return Draw(call, taking == Taking.DrawMany, at);
            default:
                // The value has the code as its one part
                return Stage(call.Arguments[0], taking, at) is { } code ? new NewValue([code], call.Type) : call;
        }
    }

    // A draw with the two functions as values: how many corners, how many of them, the values, the options, the order.
    Expression Draw(Call call, bool isMany, Span at)
    {
        var first = isMany ? 2 : 1;
        var corners = Stage(call.Arguments[first], isMany ? Taking.ManyCorners : Taking.Corners, at);
        var pixels = Stage(call.Arguments[first + 1], Taking.Pixels, at);
        if (corners is not { } corner || pixels is not { } pixel) return call;
        return new Call(Found.Draw, [call.Arguments[0], isMany ? call.Arguments[1] : new IntLiteral(1), corner, pixel, call.Arguments[first + 2], call.Arguments[first + 3]], Types.None);
    }

    // The call of the host function that gives the code of a stage. It gets what the function keeps. null when something is wrong.
    Expression? Stage(Expression function, Taking taking, Span at)
    {
        var key = new DrawKey(Number, count);
        count++;
        if (function is not NewFunc made || Found.Code is not { } code)
        {
            Say(at, "a function for the GPU is written where it is handed over");
            return null;
        }
        List<Expression> given = [];
        List<int> signature = [made.Function, taking switch { Taking.Corners => 0, Taking.ManyCorners => 1, Taking.Pixels => 2, Taking.TargetPixels => 3, _ => 4 }];
        foreach (var keep in made.Keeps) signature.Add(Give(given, keep, 0));
        foreach (var one in given) signature.Add(Types.Of(one).Number);
        var taken = Taken.GetOrNull(key) is { } known && IsFresh(known, signature) ? known : TakeStage(key, signature, given, made, taking, at);
        if (taken.Cut.Wrong is { } wrong)
        {
            Wrong.Add(wrong);
            Taken.Remove(key);
            return null;
        }
        var values = ValuesOf(taken.Cut);
        if (taken.Host is not { } host || taken.At != at || !IsSame(taken.Values, values))
        {
            var stage = (taking == Taking.Corners || taking == Taking.ManyCorners) ? taken.Cut.Corners : taken.Cut.Pixels;
            host = new HostWriter { Program = Program, Found = Found, Cut = taken.Cut, Values = values, At = at }.WriteStage(Program.Functions[made.Function].Name, taken.Name, given.Count, stage, taken.Text, taken.Version, code);
            taken.At = at;
            taken.Values = values;
            taken.Host = host;
        }
        Functions[made.Function] = host;
        return new Call(made.Function, given, code);
    }

    Taken TakeStage(DrawKey key, List<int> signature, List<Expression> given, NewFunc function, Taking taking, Span at)
    {
        var cut = new Cutter { Program = Program, Found = Found, Known = Facts, IsLibrary = IsLibrary };
        foreach (var one in given) _ = cut.NewHostLocal(Types.Of(one));
        List<Held> keeps = [];
        for (var i = 0; i < function.Keeps.Count; i++) keeps.Add(Given(cut, signature[2 + i], function.Keeps[i]));
        var isCorners = (taking == Taking.Corners || taking == Taking.ManyCorners);
        if (isCorners) cut.CutCorners(Number, at, new Fun(function.Function, keeps), taking == Taking.ManyCorners);
        else cut.CutPixels(Number, at, new Fun(function.Function, keeps), taking);
        var text = cut.Wrong == null ? StageText.Write(isCorners ? cut.Corners : cut.Pixels, Found, Forms) : "";
        var made = new Taken { Signature = signature, Cut = cut, Text = text, Version = StageText.VersionOf(text), Name = StageText.KeyOf(text) };
        Taken[key] = made;
        return made;
    }

    void Say(Span at, string what)
    {
        if (Program.Homes[Number] is { } home) Wrong.Add(new Error(new Place(home.File, home.Start + at.Start, home.Start + at.End), what));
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
            Say(at, "a list of the GPU takes its function where it is written");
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
            host = new HostWriter { Program = Program, Found = Found, Cut = made.Cut, Values = values, At = at }.WriteItems(Program.Functions[item.Function].Name, made.Name, given.Count, made.Text, made.Version, call.Type, isSome);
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
        var text = cut.Wrong == null ? StageText.Write(cut.Items, Found, Forms) : "";
        var made = new Taken { Signature = signature, Cut = cut, Text = text, Version = StageText.VersionOf(text), Name = StageText.KeyOf(text) };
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

    static Held Given(Cutter cut, int local, Expression keep) => new Once(cut.Host.Local(local, Types.Of(keep)), HostCode.None);
}

// Writes the function that the CPU runs in the place of a function for the GPU.
class HostWriter
{
    public required Program Program;
    public required Found Found;
    public required Cutter Cut;
    public required List<float> Values; // of the numbers in the source
    public required Span At;
    List<Local> locals = [];
    List<Statement> body = [];

    // Gives the code of the stage: its key, the shader, and what the shader reads.
    public Function WriteStage(string name, string key, int given, Stage stage, string text, int version, TypeId code)
    {
        locals = [.. Cut.Locals];
        Begin();
        var words = Words(stage);
        Do(new Return(new NewValue([new StringLiteral(key), new StringLiteral(text), new IntLiteral(version), Get(words), Bindings(stage)], code)));
        return new Function { Name = name, Locals = locals, ParameterCount = given, Result = code, Body = body };
    }

    // Gives the list: its buffer, how many items have room, and none for the CPU.
    public Function WriteItems(string name, string key, int given, string text, int version, TypeId list, bool isSome)
    {
        locals = [.. Cut.Locals];
        Begin();
        var words = Words(Cut.Items);
        List<Expression> arguments = [Get(0), new StringLiteral(key), new StringLiteral(text), Get(1), Get(2), new IntLiteral(Cut.Items.Result.Count), new BoolLiteral(isSome), new IntLiteral(version), Get(words), Bindings(Cut.Items)];
        if (Program.Types[list.Number].Shape is ValueShape shape) Do(new Return(new NewValue([new Call(Found.Fill, arguments, shape.Parts[0].Type), Get(2), new BoolLiteral(isSome), new NewList([], shape.Parts[3].Type)], list)));
        return new Function { Name = name, Locals = locals, ParameterCount = given, Result = list, Body = body };
    }

    // What is calculated before anything is sent. The locals are a copy, because what the cutter found is used again when the draw only moves.
    void Begin()
    {
        for (var i = 0; i < Values.Count; i++) Do(new StoreLocal(Cut.Turnables[i].Local, new FloatLiteral(Values[i])));
        for (var i = 0; i < Cut.Lets.Count; i++) Do(new StoreLocal(Cut.LetLocals[i], Cut.Host.Nodes[Cut.Lets[i]]));
    }

    int NewLocal(TypeId type)
    {
        locals.Add(new Local("", type));
        return locals.Count - 1;
    }

    // What the stage reads besides the words. The names stand here as literals, so that no draw joins them.
    Expression Bindings(Stage stage)
    {
        List<Expression> all = [];
        for (var i = 0; i < stage.Textures.Count; i++) all.Add(Binding(stage.TextureName(i), Found.TextureCase, stage.Textures[i]));
        for (var i = 0; i < stage.Lists.Count; i++) all.Add(Binding(stage.ListName(i), Found.BufferCase, stage.Lists[i]));
        return new NewList(all, Found.Bindings);
    }

    Expression Binding(string name, int which, int node) =>
        new NewValue([new StringLiteral(name), new NewCase(which, Cut.Host.Nodes[node], Found.BindingValue)], Found.Binding);

    // The local with all that the stage reads: the slots, and behind them the lists.
    int Words(Stage stage)
    {
        var words = NewLocal(Found.Floats);
        // Where a list starts stands in a slot
        // The block of the slots is full rows of four
        var slots = stage.IsForItems() ? stage.Slots.Count : stage.Block() * 4;
        Expression start = new IntLiteral(slots);
        foreach (var list in stage.Sent)
        {
            Do(new StoreLocal(list.Start, start));
            var items = new CallExternal(Found.Most, [new LoadCount(Cut.Host.Nodes[list.List]), new IntLiteral(1)], Types.Int);
            start = Sum(Get(list.Start), new Arithmetic(ArithmeticOperator.Multiply, NumberKind.Int, items, new IntLiteral(list.Words())));
        }
        var first = stage.Slots.Select(node => Word(Cut.Host.Nodes[node]));
        while (first.Count < slots) first.Add(new FloatLiteral(0));
        Do(new StoreLocal(words, new NewList(first, Found.Floats)));
        foreach (var list in stage.Sent) Send(list, words);
        return words;
    }

    void Do(StatementForm form) => body.Add(new Statement(At, form));
    Expression Get(int local) => new LoadLocal(local, locals[local].Type);
    static Expression Sum(Expression a, Expression b) => new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, a, b);

    // The items, one behind the other. A list without items has one of zeros, so that there is something to read.
    void Send(Listed list, int words)
    {
        var from = Cut.Host.Nodes[list.List];
        if (list.Memory == null) SendColumns(list, from, words);
        else Do(new AddMemory(Get(words), from));
        var none = new AddItems(Get(words), new NewFilled(new FloatLiteral(0), new IntLiteral(list.Words()), Found.Floats));
        Do(new If(new Compare(Relation.Equal, NumberKind.Int, new LoadCount(from), new IntLiteral(0)), [new Statement(At, none)], []));
    }

    void SendColumns(Listed list, Expression from, int words)
    {
        var at = NewLocal(Types.Int);
        Do(new StoreLocal(at, new IntLiteral(0)));
        List<Statement> each =
        [
            new Statement(At, new If(new Compare(Relation.GreaterOrEqual, NumberKind.Int, Get(at), new LoadCount(from)), [new Statement(At, new Break(0))], [])),
            new Statement(At, new StoreLocal(list.Item, new LoadItem(from, Get(at), locals[list.Item].Type))),
        ];
        foreach (var column in list.Columns) each.Add(new Statement(At, new AddItem(Get(words), Word(Cut.Host.Nodes[column]))));
        Do(new Loop(0, each, [new Statement(At, new StoreLocal(at, Sum(Get(at), new IntLiteral(1))))]));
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
