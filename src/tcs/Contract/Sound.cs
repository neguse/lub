using Shapes;

namespace Il;

// What is always true of a Program, as code. Bind promises it and the layers behind it build on it; the tests ask after every Bind, a release
// never does. It goes through a function the way the function runs, so it also knows which locals are certainly set and which places are never
// reached.
class Sound
{
    public required Program Program;
    Function function = new Function { Name = "", Locals = [], ParameterCount = 0, Result = Types.None, Body = [] };
    List<OpenLoop> loops = [];
    // For each local whether it is certainly set; null where no way leads.
    List<bool>? set = null;
    // The locals that the expression around has read so far, and in how many expressions the statement stands.
    List<int> read = [];
    int depth = 0;
    List<string> wrong = [];

    // What is wrong, each with the function it stands in. Nothing is wrong in what Bind hands on.
    public static List<string> Check(Program program)
    {
        var sound = new Sound { Program = program };
        sound.AskProgram();
        foreach (var one in program.Functions)
            if (one.Name != "") sound.AskFunction(one);
        return sound.wrong;
    }

    void Ask(bool holds, string otherwise)
    {
        if (!holds) wrong.Add($"{function.Name}: {otherwise}");
    }

    // Nothing leads to what is gone.
    void AskThere(string name, string what) => Ask(name != "", $"{what} that is gone");

    string NameOf(TypeId type) => Program.Types[type.Number].Name;
    Shape ShapeOf(TypeId type) => Program.Types[type.Number].Shape;

    // ---- The program

    void AskProgram()
    {
        var plains = Enum.GetValues<Plain>();
        for (var i = 0; i < plains.Count; i++) Ask(Program.Types[i].Shape is Plain plain && plain == plains[i], $"type {i} is not {plains[i]}");
        HashSet<string> names = [];
        for (var i = 0; i < Program.Types.Count; i++)
        {
            var type = Program.Types[i];
            if (type.Name == "") continue;
            Ask(!names.Contains(type.Name), $"two types are named {type.Name}");
            names.Add(type.Name);
            Ask(i < plains.Count || type.Shape is not Plain, $"{type.Name} has no shape");
            foreach (var inside in InsideOf(type.Shape)) AskThere(NameOf(inside), $"in {type.Name} a type");
            if (type.Shape is ClassShape made) AskClass(new TypeId(i), made);
            if (type.Shape is ValueShape value)
                foreach (var part in value.Parts)
                    if (part.Default is { } number) AskTakes(Program.Functions[number], [], part.Type);
        }
        HashSet<string> functions = [];
        Ask(Program.Homes.Count == Program.Functions.Count, "not every function has its Home");
        foreach (var one in Program.Functions)
        {
            if (one.Name == "") continue;
            Ask(!functions.Contains(one.Name), $"two functions are named {one.Name}");
            functions.Add(one.Name);
        }
        List<int> before = [];
        foreach (var number in Program.StaticOrder)
        {
            var one = Program.Statics[number];
            AskThere(one.Name, "a static in the order");
            AskTakes(Program.Functions[one.Initial], [], one.Type);
            Ask(one.Reads.All(other => before.Contains(other)), $"{one.Name} gets its value before what it reads");
            before.Add(number);
        }
        Ask(before.Count == Program.Statics.Where(one => one.Name != "").Count, "a static is missing in the order");
        foreach (var game in Program.Games)
        {
            AskTakes(Program.Functions[game.Make], [], Types.None);
            AskTakes(Program.Functions[game.Init], [], Types.None);
            AskTakes(Program.Functions[game.Frame], [Types.Float], Types.None);
        }
        if (Program.Main is { } main) AskTakes(Program.Functions[main], [], Types.None);
    }

    void AskClass(TypeId type, ClassShape made)
    {
        AskTakes(Program.Functions[made.Maker], [type], Types.None);
        foreach (var does in made.Implements)
        {
            var asked = MethodsOf(does.Interface);
            Ask(asked.Count == does.Functions.Count, $"{NameOf(type)} does not do all of {NameOf(does.Interface)}");
            for (var i = 0; i < asked.Count; i++) AskTakes(Program.Functions[does.Functions[i]], [type, .. asked[i].Parameters], asked[i].Result);
        }
    }

    void AskTakes(Function asked, List<TypeId> parameters, TypeId result)
    {
        AskThere(asked.Name, "a function");
        var own = asked.Locals.Take(asked.ParameterCount).Select(local => local.Type);
        Ask(own.Count == parameters.Count && asked.Result == result, $"{asked.Name} has another form than it is used with");
        for (var i = 0; i < own.Count && i < parameters.Count; i++) Ask(own[i] == parameters[i], $"{asked.Name} takes another type in place {i}");
    }

    // ---- Statements

    void AskFunction(Function one)
    {
        function = one;
        Ask(one.ParameterCount <= one.Locals.Count, "more parameters than locals");
        foreach (var local in one.Locals) AskThere(NameOf(local.Type), "a type");
        set = [.. Lists.Repeat(true, one.ParameterCount), .. Lists.Repeat(false, one.Locals.Count - one.ParameterCount)];
        read = [];
        AskAll(one.Body);
        Ask(set == null, "the end can be reached without a Return");
    }

    void AskAll(List<Statement> statements)
    {
        var around = read.Count;
        foreach (var statement in statements)
        {
            AskOne(statement.Form, around);
            Forget(around);
        }
    }

    // Where an expression ends, it no longer matters what it has read: only the first ones do, which the expression around has read.
    void Forget(int around)
    {
        while (read.Count > around) read.RemoveAt(read.Count - 1);
    }

    bool HasRead(int local, int around)
    {
        for (var i = 0; i < around; i++)
            if (read[i] == local) return true;
        return false;
    }

    void AskType(Expression e, TypeId wanted, string what)
    {
        AskValue(e);
        Ask(Types.Of(e) == wanted, $"{what} is {NameOf(Types.Of(e))}, not {NameOf(wanted)}");
    }

    // `around` says how many of the locals in `read` the expression around the statement has read.
    void AskOne(StatementForm form, int around)
    {
        switch (form)
        {
            case StoreLocal x:
                AskType(x.Value, function.Locals[x.Local].Type, $"the value for local {x.Local} {function.Locals[x.Local].Name}");
                Ask(!HasRead(x.Local, around), $"local {x.Local} {function.Locals[x.Local].Name} is set inside of an expression that has read it");
                if (set is { } known) set = [.. known.Take(x.Local), true, .. known.Skip(x.Local + 1)];
                break;
            case StoreStatic x:
                AskThere(Program.Statics[x.Static].Name, "a static");
                AskType(x.Value, Program.Statics[x.Static].Type, $"the value for {Program.Statics[x.Static].Name}");
                break;
            case StoreField x:
                AskValue(x.Object);
                AskThere(FieldsOf(Types.Of(x.Object))[x.Field].Name, "a field");
                AskType(x.Value, FieldsOf(Types.Of(x.Object))[x.Field].Type, "the value for a field");
                break;
            case StoreItem x:
                AskValue(x.List);
                AskType(x.At, Types.Int, "the place in a list");
                AskType(x.Value, ItemOf(Types.Of(x.List)), "the value for an item");
                break;
            case AddItem x:
                AskValue(x.List);
                AskType(x.Value, ItemOf(Types.Of(x.List)), "the new item");
                break;
            case AddItems x:
                AskValue(x.List);
                _ = ItemOf(Types.Of(x.List));
                AskType(x.From, Types.Of(x.List), "the list that is added");
                break;
            case AddMemory x:
                AskValue(x.List);
                Ask(ItemOf(Types.Of(x.List)) == Types.Float, $"memory behind the items of {NameOf(Types.Of(x.List))}");
                AskValue(x.From);
                Ask(Memory.WordsOf(ItemOf(Types.Of(x.From)), type => Program.Types[type.Number].Shape) != null, $"the memory of {NameOf(Types.Of(x.From))}, whose items are not the same words everywhere");
                break;
            case InsertItem x:
                AskValue(x.List);
                AskType(x.At, Types.Int, "the place in a list");
                AskType(x.Value, ItemOf(Types.Of(x.List)), "the new item");
                break;
            case RemoveItem x:
                AskValue(x.List);
                _ = ItemOf(Types.Of(x.List));
                AskType(x.At, Types.Int, "the place in a list");
                break;
            case ClearList x:
                AskValue(x.List);
                _ = ItemOf(Types.Of(x.List));
                break;
            case Evaluate x: AskValue(x.Value); break;
            case If x:
                var ways = AskCondition(x.Condition, "the condition of an if");
                Forget(around);
                set = ways.WhenTrue;
                AskAll(x.Then);
                var then = set;
                set = ways.WhenFalse;
                AskAll(x.Else);
                set = Join(then, set);
                break;
            case Switch x: AskSwitch(x, around); break;
            case Loop x: AskLoop(x); break;
            case Break x:
                if (LoopOf(x.Loop) is { } left) left.Behind = Join(left.Behind, set);
                set = null;
                break;
            case Continue x:
                if (LoopOf(x.Loop) is { } again) again.AtStep = Join(again.AtStep, set);
                set = null;
                break;
            case Return x:
                Ask(depth == 0, "a return inside of an expression");
                AskType(x.Value, function.Result, "the result");
                set = null;
                break;
            case Stop x:
                AskType(x.Text, Types.String, "the text of a bug");
                set = null;
                break;
        }
    }

    void AskSwitch(Switch form, int around)
    {
        AskValue(form.On);
        Forget(around);
        var all = NumbersOf(Types.Of(form.On));
        HashSet<int> numbers = [];
        foreach (var arm in form.Arms)
            foreach (var number in arm.Numbers)
            {
                Ask(all is not { } some || some.Contains(number), $"an arm for {number}, which no {NameOf(Types.Of(form.On))} has");
                Ask(!numbers.Contains(number), $"two arms for {number}");
                numbers.Add(number);
            }
        var before = set;
        List<bool>? behind = null;
        foreach (var arm in form.Arms)
        {
            set = before;
            AskAll(arm.Body);
            behind = Join(behind, set);
        }
        // Where every number has its arm, no way leads to an Else.
        var isWhole = all is { } each && each.Items().All(number => numbers.Contains(number));
        Ask(isWhole == (form.Else == null), "an Else behind arms for everything, or none behind others");
        set = isWhole ? null : before;
        AskAll(form.Else ?? []);
        set = Join(behind, set);
    }

    // The numbers that a switch can meet; null for any.
    HashSet<int>? NumbersOf(TypeId type)
    {
        HashSet<int> numbers = [];
        if (ShapeOf(type) is EnumShape form)
            foreach (var name in form.Names) numbers.Add(name.Number);
        else if (ShapeOf(type) is UnionShape or MaybeShape)
            for (var i = 0; i < CasesOf(type).Count; i++) numbers.Add(i);
        else
        {
            Ask(type == Types.Int, $"a switch over {NameOf(type)}");
            return null;
        }
        return numbers;
    }

    void AskLoop(Loop form)
    {
        Ask(!loops.Any(around => around.Number == form.Number), $"loop {form.Number} stands in itself");
        var loop = new OpenLoop { Number = form.Number, Depth = depth };
        loops.Add(loop);
        AskAll(form.Body);
        set = Join(set, loop.AtStep);
        AskAll(form.Step);
        loops.RemoveAt(loops.Count - 1);
        set = loop.Behind;
    }

    OpenLoop? LoopOf(int number)
    {
        var loop = loops.FirstOrNull(around => around.Number == number);
        Ask(loop != null, $"leaves loop {number} from outside of it");
        Ask(loop is not { } left || left.Depth == depth, $"leaves loop {number} from inside of an expression");
        return loop;
    }

    // What is certainly set where two ways meet.
    static List<bool>? Join(List<bool>? a, List<bool>? b)
    {
        if (a is not { } one) return b;
        if (b is not { } other) return a;
        List<bool> both = [];
        for (var i = 0; i < one.Count; i++) both.Add(one[i] && other[i]);
        return both;
    }

    // ---- Expressions. The parts are asked in the order in which they run.

    void AskValue(Expression e)
    {
        switch (e)
        {
            case IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral: break;
            case EnumLiteral x: Ask(ShapeOf(x.Type) is EnumShape names && names.Names.Any(name => name.Number == x.Number), "a name that its enum does not have"); break;
            case LoadLocal x:
                Ask(function.Locals[x.Local].Type == x.Type, $"local {x.Local} {function.Locals[x.Local].Name} read as {NameOf(x.Type)}");
                if (set is { } known) Ask(known[x.Local], $"local {x.Local} {function.Locals[x.Local].Name} is read and may not be set");
                read.Add(x.Local);
                break;
            case LoadStatic x:
                AskThere(Program.Statics[x.Static].Name, "a static");
                Ask(Program.Statics[x.Static].Type == x.Type, $"{Program.Statics[x.Static].Name} read as {NameOf(x.Type)}");
                break;
            case LoadField x:
                AskValue(x.Object);
                AskThere(FieldsOf(Types.Of(x.Object))[x.Field].Name, "a field");
                Ask(FieldsOf(Types.Of(x.Object))[x.Field].Type == x.Type, $"a field read as {NameOf(x.Type)}");
                break;
            case LoadPart x:
                AskValue(x.Value);
                Ask(PartsOf(Types.Of(x.Value))[x.Part].Type == x.Type, $"a part read as {NameOf(x.Type)}");
                break;
            case LoadItem x:
                AskValue(x.List);
                AskType(x.At, Types.Int, "the place in a list");
                Ask(ItemOf(Types.Of(x.List)) == x.Type, $"an item read as {NameOf(x.Type)}");
                break;
            case LoadCount x:
                AskValue(x.List);
                _ = ItemOf(Types.Of(x.List));
                break;
            case LoadCase x:
                AskValue(x.Union);
                Ask(CasesOf(Types.Of(x.Union))[x.Case] == x.Type, $"a case read as {NameOf(x.Type)}");
                break;
            case Arithmetic x:
                AskType(x.Left, Types.OfNumber(x.Number), "the left side");
                AskType(x.Right, IsShift(x.Operator) ? Types.Int : Types.OfNumber(x.Number), "the right side");
                Ask(x.Number != NumberKind.Byte, "bytes are calculated as int");
                Ask(x.Number < NumberKind.Float || !IsOnBits(x.Operator), $"{x.Operator} of {x.Number}");
                break;
            case Negate x:
                AskType(x.Of, Types.OfNumber(x.Number), "what is negated");
                Ask(x.Number != NumberKind.Byte, "bytes are calculated as int");
                break;
            case Convert x:
                AskType(x.Of, Types.OfNumber(x.From), "what is converted");
                Ask(x.From != x.To, "a conversion to the same");
                break;
            case Compare x:
                AskType(x.Left, Types.OfNumber(x.Number), "the left side");
                AskType(x.Right, Types.OfNumber(x.Number), "the right side");
                Ask(x.Number != NumberKind.Byte, "bytes are compared as int");
                break;
            case Equal x:
                AskValue(x.Left);
                AskType(x.Right, Types.Of(x.Left), "the right side");
                var compared = Types.Of(x.Left);
                Ask(compared == Types.Bool || compared == Types.String || ShapeOf(compared) is EnumShape or ClassShape or InterfaceShape, $"{NameOf(compared)} is not compared at once");
                break;
            case Not or And or Or:
                var ways = AskWays(e);
                set = Join(ways.WhenTrue, ways.WhenFalse);
                break;
            case Conditional x: AskConditional(x); break;
            case NewValue x: AskParts(x); break;
            case NewCase x: AskType(x.Of, CasesOf(x.Type)[x.Case], "the content of a case"); break;
            case NewObject x: AskFields(x); break;
            case NewList x:
                foreach (var item in x.Items) AskType(item, ItemOf(x.Type), "an item");
                break;
            case NewFilled x:
                AskType(x.Item, ItemOf(x.Type), "an item");
                AskType(x.Count, Types.Int, "how many items there are");
                break;
            case NewString x:
                foreach (var piece in x.Pieces) AskType(piece, Types.String, "a piece of a string");
                break;
            case NewFunc: Ask(false, "a function that is not an argument"); break;
            case IsCase x:
                AskValue(x.Union);
                Ask(x.Case >= 0 && x.Case < CasesOf(Types.Of(x.Union)).Count, "a case that its union does not have");
                break;
            case EnumNumber x:
                AskValue(x.Of);
                Ask(ShapeOf(Types.Of(x.Of)) is EnumShape, "the number of what is no enum");
                break;
            case AsInterface x:
                AskValue(x.Object);
                Ask(ShapeOf(Types.Of(x.Object)) is ClassShape able && able.Implements.Any(does => does.Interface == x.Type), $"an object that is no {NameOf(x.Type)}");
                break;
            case Call x:
                var called = Program.Functions[x.Function];
                AskThere(called.Name, "a function");
                AskArguments(x.Arguments, called.Locals.Take(called.ParameterCount).Select(local => local.Type));
                Ask(called.Result == x.Type, $"{called.Name} does not give {NameOf(x.Type)}");
                break;
            case CallExternal x:
                var external = Program.Externals[x.External];
                AskThere(external.Name, "a function written in C");
                AskArguments(x.Arguments, external.Parameters);
                Ask(external.Result == x.Type, $"{external.Name} does not give {NameOf(x.Type)}");
                break;
            case CallInterface x:
                AskValue(x.Object);
                AskFunc(MethodsOf(Types.Of(x.Object))[x.Method], x.Arguments, x.Type);
                break;
            case CallFunc x:
                AskValue(x.Func);
                AskFunc(FuncOf(Types.Of(x.Func)), x.Arguments, x.Type);
                break;
            case Sequence x:
                AskFirst(x);
                AskValue(x.Then);
                break;
        }
    }

    void AskFirst(Sequence form)
    {
        depth++;
        AskAll(form.First);
        depth--;
    }

    static bool IsOnBits(ArithmeticOperator by) => IsShift(by) || by == ArithmeticOperator.And || by == ArithmeticOperator.Or || by == ArithmeticOperator.Xor;
    static bool IsShift(ArithmeticOperator by) => by == ArithmeticOperator.ShiftLeft || by == ArithmeticOperator.ShiftRight || by == ArithmeticOperator.ShiftRightUnsigned;

    void AskConditional(Conditional form)
    {
        var ways = AskCondition(form.Condition, "the condition");
        var before = read.Count;
        set = ways.WhenTrue;
        AskValue(form.Then);
        var behind = set;
        var readThen = read.Skip(before);
        Forget(before);
        set = ways.WhenFalse;
        AskType(form.Else, Types.Of(form.Then), "the other side");
        set = Join(behind, set);
        foreach (var local in readThen) read.Add(local);
    }

    Ways AskCondition(Expression e, string what)
    {
        Ask(Types.Of(e) == Types.Bool, $"{what} is {NameOf(Types.Of(e))}");
        return AskWays(e);
    }

    // A pattern sets its names only when it fits.
    Ways AskWays(Expression e)
    {
        switch (e)
        {
            case BoolLiteral x: return x.Value ? new Ways(set, null) : new Ways(null, set);
            case Not x:
                var turned = AskCondition(x.Of, "what is turned around");
                return new Ways(turned.WhenFalse, turned.WhenTrue);
            case And x:
                var left = AskCondition(x.Left, "the left side");
                set = left.WhenTrue;
                var right = AskCondition(x.Right, "the right side");
                return new Ways(right.WhenTrue, Join(left.WhenFalse, right.WhenFalse));
            case Or x:
                var first = AskCondition(x.Left, "the left side");
                set = first.WhenFalse;
                var second = AskCondition(x.Right, "the right side");
                return new Ways(Join(first.WhenTrue, second.WhenTrue), second.WhenFalse);
            case Sequence x:
                AskFirst(x);
                return AskCondition(x.Then, "what comes after");
            default:
                AskValue(e);
                return new Ways(set, set);
        }
    }

    void AskParts(NewValue made)
    {
        if (made.Type == Types.None)
        {
            Ask(made.Parts.Count == 0, "parts of nothing");
            return;
        }
        var parts = PartsOf(made.Type);
        Ask(parts.Count == made.Parts.Count, $"{made.Parts.Count} parts for {NameOf(made.Type)}");
        for (var i = 0; i < made.Parts.Count; i++) AskType(made.Parts[i], parts[i].Type, $"the part {parts[i].Name}");
    }

    void AskFields(NewObject made)
    {
        var fields = FieldsOf(made.Type);
        foreach (var given in made.Fields) AskType(given.Value, fields[given.Field].Type, $"the value for {fields[given.Field].Name}");
        for (var i = 0; i < fields.Count; i++)
            if (fields[i].IsRequired) Ask(made.Fields.Any(given => given.Field == i), $"no value for {fields[i].Name}");
    }

    void AskFunc(FuncShape asked, List<Expression> arguments, TypeId result)
    {
        AskArguments(arguments, asked.Parameters);
        Ask(asked.Result == result, $"does not give {NameOf(result)}");
    }

    // An argument is the only place where a Func may be made. Where it may be left out, it stands in the case of a T?.
    void AskArguments(List<Expression> arguments, List<TypeId> parameters)
    {
        Ask(arguments.Count == parameters.Count, $"{arguments.Count} arguments for {parameters.Count}");
        for (var i = 0; i < arguments.Count && i < parameters.Count; i++)
            if (arguments[i] is NewFunc made) AskLambda(made, parameters[i]);
            else if (arguments[i] is NewCase some && some.Of is NewFunc inside)
            {
                Ask(some.Type == parameters[i], $"argument {i + 1} is {NameOf(some.Type)}, not {NameOf(parameters[i])}");
                AskLambda(inside, CasesOf(some.Type)[some.Case]);
            }
            else AskType(arguments[i], parameters[i], $"argument {i + 1}");
    }

    void AskLambda(NewFunc made, TypeId wanted)
    {
        Ask(made.Type == wanted, $"a function of another type than {NameOf(wanted)}");
        var asked = FuncOf(made.Type);
        var lambda = Program.Functions[made.Function];
        for (var i = 0; i < made.Keeps.Count; i++) AskType(made.Keeps[i], lambda.Locals[i].Type, $"the kept {lambda.Locals[i].Name}");
        AskTakes(lambda, [.. made.Keeps.Select(kept => Types.Of(kept)), .. asked.Parameters], asked.Result);
    }

    // ---- What a type is made of. Asking a type for what it does not have stops at once: then Bind itself is wrong.

    List<Field> FieldsOf(TypeId type) => ShapeOf(type) is ClassShape x ? x.Fields : throw new Exception($"{function.Name}: {NameOf(type)} has no fields");
    List<Part> PartsOf(TypeId type) => ShapeOf(type) is ValueShape x ? x.Parts : throw new Exception($"{function.Name}: {NameOf(type)} has no parts");
    TypeId ItemOf(TypeId type) => ShapeOf(type) is ListShape x ? x.Item : throw new Exception($"{function.Name}: {NameOf(type)} is no list");
    FuncShape FuncOf(TypeId type) => ShapeOf(type) is FuncShape x ? x : throw new Exception($"{function.Name}: {NameOf(type)} can not be called");
    List<FuncShape> MethodsOf(TypeId type) => ShapeOf(type) is InterfaceShape x ? x.Methods : throw new Exception($"{function.Name}: {NameOf(type)} is no interface");

    // The types that the shape names.
    static List<TypeId> InsideOf(Shape shape)
    {
        switch (shape)
        {
            case Plain or EnumShape: return [];
            case ValueShape x: return x.Parts.Select(part => part.Type);
            case MaybeShape x: return [x.Of];
            case UnionShape x: return x.Cases.Select(one => one.Type);
            case ClassShape x: return [.. x.Fields.Select(field => field.Type), .. x.Implements.Select(one => one.Interface)];
            case ListShape x: return [x.Item];
            case FuncShape x: return [.. x.Parameters, x.Result];
            case InterfaceShape x:
                List<TypeId> inside = [];
                foreach (var method in x.Methods) inside = [.. inside, .. InsideOf(method)];
                return inside;
        }
        throw new Exception("a shape that is none of these");
    }

    List<TypeId> CasesOf(TypeId type) => ShapeOf(type) switch
    {
        UnionShape x => x.Cases.Select(one => one.Type),
        MaybeShape x => [Types.None, x.Of],
        _ => throw new Exception($"{function.Name}: {NameOf(type)} has no cases"),
    };
}

// What is certainly set when a condition is true, and when it is false.
record struct Ways(List<bool>? WhenTrue, List<bool>? WhenFalse);

// A loop that the question stands in: what is certainly set on all the ways that leave it, and on all that go to its Step.
class OpenLoop
{
    public required int Number;
    // In how many expressions the loop stands.
    public required int Depth;
    public List<bool>? Behind = null;
    public List<bool>? AtStep = null;
}
