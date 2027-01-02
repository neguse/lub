using Common;
using Il;
using Shapes;

namespace Split;

// One call of a function while it is written into a stage.
class Frame
{
    public required int Number;
    public required Function Function;
    public required Facts Facts;
    public required List<Held?> Values; // of each local
    public required int Exit; // the loop that a Return leaves; -1 only it stands only at the end
    public Span At = new Span(0, 0);
    public List<Returned> Returns = [];
    public Dictionary<int, int> Loops = [];
}
record struct Returned(List<Statement> Code, Held Value); // Code is where the value goes once it is known what to put it in

// Two ways, while they are being written.
class Fork
{
    public required Held Condition;
    public required List<Statement> Outer;
    public required bool WasMaybe;
    public required int WasGuard;
    public List<Statement> Then = [];
    public List<Statement> Else = [];
    public bool ReachesThen = true;
}

record struct ReadFunction(int Number, Function Was);
record struct ReadType(TypeId Type, TypeInfo Was);
record struct Turnable(int Function, int Which, int Local); // a number in the source, and where the host function has it
record struct ColumnOf(int List, int Node);

// Takes one function for the GPU apart. Goes through it as if it ran once, for all corners, all pixels or all items. What follows from the values
// around it is left to the CPU, which calculates it when the function is handed over; what differs from corner to corner and from pixel to pixel goes
// into the stage. Nobody writes where the cut goes.
class Cutter
{
    public required Program Program;
    public required Found Found;
    public required List<Facts?> Known; // of each function, kept by the pass
    public required List<bool> IsLibrary; // of each file

    // ---- What comes out
    public Error? Wrong = null;
    public HostCode Host = new HostCode { };
    public List<Local> Locals = []; // of the host function
    public List<int> Lets = []; // the nodes that are calculated first, each with its local in LetLocals
    public List<int> LetLocals = [];
    public List<ReadFunction> ReadFunctions = [];
    public List<ReadType> ReadTypes = [];
    public List<Turnable> Turnables = [];
    public Stage Corners = new Stage { Kind = StageKind.Corners };
    public Stage Pixels = new Stage { Kind = StageKind.Pixels };
    public Stage Items = new Stage { Kind = StageKind.Items };

    HashSet<int> readFunctions = [];
    HashSet<TypeId> readTypes = [];
    Dictionary<int, int> lets = [];
    Dictionary<int, bool> changing = []; // of each function, with all that it calls
    Dictionary<int, bool> stopping = [];
    Dictionary<int, bool> staying = [];

    Stage stage = new Stage { Kind = StageKind.Corners };
    // Of the stage: the local with the word of a node, which list and which texture a node is, and the local with how many words an item takes
    Dictionary<int, int> slots = [];
    Dictionary<int, int> lists = [];
    Dictionary<int, int> textures = [];
    Dictionary<int, int> buffers = [];
    Dictionary<int, int> strides = [];
    List<Statement> code = [];
    List<Frame> frames = [];
    int loops = 0;
    bool isReachable = true;
    bool isMaybe = false; // whether only the GPU knows if this runs
    int guard = HostCode.None; // what the CPU knows about whether this runs
    HashSet<int> left = []; // the loops that have a way out

    Frame Now() => frames[frames.Count - 1];
    Held Plain(int node) => new Once(node, HostCode.None);
    Shape ShapeOf(TypeId type) => Program.Types[Read(type).Number].Shape;
    string NameOf(TypeId type) => Program.Types[type.Number].Name;

    TypeId Read(TypeId type)
    {
        if (readTypes.Contains(type)) return type;
        readTypes.Add(type);
        ReadTypes.Add(new ReadType(type, Program.Types[type.Number]));
        return type;
    }

    Facts FactsOf(int number)
    {
        if (Known[number] is not { } facts) throw new Exception("the pass has looked at every function");
        if (!readFunctions.Contains(number))
        {
            readFunctions.Add(number);
            ReadFunctions.Add(new ReadFunction(number, facts.Same));
        }
        return facts;
    }

    // ---- What a GPU can not do

    // Says it where the writer of the game wrote it: in the innermost function that is not of a library.
    Held Refuse(string why)
    {
        if (Wrong != null) return Plain(Host.Nothing());
        var at = frames.Count - 1;
        while (at > 0 && !IsWritten(frames[at])) at--;
        var frame = frames[at];
        if (Program.Homes[frame.Number] is { } home) Wrong = new Error(new Place(home.File, home.Start + frame.At.Start, home.Start + frame.At.End), $"this runs on the GPU, but {why}{Way(at)}");
        else Wrong = new Error(new Place(0, 0, 0), why);
        return Plain(Host.Nothing());
    }

    bool IsWritten(Frame frame) => Program.Homes[frame.Number] is { } home && !IsLibrary[home.File];

    // The calls that lead to it.
    string Way(int at)
    {
        List<string> names = [];
        for (var i = at; i >= 0; i--) names.Add(frames[i].Function.Name);
        return names.Count < 2 ? "" : $" ({names.Join(", called by ")})";
    }

    Expression Lost()
    {
        _ = Refuse("this value is not one number");
        return new IntLiteral(0);
    }

    // ---- Values

    bool IsNumber(TypeId type) => type == Types.Float || type == Types.Int || type == Types.Bool || type == Types.Byte || ShapeOf(type) is EnumShape;

    TypeId TypeOf(Held value) => value switch
    {
        Once x => Host.TypeOf(x.Node),
        Later x => Types.Of(x.Of),
        Parts x => x.Type,
        OneOf x => x.Type,
        Row x => x.Type,
        Stored x => x.Type,
        Own x => x.Type,
        Inner x => x.Type,
        Fun => Types.None,
    };

    bool IsSame(Held one, Held other) => one is Once a && other is Once b && a == b;
    bool? KnownBool(Held value) => value is Once x ? Host.KnownBool(x.Node) : null;

    // A value of the type, for where there is none.
    int Zero(TypeId type)
    {
        if (type == Types.Float) return Host.Float(0);
        if (type == Types.Int) return Host.Int(0);
        if (type == Types.Bool) return Host.Bool(false);
        if (type == Types.Byte) return Host.Convert(NumberKind.Int, NumberKind.Byte, Host.Int(0));
        if (type == Types.None) return Host.Nothing();
        switch (ShapeOf(type))
        {
            case EnumShape x: return Host.Name(new EnumLiteral(x.Names[0].Number, type));
            case MaybeShape: return Host.OfCase(0, Host.Nothing(), type);
            case UnionShape x: return Host.OfCase(0, Zero(x.Cases[0].Type), type);
            case ValueShape x: return Host.Value(x.Parts.Select(part => Zero(part.Type)), type);
            default:
                _ = Refuse($"a {NameOf(type)} has no value to stand for nothing");
                return Host.Nothing();
        }
    }

    bool HasZero(TypeId type) => type != Types.String && type != Types.Long && type != Types.Double && !(ShapeOf(type) is ClassShape or ListShape or InterfaceShape or FuncShape);

    // The node, calculated only under its condition.
    int Guarded(Once value) => value.When == HostCode.None ? value.Node : Host.Conditional(value.When, value.Node, Zero(Host.TypeOf(value.Node)));

    // Has the CPU calculate it once, before the draw.
    Held Let(int node, int only)
    {
        var type = Host.TypeOf(node);
        if (only != HostCode.None)
        {
            if (!HasZero(type)) return new Once(node, only);
            node = Host.Conditional(only, node, Zero(type));
        }
        if (lets.GetOrNull(node) is { } known) return Plain(Host.Local(known, type));
        var local = NewHostLocal(type);
        lets[node] = local;
        Lets.Add(node);
        LetLocals.Add(local);
        return Plain(Host.Local(local, type));
    }

    public int NewHostLocal(TypeId type)
    {
        Locals.Add(new Local("", type));
        return Locals.Count - 1;
    }

    Held PartOf(Held value, int part, TypeId type)
    {
        if (Wrong != null) return Plain(Host.Nothing());
        switch (value)
        {
            case Once x: return new Once(Host.Part(x.Node, part, type), x.When);
            case Parts x: return x.Of[part];
            case Row x: return x with { Path = Host.Part(x.Path, part, type), Type = type };
            case Stored x: return ShapeOf(x.Type) is ValueShape shape && Memory.PlaceOf(shape.Parts, part, of => ShapeOf(of)) is { } place ? x with { Place = x.Place + place, Type = type } : Refuse("this value has no parts");
            default: return Refuse("this value has no parts");
        }
    }

    Held CaseOf(Held value, int number, TypeId type)
    {
        switch (value)
        {
            case Once x:
                var isThere = Host.IsCase(x.Node, number);
                return Host.KnownBool(isThere) == false ? Plain(Zero(type)) : new Once(Host.Case(x.Node, number, type), Host.Both(x.When, isThere));
            case OneOf x: return x.Of[number] ?? Plain(Zero(type));
            case Row x: return x with { Path = Host.Case(x.Path, number, type), When = Host.Both(x.When, Host.IsCase(x.Path, number)), Type = type };
            case Stored x: return x with { Place = x.Place + Memory.There, Type = type };
            default: return Refuse("this value has no cases");
        }
    }

    Held IsCaseOf(Held value, int number)
    {
        switch (value)
        {
            case Once x: return new Once(Host.IsCase(x.Node, number), x.When);
            case OneOf x: return Compared(Relation.Equal, NumberKind.Int, x.Case, Plain(Host.Int(number)));
            case Row x: return x with { Path = Host.IsCase(x.Path, number), Type = Types.Bool };
            case Stored x: return new Later(new Compare(Relation.Equal, NumberKind.Int, WholeOf(x), new IntLiteral(number)));
            default: return Refuse("this value has no cases");
        }
    }

    List<TypeId> CasesOf(TypeId type)
    {
        switch (ShapeOf(type))
        {
            case MaybeShape x: return [Types.None, x.Of];
            case UnionShape x: return x.Cases.Select(one => one.Type);
            default: return [];
        }
    }

    // The same value taken apart into numbers.
    Held Opened(Held value)
    {
        switch (value)
        {
            case Parts x: return x with { Of = x.Of.Select(part => Opened(part)) };
            case OneOf x: return x with { Of = x.Of.Select(one => OpenedOrNull(one)) };
            case Later: return value;
            default: break;
        }
        var type = TypeOf(value);
        if (type == Types.None || IsNumber(type)) return value;
        if (ShapeOf(type) is ValueShape shape)
        {
            List<Held> parts = [];
            for (var i = 0; i < shape.Parts.Count; i++) parts.Add(Opened(PartOf(value, i, shape.Parts[i].Type)));
            return new Parts(parts, type);
        }
        var cases = CasesOf(type);
        if (cases.Count == 0) return Refuse($"a {NameOf(type)} can not go there");
        var number = Plain(Host.Int(0));
        List<Held?> of = [];
        for (var i = 0; i < cases.Count; i++)
        {
            var isThere = IsCaseOf(value, i);
            if (i > 0) number = Select(isThere, Plain(Host.Int(i)), number);
            // An object does not go to the GPU. That there is none can be known there
            var isNone = cases[i] == Types.None || !HasZero(cases[i]) && KnownBool(isThere) == false;
            of.Add(isNone ? null : Opened(CaseOf(value, i, cases[i])));
        }
        return new OneOf(number, of, type);
    }

    Held? OpenedOrNull(Held? value)
    {
        if (value is not { } there) return null;
        return Opened(there);
    }

    // ---- Numbers of the stage

    Expression Number(Held value) => value switch
    {
        Later x => x.Of,
        Once x => Word(x),
        Row x => Column(x),
        Stored x => InMemory(x),
        _ => Lost(),
    };

    Expression WordAt(Expression at) => new LoadItem(new LoadLocal(0, Found.Floats), at, Types.Float);
    Expression SlotOf(Stage of, int slot) => of.IsForItems() ? WordAt(new IntLiteral(slot)) : new LoadPart(new LoadLocal(0, Found.Floats), slot, Types.Float);

    // What a word means for a type.
    Expression FromFloat(Expression word, TypeId type) => type == Types.Float ? word
        : type == Types.Bool ? new Compare(Relation.Unequal, NumberKind.Float, word, new FloatLiteral(0))
        : new CallExternal(Found.BitsOf, [word], Types.Int);

    Expression Word(Once value)
    {
        var node = Guarded(value);
        if (Host.IsLiteral(node)) return Host.Nodes[node];
        var type = Host.TypeOf(node);
        if (!IsNumber(type))
        {
            _ = Refuse($"a {NameOf(type)} can not go there");
            return new IntLiteral(0);
        }
        var kind = type == Types.Float || type == Types.Bool ? type : Types.Int;
        if (slots.GetOrNull(node) is { } known) return new LoadLocal(known, kind);
        var local = NewLocal(kind, true);
        stage.Slots.Add(node);
        slots[node] = local;
        return new LoadLocal(local, kind);
    }

    Expression Column(Row row)
    {
        if (!IsNumber(row.Type)) return LostIn(row.Type);
        var list = stage.Sent[row.List];
        var node = row.When == HostCode.None ? row.Path : Host.Conditional(row.When, row.Path, Zero(row.Type));
        var column = list.Columns.IndexOrNull(known => known == node) ?? list.Columns.Count;
        if (column == list.Columns.Count) list.Columns.Add(node);
        return FromFloat(WordAt(Behind(row.At, column)), row.Type);
    }

    Expression LostIn(TypeId type)
    {
        _ = Refuse($"a {NameOf(type)} in a list can not go there");
        return new IntLiteral(0);
    }

    static Expression Behind(Expression at, int words) => words == 0 ? at : Calculate(ArithmeticOperator.Add, at, new IntLiteral(words));

    // The word in which a part of an item lies in memory.
    Expression WordOf(Stored value) => WordAt(Behind(value.At, value.Place / 4));
    Expression WholeOf(Stored value) => FromFloat(WordOf(value), Types.Int);

    // A number out of an item as it lies in memory. What stands beside a bool or a byte may belong to no part, and then nobody has set it. Nobody has
    // set the T of a T? that is missing either, but a function does not use that one.
    Expression InMemory(Stored value)
    {
        if (!IsNumber(value.Type)) return LostIn(value.Type);
        if (value.Type != Types.Bool && value.Type != Types.Byte) return FromFloat(WordOf(value), value.Type);
        var whole = WholeOf(value);
        var bits = value.Place % 4 * 8;
        var one = Calculate(ArithmeticOperator.And, bits == 0 ? whole : Calculate(ArithmeticOperator.ShiftRightUnsigned, whole, new IntLiteral(bits)), new IntLiteral(255));
        return value.Type == Types.Byte ? one : new Compare(Relation.Unequal, NumberKind.Int, one, new IntLiteral(0));
    }

    int NewLocal(TypeId type, bool isOnce, int? places = null)
    {
        stage.Locals.Add(new StageLocal(type, isOnce, places));
        return stage.Locals.Count - 1;
    }

    void Write(StatementForm form) => code.Add(new Statement(new Span(0, 0), form));

    // The number in a local, unless it stands somewhere where it stays as it is.
    Expression KeptNumber(Expression number)
    {
        if (number is IntLiteral or FloatLiteral or BoolLiteral or EnumLiteral) return number;
        if (number is LoadLocal x && stage.Locals[x.Local].IsOnce) return number;
        var type = Types.Of(number);
        var local = NewLocal(type, true);
        Write(new StoreLocal(local, number));
        return new LoadLocal(local, type);
    }

    // The same value, so that reading it twice does not calculate it twice.
    Held Keep(Held value)
    {
        switch (value)
        {
            case Later x: return new Later(KeptNumber(x.Of));
            case Parts x: return x with { Of = x.Of.Select(part => Keep(part)) };
            case OneOf x: return new OneOf(Keep(x.Case), x.Of.Select(one => KeepOrNull(one)), x.Type);
            case Row x: return IsNumber(x.Type) ? new Later(KeptNumber(Column(x))) : x with { At = KeptNumber(x.At) };
            case Stored x: return IsNumber(x.Type) ? new Later(KeptNumber(Number(x))) : x with { At = KeptNumber(x.At) };
            case Once or Own or Inner or Fun: return value;
        }
        return value;
    }

    Held? KeepOrNull(Held? value)
    {
        if (value is not { } there) return null;
        return Keep(there);
    }

    // Locals that can be set again and again, for all numbers of a type. With `places` each of them has so many, for the items of a list.
    Held NewPlace(TypeId type, int? places = null)
    {
        if (IsNumber(type)) return new Later(new LoadLocal(NewLocal(type, false, places), type));
        if (type == Types.None) return Plain(Host.Nothing());
        if (ShapeOf(type) is ValueShape shape) return new Parts(shape.Parts.Select(part => NewPlace(part.Type, places)), type);
        var cases = CasesOf(type);
        if (cases.Count == 0) return Refuse($"a {NameOf(type)} can not change there");
        return new OneOf(NewPlace(Types.Int, places), cases.Select(one => NewPlaceOrNull(one, places)), type);
    }

    Held? NewPlaceOrNull(TypeId type, int? places)
    {
        if (type == Types.None) return null;
        return NewPlace(type, places);
    }

    // A place for what several ways give: known where all of them know the same.
    Held Merged(List<Held> ways)
    {
        var first = ways[0];
        if (ways.All(way => IsSame(way, first))) return first;
        var type = TypeOf(first);
        if (IsNumber(type) || type == Types.None) return NewPlace(type);
        var open = ways.Select(way => Opened(way));
        List<Held> parts = [];
        switch (open[0])
        {
            case Parts x:
                for (var i = 0; i < x.Of.Count; i++) parts.Add(Merged(open.Select(way => PartOf(way, i, TypeOf(x.Of[i])))));
                return new Parts(parts, type);
            case OneOf x:
                List<Held?> of = [];
                for (var i = 0; i < x.Of.Count; i++)
                {
                    if (x.Of[i] is { } one) of.Add(Merged(open.Select(way => CaseOf(way, i, TypeOf(one)))));
                    else of.Add(null);
                }
                return new OneOf(Merged(open.Select(way => NumberOfCase(way))), of, type);
            default: return Refuse("the ways do not give the same kind of value");
        }
    }

    Held NumberOfCase(Held value) => value is OneOf x ? x.Case : Refuse("this value has no cases");

    // Sets a place.
    void Put(Held place, Held value)
    {
        switch (place)
        {
            case Later x:
                PutNumber(x.Of, Number(value));
                break;
            case Parts or OneOf:
                // All numbers are read before the first is set
                PutEach(place, Keep(Opened(value)));
                break;
            default: break;
        }
    }

    void PutNumber(Expression place, Expression number)
    {
        if (place is LoadLocal local) Write(new StoreLocal(local.Local, number));
        if (place is LoadItem item) Write(new StoreItem(item.List, item.At, number));
    }

    void PutEach(Held place, Held value)
    {
        switch (place)
        {
            case Later x:
                PutNumber(x.Of, Number(value));
                break;
            case Parts x:
                if (value is not Parts parts) break;
                for (var i = 0; i < x.Of.Count; i++) PutEach(x.Of[i], parts.Of[i]);
                break;
            case OneOf x:
                if (value is not OneOf one) break;
                PutEach(x.Case, one.Case);
                for (var i = 0; i < x.Of.Count; i++)
                    if (x.Of[i] is { } to && one.Of[i] is { } from && !IsNever(one, i)) PutEach(to, from);
                break;
            default: break;
        }
    }

    // One of two values that are both there.
    Held Select(Held condition, Held then, Held otherwise)
    {
        if (KnownBool(condition) is { } known) return known ? then : otherwise;
        if (IsSame(then, otherwise)) return then;
        if (condition is Once c && then is Once a && otherwise is Once b) return new Once(Host.Conditional(c.Node, Guarded(a), Guarded(b)), c.When);
        var type = TypeOf(then);
        if (type == Types.None) return then;
        if (IsNumber(type)) return new Later(new Conditional(Number(condition), Number(then), Number(otherwise)));
        var kept = Keep(condition);
        var one = Opened(then);
        var other = Opened(otherwise);
        if (one is Parts x && other is Parts y)
        {
            List<Held> parts = [];
            for (var i = 0; i < x.Of.Count; i++) parts.Add(Select(kept, x.Of[i], y.Of[i]));
            return new Parts(parts, type);
        }
        if (one is OneOf m && other is OneOf n)
        {
            List<Held?> of = [];
            for (var i = 0; i < m.Of.Count; i++)
            {
                // What a case holds is read only where the value is that case, so a side that is known to be another one has nothing to choose
                if (m.Of[i] is { } p && n.Of[i] is { } q) of.Add(IsNever(m, i) ? q : IsNever(n, i) ? p : Select(kept, p, q));
                else of.Add(null);
            }
            return new OneOf(Select(kept, m.Case, n.Case), of, type);
        }
        return Refuse("the two sides do not give the same kind of value");
    }

    bool IsNever(OneOf value, int number) => KnownBool(IsCaseOf(value, number)) == false;

    // ---- Two ways

    Fork BeginFork(Held condition)
    {
        var fork = new Fork { Condition = condition, Outer = code, WasMaybe = isMaybe, WasGuard = guard };
        if (condition is Once x) guard = Host.Both(guard, Guarded(x));
        else isMaybe = true;
        code = fork.Then;
        return fork;
    }

    void Otherwise(Fork fork)
    {
        fork.ReachesThen = isReachable;
        isReachable = true;
        isMaybe = fork.WasMaybe;
        guard = fork.WasGuard;
        if (fork.Condition is Once x) guard = Host.Both(guard, Host.Not(Guarded(x)));
        else isMaybe = true;
        code = fork.Else;
    }

    void EndFork(Fork fork)
    {
        isReachable = isReachable || fork.ReachesThen;
        isMaybe = fork.WasMaybe;
        guard = fork.WasGuard;
        code = fork.Outer;
    }

    void WriteFork(Fork fork)
    {
        if (fork.Then.Count > 0 || fork.Else.Count > 0) Write(new If(Number(fork.Condition), fork.Then, fork.Else));
    }

    // ---- Statements

    void Run(List<Statement> statements)
    {
        var frame = Now();
        foreach (var statement in statements)
        {
            if (!isReachable || Wrong != null) return;
            frame.At = statement.At;
            One(statement.Form);
        }
    }

    void One(StatementForm form)
    {
        var frame = Now();
        switch (form)
        {
            case StoreLocal x: Store(frame, x.Local, frame.Facts.Changed.Contains(x.Local) ? Owned(Eval(x.Value)) : Eval(x.Value)); break;
            case If x:
                var condition = Eval(x.Condition);
                if (KnownBool(condition) is { } known)
                {
                    Run(known ? x.Then : x.Else);
                    break;
                }
                var fork = BeginFork(condition);
                Run(x.Then);
                Otherwise(fork);
                Run(x.Else);
                EndFork(fork);
                WriteFork(fork);
                if (Facts.IsLeaving(x.Then) || Facts.IsLeaving(x.Else)) isMaybe = true;
                break;
            case Switch x: RunArms(x, OnNumber(Eval(x.On)), 0); break;
            case Loop x: RunLoop(frame, x); break;
            case Break x:
                left.Add(frame.Loops[x.Loop]);
                Write(new Break(frame.Loops[x.Loop]));
                isReachable = false;
                break;
            case Continue x:
                Write(new Continue(frame.Loops[x.Loop]));
                isReachable = false;
                break;
            case Return x: Leave(frame, frame.Function.Result == Types.None ? Plain(Host.Nothing()) : Eval(x.Value)); break;
            // C# would stop the program here
            case Stop: Leave(frame, Plain(Zero(frame.Function.Result))); break;
            case Evaluate x:
                if (Types.Of(x.Value) == Types.None && !(x.Value is NewValue)) _ = Refuse("this gives nothing, so it is there to change something");
                else _ = Eval(x.Value);
                break;
            case StoreItem x:
                var into = Eval(x.List);
                var at = Eval(x.At);
                if (into is Own own) Put(OwnItem(own, at), Eval(x.Value));
                else _ = Refuse("this changes a list");
                break;
            case StoreField: _ = Refuse("this changes a field"); break;
            case StoreStatic: _ = Refuse("this changes a static field"); break;
            default: _ = Refuse($"this changes how many items a list has. {WithRoom}"); break;
        }
    }

    void Store(Frame frame, int local, Held value)
    {
        if (frame.Facts.Stores[local] == 1 && local >= frame.Function.ParameterCount)
        {
            frame.Values[local] = Keep(value);
            return;
        }
        var place = frame.Values[local] ?? NewPlace(frame.Function.Locals[local].Type);
        frame.Values[local] = place;
        Put(place, value);
    }

    void Leave(Frame frame, Held value)
    {
        isReachable = false;
        List<Statement> later = [];
        Write(new If(new BoolLiteral(true), later, []));
        Write(new Break(frame.Exit));
        frame.Returns.Add(new Returned(later, value));
    }

    Held OnNumber(Held on)
    {
        if (on is Later x) return new Later(KeptNumber(x.Of));
        return on is Row or Stored && IsNumber(TypeOf(on)) ? Keep(on) : on;
    }

    Held IsArm(Held on, int number)
    {
        var type = TypeOf(on);
        if (ShapeOf(type) is MaybeShape or UnionShape) return IsCaseOf(on, number);
        var wanted = Plain(Host.Int(number));
        if (on is Once x) return Compared(Relation.Equal, NumberKind.Int, type == Types.Int ? on : new Once(Host.Number(x.Node), x.When), wanted);
        return Compared(Relation.Equal, NumberKind.Int, on, wanted);
    }

    void RunArms(Switch form, Held on, int arm)
    {
        if (arm == form.Arms.Count)
        {
            if (form.Else is { } rest) Run(rest);
            return;
        }
        if (arm == form.Arms.Count - 1 && form.Else == null)
        {
            Run(form.Arms[arm].Body);
            return;
        }
        var numbers = form.Arms[arm].Numbers;
        var condition = IsArm(on, numbers[0]);
        for (var i = 1; i < numbers.Count; i++) condition = Either(condition, IsArm(on, numbers[i]));
        if (KnownBool(condition) is { } known)
        {
            if (known) Run(form.Arms[arm].Body);
            else RunArms(form, on, arm + 1);
            return;
        }
        var fork = BeginFork(condition);
        Run(form.Arms[arm].Body);
        Otherwise(fork);
        RunArms(form, on, arm + 1);
        EndFork(fork);
        WriteFork(fork);
        isMaybe = true;
    }

    Held Either(Held one, Held other)
    {
        if (one is Once a && other is Once b) return Plain(Host.Or(Guarded(a), Guarded(b)));
        if (KnownBool(one) is { } known) return known ? one : other;
        return new Later(new Or(Number(one), Number(other)));
    }

    void RunLoop(Frame frame, Loop form)
    {
        loops++;
        var loop = loops;
        frame.Loops[form.Number] = loop;
        var (outer, wasMaybe) = (code, isMaybe);
        List<Statement> body = [];
        List<Statement> step = [];
        isMaybe = true;
        code = body;
        Run(form.Body);
        isReachable = true;
        code = step;
        Run(form.Step);
        code = outer;
        Write(new Loop(loop, body, step));
        isMaybe = wasMaybe || Facts.IsLeaving(form.Body);
        isReachable = left.Contains(loop);
    }

    // ---- Functions

    // Whether it, or what it calls, sets something that others can see.
    bool IsChanging(int number)
    {
        if (changing.GetOrNull(number) is { } known) return known;
        changing[number] = false;
        var facts = FactsOf(number);
        var does = facts.IsChanging || facts.Externals.Any(external => !Program.Externals[external].IsRuntime && !Found.Asking.Contains(external)) || facts.Calls.Any(call => IsChanging(call));
        changing[number] = does;
        return does;
    }

    bool CanStop(int number)
    {
        if (stopping.GetOrNull(number) is { } known) return known;
        stopping[number] = true;
        var facts = FactsOf(number);
        var can = facts.CanStop || facts.Calls.Any(call => CanStop(call));
        stopping[number] = can;
        return can;
    }

    // Whether it, or what it calls, reads what only the GPU has.
    bool IsStaying(int number)
    {
        if (staying.GetOrNull(number) is { } known) return known;
        staying[number] = false;
        var does = number == Found.Sample || IsGrowth(number) || Found.Items.Contains(number) || Found.Counts.Contains(number) || FactsOf(number).Calls.Any(call => IsStaying(call));
        staying[number] = does;
        return does;
    }

    Held CallOf(int number, List<Held> arguments, TypeId type)
    {
        if (number == Found.Sample) return Sample(arguments, type);
        if (IsGrowth(number)) return Growth(number, arguments[0]);
        if (Found.Items.Contains(number)) return ItemOnGpu(arguments[0], arguments[1], type);
        if (Found.Counts.Contains(number)) return CountOnGpu(arguments[0], Program.Functions[number]);
        if (Found.Repeats.Contains(number))
        {
            if (CountOf(arguments[1]) is { } count) return Repeated(arguments[0], count, type);
            if (!arguments.All(argument => argument is Once)) return Refuse(Unsized);
        }
        if (IsChanging(number)) return Refuse($"{Program.Functions[number].Name} changes something");
        if (arguments.All(argument => argument is Once) && !IsStaying(number))
        {
            var stops = CanStop(number);
            if (!stops || !isMaybe) return Let(Host.Call(number, NodesOf(arguments), type), Host.Both(WhenOf(arguments), stops ? guard : HostCode.None));
        }
        return Inlined(number, arguments);
    }

    List<int> NodesOf(List<Held> values)
    {
        List<int> nodes = [];
        foreach (var value in values)
            if (value is Once x) nodes.Add(x.Node);
        return nodes;
    }

    int WhenOf(List<Held> values)
    {
        var only = HostCode.None;
        foreach (var value in values)
            if (value is Once x) only = Host.Both(only, x.When);
        return only;
    }

    // Writes the body of the function where it is called.
    Held Inlined(int number, List<Held> arguments)
    {
        var facts = FactsOf(number);
        var function = facts.Now;
        if (frames.Any(open => open.Number == number)) return Refuse($"{function.Name} calls itself");
        loops++;
        var frame = new Frame { Number = number, Function = function, Facts = facts, Values = Lists.Repeat<Held?>(null, function.Locals.Count), Exit = loops };
        for (var i = 0; i < arguments.Count; i++)
        {
            if (facts.Stores[i] == 0)
            {
                frame.Values[i] = Keep(arguments[i]);
                continue;
            }
            var place = NewPlace(function.Locals[i].Type);
            Put(place, arguments[i]);
            frame.Values[i] = place;
        }
        frames.Add(frame);
        var wasMaybe = isMaybe;
        var start = code.Count;
        Run(function.Body);
        isMaybe = wasMaybe;
        isReachable = true;
        frames.RemoveAt(frames.Count - 1);
        if (Wrong != null) return Plain(Host.Nothing());
        if (frame.Returns.Count == 0) return Refuse($"{function.Name} never gives a value");
        // Mostly there is one way out, at the end: then there is nothing to leave
        if (frame.Returns.Count == 1 && code[code.Count - 1].Form is Break last && last.Loop == frame.Exit)
        {
            code.RemoveAt(code.Count - 1);
            code.RemoveAt(code.Count - 1);
            return frame.Returns[0].Value;
        }
        var outer = code;
        var body = code.Skip(start);
        while (outer.Count > start) outer.RemoveAt(outer.Count - 1);
        var result = Merged(frame.Returns.Select(one => one.Value));
        foreach (var one in frame.Returns)
        {
            code = one.Code;
            Put(result, one.Value);
        }
        code = outer;
        Write(new Loop(frame.Exit, body, []));
        return result;
    }

    bool IsGrowth(int number) => number >= 0 && (number == Found.Ddx || number == Found.Ddy);

    // The GPU takes the difference to the pixel next to this one. It is calculated here, where every pixel of the triangle comes by.
    Held Growth(int number, Held of)
    {
        if (stage.Kind != StageKind.Pixels) return Refuse("only a pixel has a pixel next to it");
        return new Later(KeptNumber(new Call(number, [Number(of)], Types.Float)));
    }

    Held Sample(List<Held> arguments, TypeId type)
    {
        if (arguments[0] is not Once texture) return Refuse("which texture this reads has to be known before the draw");
        var node = Guarded(texture);
        if (textures.GetOrNull(node) == null)
        {
            textures[node] = stage.Textures.Count;
            stage.Textures.Add(node);
        }
        var local = NewLocal(Found.Four, true);
        var at = Opened(arguments[1]);
        Write(new StoreLocal(local, new Call(Found.Sample, [new IntLiteral(textures[node]), Number(PartOf(at, 0, Types.Float)), Number(PartOf(at, 1, Types.Float))], Found.Four)));
        List<Held> parts = [];
        for (var i = 0; i < 4; i++) parts.Add(new Later(new LoadPart(new LoadLocal(local, Found.Four), i, Types.Float)));
        return new Parts(parts, type);
    }

    // ---- Lists that the GPU calculated

    int BufferOf(Held list)
    {
        if (list is not Once known || known.When != HostCode.None || ShapeOf(TypeOf(list)) is not ValueShape shape)
        {
            _ = Refuse("which list this reads has to be known before the draw");
            return 0;
        }
        var node = Host.Part(known.Node, 0, shape.Parts[0].Type);
        if (buffers.GetOrNull(node) == null)
        {
            buffers[node] = stage.Lists.Count;
            stage.Lists.Add(node);
        }
        return buffers[node];
    }

    static Expression Calculate(ArithmeticOperator operation, Expression a, Expression b) => new Arithmetic(operation, NumberKind.Int, a, b);

    // The place, or the nearest one that is in the list.
    Expression Inside(Held at, Expression last) =>
        new CallExternal(Found.Most, [new CallExternal(Found.Least, [Number(at), last], Types.Int), new IntLiteral(0)], Types.Int);

    // Reads only what is in the list, whatever the place is.
    Held ItemOnGpu(Held list, Held at, TypeId type)
    {
        var buffer = BufferOf(list);
        if (Wrong != null) return Plain(Host.Nothing());
        var place = Inside(at, Calculate(ArithmeticOperator.Subtract, Number(PartOf(list, 1, Types.Int)), new IntLiteral(1)));
        var start = KeptNumber(Calculate(ArithmeticOperator.Multiply, place, StrideOf(list, type)));
        return ShapeOf(type) is ListShape ? new Inner(buffer, start, PartOf(list, 4, Types.Int), type) : NumbersAt(type, buffer, start, 0);
    }

    // How many numbers an item has. The type of a list does not say how many items it has, so the list of the GPU around it says so.
    Expression StrideOf(Held list, TypeId item) =>
        ShapeOf(item) is ListShape inner ? Calculate(ArithmeticOperator.Multiply, Number(PartOf(list, 4, Types.Int)), new IntLiteral(SizeOf(inner.Item))) : new IntLiteral(SizeOf(item));

    // The number stands behind the last item that has room. It has counted on when there was no room left.
    Held CountOnGpu(Held list, Function count)
    {
        var buffer = BufferOf(list);
        if (Wrong != null || ShapeOf(count.Locals[0].Type) is not ValueShape shape || ShapeOf(shape.Parts[3].Type) is not ListShape items) return Plain(Host.Nothing());
        var most = PartOf(list, 1, Types.Int);
        var there = new Later(new CallExternal(Found.Least, [new Call(Found.ReadNumber, [new IntLiteral(buffer), Calculate(ArithmeticOperator.Multiply, Number(most), StrideOf(list, items.Item))], Types.Int), Number(most)], Types.Int));
        return Select(PartOf(list, 2, Types.Bool), there, most);
    }

    // How many numbers an item has.
    public int SizeOf(TypeId type)
    {
        if (IsNumber(type)) return 1;
        if (type == Types.None) return 0;
        if (ShapeOf(type) is ValueShape shape)
        {
            var all = 0;
            foreach (var part in shape.Parts) all += SizeOf(part.Type);
            return all;
        }
        var cases = CasesOf(type);
        if (cases.Count == 0) _ = Refuse($"a {NameOf(type)} can not be in a list of the GPU");
        var size = 1;
        foreach (var one in cases) size += SizeOf(one);
        return size;
    }

    Held NumbersAt(TypeId type, int buffer, Expression start, int from)
    {
        if (type == Types.None) return Plain(Host.Nothing());
        if (IsNumber(type))
        {
            var number = new Call(Found.ReadNumber, [new IntLiteral(buffer), from == 0 ? start : Calculate(ArithmeticOperator.Add, start, new IntLiteral(from))], Types.Int);
            return new Later(type == Types.Float ? new CallExternal(Found.FloatOf, [number], Types.Float) : type == Types.Bool ? new Compare(Relation.Unequal, NumberKind.Int, number, new IntLiteral(0)) : number);
        }
        List<Held> parts = [];
        if (ShapeOf(type) is ValueShape shape)
        {
            foreach (var part in shape.Parts)
            {
                parts.Add(NumbersAt(part.Type, buffer, start, from));
                from += SizeOf(part.Type);
            }
            return new Parts(parts, type);
        }
        var which = NumbersAt(Types.Int, buffer, start, from);
        from++;
        List<Held?> of = [];
        foreach (var one in CasesOf(type))
        {
            if (one == Types.None) of.Add(null);
            else of.Add(NumbersAt(one, buffer, start, from));
            from += SizeOf(one);
        }
        return new OneOf(which, of, type);
    }

    // The same numbers in the same order, to be put into the list.
    void AddNumbers(Held value, List<Expression> all)
    {
        switch (value)
        {
            case Own x:
                for (var i = 0; i < x.Count; i++) AddNumbers(ItemAt(x.Item, new IntLiteral(i)), all);
                return;
            case Parts x:
                foreach (var part in x.Of) AddNumbers(part, all);
                return;
            case OneOf x:
                AddNumbers(x.Case, all);
                foreach (var one in x.Of)
                    if (one is { } there) AddNumbers(there, all);
                return;
            default: break;
        }
        var type = TypeOf(value);
        if (type == Types.None) return;
        var number = Number(value);
        all.Add(KeptNumber(type == Types.Float ? new CallExternal(Found.BitsOf, [number], Types.Int) : type == Types.Bool ? new Conditional(number, new IntLiteral(1), new IntLiteral(0)) : number));
    }

    // ---- Expressions, in the order in which they run

    List<Held> Every(List<Expression> all)
    {
        List<Held> values = [];
        foreach (var one in all) values.Add(Eval(one));
        return values;
    }

    Held Eval(Expression code)
    {
        if (Wrong != null) return Plain(Host.Nothing());
        switch (code)
        {
            case IntLiteral x: return Plain(Host.Int(x.Value));
            case FloatLiteral x: return Plain(Host.Float(x.Value));
            case BoolLiteral x: return Plain(Host.Bool(x.Value));
            case EnumLiteral x: return Plain(Host.Name(x));
            case StringLiteral x: return Plain(Host.Text(x.Value));
            case LongLiteral or DoubleLiteral: return Refuse("a GPU has no long and no double");
            case LoadLocal x: return Now().Values[x.Local] ?? Refuse("a local is read that is not set");
            case LoadStatic x: return Plain(Unnumbered.PlaceOrNull(x) is { } which ? Turned(which) : Host.Static(x));
            case LoadField x: return FieldOf(Eval(x.Object), x);
            case LoadPart x: return PartOf(Eval(x.Value), x.Part, x.Type);
            case LoadItem x:
                var list = Eval(x.List);
                return ItemOf(list, Eval(x.At), x.Type);
            case LoadCount x:
                return Eval(x.List) switch
                {
                    Once counted => new Once(Host.Count(counted.Node), counted.When),
                    Own counted => Plain(Host.Int(counted.Count)),
                    Inner counted => counted.Count,
                    _ => Refuse("a list inside of a list can not go there"),
                };
            case LoadCase x: return CaseOf(Eval(x.Union), x.Case, x.Type);
            case IsCase x: return IsCaseOf(Eval(x.Union), x.Case);
            case EnumNumber x:
                var name = Eval(x.Of);
                return name is Once known ? new Once(Host.Number(known.Node), known.When) : new Later(new EnumNumber(Number(name)));
            case Arithmetic x:
                var left = Eval(x.Left);
                return Calculated(x.Operator, x.Number, left, Eval(x.Right));
            case Negate x:
                var positive = Eval(x.Of);
                return positive is Once of ? new Once(Host.Negate(x.Number, of.Node), of.When) : new Later(new Negate(x.Number, Number(positive)));
            case Convert x: return Converted(x, Eval(x.Of));
            case Compare x:
                var one = Eval(x.Left);
                return Compared(x.Relation, x.Number, one, Eval(x.Right));
            case Equal x:
                var first = Eval(x.Left);
                var second = Eval(x.Right);
                if (first is Once a && second is Once b) return new Once(Host.Equal(a.Node, b.Node), Host.Both(a.When, b.When));
                return new Later(new Equal(Number(first), Number(second)));
            case Not x: return Negated(Eval(x.Of));
            case And x: return Short(Eval(x.Left), x.Right, true);
            case Or x: return Short(Eval(x.Left), x.Right, false);
            case Conditional x: return Chosen(x);
            case NewValue x:
                var parts = Every(x.Parts);
                return parts.All(part => IsPlain(part)) ? Plain(Host.Value(NodesOf(parts), x.Type)) : new Parts(parts, x.Type);
            case NewCase x: return Cased(x, Eval(x.Of));
            case NewList x:
                var items = Every(x.Items);
                return items.All(item => IsPlain(item)) ? Plain(Host.List(NodesOf(items), x.Type)) : Listing(items, x.Type);
            case NewFunc x: return new Fun(x.Function, Every(x.Keeps));
            case CallFunc x:
                if (Eval(x.Func) is not Fun fun) return Refuse("this function is not known");
                return CallOf(fun.Function, [.. fun.Keeps, .. Every(x.Arguments)], x.Type);
            case Call x: return CallOf(x.Function, Every(x.Arguments), x.Type);
            case CallExternal x: return CallNative(x, Every(x.Arguments));
            case Sequence x:
                foreach (var statement in x.First) One(statement.Form);
                return Eval(x.Then);
            case NewObject: return Refuse("this makes an object");
            case CallInterface: return Refuse("this calls through an interface");
            case NewFilled: return Refuse("this makes a list");
            case NewString: return Refuse("this makes a string");
            case AsInterface: return Refuse("this needs an interface");
        }
        return Refuse("this is not known");
    }

    bool IsPlain(Held value) => value is Once x && x.When == HostCode.None;

    // A number that stands in the source of the game goes over with the words. So another number there changes no shader.
    int Turned(int which)
    {
        var function = Now().Number;
        if (Host.WrittenOrNull(function, which) is { } known) return known;
        var local = NewHostLocal(Types.Float);
        Turnables.Add(new Turnable(function, which, local));
        return Host.Written(function, which, local);
    }

    Held FieldOf(Held of, LoadField x)
    {
        switch (of)
        {
            case Once o: return new Once(Host.Field(o.Node, x.Field, Read(x.Type)), o.When);
            case Row o: return o with { Path = Host.Field(o.Path, x.Field, x.Type), Type = x.Type };
            default: return Refuse("this reads a field of an object that is not known");
        }
    }

    Held ItemOf(Held list, Held at, TypeId type)
    {
        if (list is Own own) return OwnItem(own, at);
        if (list is Inner inner)
        {
            var nearest = Inside(at, Calculate(ArithmeticOperator.Subtract, Number(inner.Count), new IntLiteral(1)));
            return NumbersAt(type, inner.Buffer, KeptNumber(Calculate(ArithmeticOperator.Add, inner.Start, Calculate(ArithmeticOperator.Multiply, nearest, new IntLiteral(SizeOf(type))))), 0);
        }
        if (list is not Once from) return Refuse("a list inside of a list can not go there");
        if (at is Once x)
        {
            var inside = Host.And(Host.Compare(Relation.GreaterOrEqual, NumberKind.Int, x.Node, Host.Int(0)), Host.Compare(Relation.Less, NumberKind.Int, x.Node, Host.Count(from.Node)));
            return new Once(Host.Item(from.Node, x.Node, type), Host.Both(Host.Both(from.When, x.When), isMaybe ? inside : guard));
        }
        if (from.When != HostCode.None) return Refuse("this list is not always there");
        var number = ListOf(from.Node, type);
        var known = stage.Sent[number];
        var row = Inside(at, Calculate(ArithmeticOperator.Subtract, Number(Plain(Host.Count(known.List))), new IntLiteral(1)));
        var start = Number(Plain(Host.Local(known.Start, Types.Int)));
        if (known.Memory is { } words) return new Stored(Calculate(ArithmeticOperator.Add, start, Calculate(ArithmeticOperator.Multiply, row, new IntLiteral(words))), 0, type);
        // How many columns there are is known at the end
        var stride = strides.GetOrNull(number) ?? NewLocal(Types.Int, true);
        strides[number] = stride;
        return new Row(number, Calculate(ArithmeticOperator.Add, start, Calculate(ArithmeticOperator.Multiply, row, new LoadLocal(stride, Types.Int))), Host.Local(known.Item, type), HostCode.None, type);
    }

    int ListOf(int node, TypeId item)
    {
        if (lists.GetOrNull(node) is { } known) return known;
        var kept = Let(node, HostCode.None) is Once x ? x.Node : node;
        // The version of a list that the GPU calculates comes from its words (VersionOf in Gpu.cs). So there the same values have to be the same words,
        // and an item with bytes that nobody sets does not go as it lies.
        var memory = stage.IsForItems() && !Memory.IsFull(item, of => ShapeOf(of)) ? null : Memory.WordsOf(item, of => ShapeOf(of));
        stage.Sent.Add(new Listed { List = kept, Start = NewHostLocal(Types.Int), Memory = memory, Item = memory == null ? NewHostLocal(item) : -1 });
        lists[node] = stage.Sent.Count - 1;
        return stage.Sent.Count - 1;
    }

    // ---- Lists that the function makes itself. One whose items are all known before the draw, and that nobody changes, is made by the CPU and sent like any
    // other. Otherwise the stage holds it, so how many items it has is a part of the shader.

    const string WithRoom = "Lists.Repeat(0, 30) makes a list of 30 at once, and its items can be set";
    const string Unsized = $"how many items this list has is not known when the shader is made. {WithRoom}";

    int? CountOf(Held count) => count is Once x && Host.KnownInt(x.Node) is { } known && known >= 0 ? known : null;

    // A list with room for so many items, which nobody has set yet.
    Held NewOwn(int count, TypeId type)
    {
        if (ShapeOf(type) is not ListShape shape) return Refuse("this is no list");
        if (count < 1) return Refuse($"this list has no room for an item. {WithRoom}");
        return new Own(NewPlace(shape.Item, count), count, type);
    }

    Held Listing(List<Held> items, TypeId type)
    {
        var made = NewOwn(items.Count, type);
        if (made is not Own own) return made;
        for (var i = 0; i < items.Count; i++) Put(OwnItem(own, Plain(Host.Int(i))), items[i]);
        return own;
    }

    Held Repeated(Held item, int count, TypeId type)
    {
        if (item is Once x && IsPlain(item)) return Plain(Host.Filled(x.Node, Host.Int(count), type));
        return Repeating(Keep(Opened(item)), count, type);
    }

    Held Repeating(Held item, int count, TypeId type)
    {
        var made = NewOwn(count, type);
        if (made is not Own own) return made;
        loops++;
        var loop = loops;
        var at = new LoadLocal(NewLocal(Types.Int, false), Types.Int);
        Write(new StoreLocal(at.Local, new IntLiteral(0)));
        var outer = code;
        code = [];
        Write(new If(new Compare(Relation.Equal, NumberKind.Int, at, new IntLiteral(count)), [new Statement(new Span(0, 0), new Break(loop))], []));
        Put(ItemAt(own.Item, at), item);
        var body = code;
        code = outer;
        Write(new Loop(loop, body, [new Statement(new Span(0, 0), new StoreLocal(at.Local, Calculate(ArithmeticOperator.Add, at, new IntLiteral(1))))]));
        return own;
    }

    // A list that the CPU would make, held by the stage.
    Held Owned(Held list)
    {
        if (list is not Once x) return list;
        var type = Host.TypeOf(x.Node);
        if (Host.KnownItems(x.Node) is { } items) return Listing(items.Select(item => Plain(item)), type);
        return Host.KnownRepeated(x.Node) is { } same ? Repeating(Plain(same.Item), same.Count, type) : Refuse(Unsized);
    }

    // One item, to be read or to be set. C# stops where there is none. Here it is the nearest one that there is.
    Held OwnItem(Own list, Held at) =>
        ItemAt(list.Item, KeptNumber(CountOf(at) is { } known && known < list.Count ? new IntLiteral(known) : Inside(at, new IntLiteral(list.Count - 1))));

    static Held ItemAt(Held item, Expression at) => item switch
    {
        Later x => x.Of is LoadLocal local ? new Later(new LoadItem(local, at, local.Type)) : item,
        Parts x => x with { Of = x.Of.Select(part => ItemAt(part, at)) },
        OneOf x => new OneOf(ItemAt(x.Case, at), x.Of.Select(one => ItemAtOrNull(one, at)), x.Type),
        _ => item,
    };

    static Held? ItemAtOrNull(Held? item, Expression at)
    {
        if (item is not { } there) return null;
        return ItemAt(there, at);
    }

    static bool IsLong(NumberKind number) => number == NumberKind.Long || number == NumberKind.Double;

    Held Calculated(ArithmeticOperator operation, NumberKind number, Held left, Held right)
    {
        if (IsLong(number)) return Refuse("a GPU has no long and no double");
        var isDividing = number == NumberKind.Int && (operation == ArithmeticOperator.Divide || operation == ArithmeticOperator.Remainder);
        if (left is Once a && right is Once b)
        {
            var only = Host.Both(a.When, b.When);
            if (isDividing && Host.KnownInt(b.Node) == null) only = Host.Both(only, isMaybe ? Host.Compare(Relation.Greater, NumberKind.Int, b.Node, Host.Int(0)) : guard);
            return new Once(Host.Arithmetic(operation, number, a.Node, b.Node), only);
        }
        return new Later(new Arithmetic(operation, number, Number(left), Number(right)));
    }

    Held Compared(Relation relation, NumberKind number, Held left, Held right)
    {
        if (IsLong(number)) return Refuse("a GPU has no long and no double");
        if (left is Once a && right is Once b) return new Once(Host.Compare(relation, number, a.Node, b.Node), Host.Both(a.When, b.When));
        var (one, other) = (Number(left), Number(right));
        // The two questions about a float that C# asks with the float itself (float.IsNaN, float.IsFinite): only what is no number differs from
        // itself, and only what is a number with an end is 0 away from itself. A compiler of a GPU may take both answers for known, so the stage
        // asks the bits of the float.
        if (number == NumberKind.Float && relation == Relation.Unequal && one is LoadLocal x && other is LoadLocal same && x.Local == same.Local)
            return new Later(new Compare(Relation.Greater, NumberKind.Int, Size(x), new IntLiteral(Endless)));
        if (number == NumberKind.Float && relation == Relation.Equal && other is FloatLiteral none && none.Value == 0
            && one is Arithmetic away && away.Operator == ArithmeticOperator.Subtract && away.Left is LoadLocal from && away.Right is LoadLocal taken && from.Local == taken.Local)
            return new Later(new Compare(Relation.Less, NumberKind.Int, Size(from), new IntLiteral(Endless)));
        return new Later(new Compare(relation, number, one, other));
    }

    // The bits of the float without an end. Without the bit of the sign, the bits of a number with an end are below them, and those of what is
    // no number are above them.
    const int Endless = 0x7f800000;

    Expression Size(Expression number) =>
        new Arithmetic(ArithmeticOperator.And, NumberKind.Int, new CallExternal(Found.BitsOf, [number], Types.Int), new IntLiteral(int.MaxValue));

    Held Converted(Convert form, Held of)
    {
        if (IsLong(form.From) || IsLong(form.To))
        {
            if (of is Once known) return new Once(Host.Convert(form.From, form.To, known.Node), known.When);
            return Refuse("a GPU has no long and no double");
        }
        if (of is Once x) return new Once(Host.Convert(form.From, form.To, x.Node), x.When);
        if (form.To == NumberKind.Byte) return Refuse("a GPU has no byte");
        return new Later(form with { Of = Number(of) });
    }

    Held Negated(Held of) => of is Once x ? new Once(Host.Not(x.Node), x.When) : new Later(new Not(Number(of)));

    // && and ||: the right side runs only only it is asked for.
    Held Short(Held left, Expression right, bool isAnd)
    {
        if (KnownBool(left) is { } known) return known == isAnd ? Eval(right) : left;
        var fork = BeginFork(isAnd ? left : Negated(left));
        var value = Eval(right);
        Otherwise(fork);
        EndFork(fork);
        if (fork.Then.Count == 0)
        {
            if (left is Once a && value is Once b) return new Once(isAnd ? Host.And(a.Node, Guarded(b)) : Host.Or(a.Node, Guarded(b)), a.When);
            return new Later(isAnd ? new And(Number(left), Number(value)) : new Or(Number(left), Number(value)));
        }
        var place = NewPlace(Types.Bool);
        Put(place, left);
        code = fork.Then;
        Put(place, value);
        code = fork.Outer;
        Write(new If(Number(isAnd ? place : Negated(place)), fork.Then, []));
        return place;
    }

    Held Chosen(Conditional form)
    {
        var condition = Eval(form.Condition);
        if (KnownBool(condition) is { } known) return Eval(known ? form.Then : form.Else);
        condition = Keep(condition);
        var fork = BeginFork(condition);
        var then = Eval(form.Then);
        Otherwise(fork);
        var otherwise = Eval(form.Else);
        EndFork(fork);
        if (Wrong != null) return then;
        if (fork.Then.Count == 0 && fork.Else.Count == 0) return Select(condition, then, otherwise);
        var place = Merged([then, otherwise]);
        code = fork.Then;
        Put(place, then);
        code = fork.Else;
        Put(place, otherwise);
        code = fork.Outer;
        WriteFork(fork);
        return place;
    }

    Held Cased(NewCase form, Held of)
    {
        if (of is Once x && x.When == HostCode.None) return Plain(Host.OfCase(form.Case, x.Node, form.Type));
        var cases = CasesOf(form.Type);
        List<Held?> all = [];
        for (var i = 0; i < cases.Count; i++)
        {
            if (cases[i] == Types.None) all.Add(null);
            else all.Add(Opened(i == form.Case ? of : Plain(Zero(cases[i]))));
        }
        return new OneOf(Plain(Host.Int(form.Case)), all, form.Type);
    }

    Held CallNative(CallExternal form, List<Held> arguments)
    {
        var external = Program.Externals[form.External];
        if (arguments.All(argument => argument is Once) && (external.IsRuntime || Found.Asking.Contains(form.External))) return Let(Host.External(form.External, NodesOf(arguments), form.Type), WhenOf(arguments));
        if (Found.Operations[form.External].Native == Native.None) return Refuse($"{external.Name} is not there");
        return new Later(form with { Arguments = arguments.Select(argument => Number(argument)) });
    }

    // ---- The whole of a draw

    void BeginStage(Stage next)
    {
        stage = next;
        code = [];
        slots = [];
        lists = [];
        textures = [];
        buffers = [];
        strides = [];
        frames = [];
        isMaybe = false;
        isReachable = true;
        guard = HostCode.None;
        _ = NewLocal(Found.Floats, true);
    }

    // Everything that is read before the body runs.
    void EndStage(Stage done)
    {
        List<Statement> first = [];
        foreach (var stride in strides.Pairs()) first.Add(new Statement(new Span(0, 0), new StoreLocal(stride.Value, new IntLiteral(done.Sent[stride.Key].Columns.Count))));
        for (var i = 0; i < done.Slots.Count; i++)
        {
            var local = slots[done.Slots[i]];
            first.Add(new Statement(new Span(0, 0), new StoreLocal(local, FromFloat(SlotOf(done, i), done.Locals[local].Type))));
        }
        done.Body = [.. first, .. code];
        stage = done;
    }

    // What the corner passes on: every number of the value in the order of its type, the floats through the mixing and the others as they are.
    void PassOn(Held value)
    {
        if (Wrong != null) return;
        switch (value)
        {
            case Parts x:
                foreach (var part in x.Of) PassOn(part);
                return;
            case OneOf x:
                PassOn(x.Case);
                var cases = CasesOf(x.Type);
                for (var i = 0; i < cases.Count; i++)
                    if (cases[i] != Types.None) PassOn(x.Of[i] ?? Opened(Plain(Zero(cases[i]))));
                return;
            default: break;
        }
        var type = TypeOf(value);
        if (type == Types.None) return;
        if (type == Types.Float) Corners.Mixed.Add(Number(value));
        else Corners.Whole.Add(type == Types.Bool ? new Conditional(Number(value), new IntLiteral(1), new IntLiteral(0)) : Number(value));
    }

    // What arrives at a pixel: the numbers of the type in the same order. A whole number gets its place when all floats are counted (Numbered).
    Held Arriving(TypeId type)
    {
        if (Wrong != null || type == Types.None) return Plain(Host.Nothing());
        if (type == Types.Float)
        {
            Pixels.Mixed.Add(new FloatLiteral(0));
            return new Later(new LoadLocal(Pixels.Mixed.Count, type));
        }
        if (IsNumber(type))
        {
            Pixels.Whole.Add(new IntLiteral(0));
            return new Later(new LoadLocal(-Pixels.Whole.Count, type));
        }
        if (ShapeOf(type) is ValueShape shape)
        {
            List<Held> parts = [];
            foreach (var part in shape.Parts) parts.Add(Arriving(part.Type));
            return new Parts(parts, type);
        }
        var cases = CasesOf(type);
        if (cases.Count == 0) return Refuse($"a {NameOf(type)} can not go from a corner to a pixel");
        var which = Arriving(Types.Int);
        List<Held?> of = [];
        foreach (var one in cases) of.Add(one == Types.None ? null : Arriving(one));
        return new OneOf(which, of, type);
    }

    // The whole numbers stand behind the floats.
    Held Numbered(Held value, int floats)
    {
        switch (value)
        {
            case Parts x: return x with { Of = x.Of.Select(part => Numbered(part, floats)) };
            case OneOf x: return new OneOf(Numbered(x.Case, floats), x.Of.Select(one => NumberedOrNull(one, floats)), x.Type);
            case Later x:
                if (x.Of is not LoadLocal local || local.Local >= 0) return value;
                var at = new LoadLocal(floats - local.Local, local.Type == Types.Bool ? Types.Int : local.Type);
                return new Later(local.Type == Types.Bool ? new Compare(Relation.Unequal, NumberKind.Int, at, new IntLiteral(0)) : at);
            default: return value;
        }
    }

    Held? NumberedOrNull(Held? value, int floats)
    {
        if (value is not { } there) return null;
        return Numbered(there, floats);
    }

    List<Expression> Numbers(Held value) => value is Parts x ? x.Of.Select(part => KeptNumber(Number(part))) : [];

    // A list of the GPU: one function, for every item. `count` and `most` are locals of the host; without `most` every item is there.
    public void CutItems(int drawing, Span at, Fun item, int count, int? most)
    {
        BeginStage(Items);
        frames.Add(new Frame { Number = drawing, Function = Program.Functions[drawing], Facts = FactsOf(item.Function), Values = [], Exit = -1, At = at });
        var number = NewLocal(Types.Int, true);
        Items.Count = Number(Plain(Host.Local(count, Types.Int)));
        if (most is { } room) Items.Most = Number(Plain(Host.Local(room, Types.Int)));
        var answer = Inlined(item.Function, [.. item.Keeps, new Later(new LoadLocal(number, Types.Int))]);
        var made = ShapeOf(TypeOf(answer)) is ListShape ? Owned(answer) : Opened(answer);
        if (made is Inner) _ = Refuse(Unsized);
        if (Wrong != null) return;
        if (made is Own own) Items.Each = own.Count;
        if (most != null)
        {
            if (made is not OneOf either || either.Of[1] is not { } there) return;
            if (KnownBool(IsCaseOf(made, 1)) != true) Items.IsDrawn = KeptNumber(Number(IsCaseOf(made, 1)));
            made = there;
        }
        AddNumbers(made, Items.Result);
        EndStage(Items);
    }

    // What runs for each corner. It gets the number of the vertex and the number of the one of many. `drawing` is the function that it is written in,
    // for the place of what is wrong.
    public void CutCorners(int drawing, Span at, Fun corner)
    {
        BeginStage(Corners);
        frames.Add(new Frame { Number = drawing, Function = Program.Functions[drawing], Facts = FactsOf(corner.Function), Values = [], Exit = -1, At = at });
        var vertex = new Later(new LoadLocal(NewLocal(Types.Int, true), Types.Int));
        var one = new Later(new LoadLocal(NewLocal(Types.Int, true), Types.Int));
        var made = Opened(Inlined(corner.Function, [.. corner.Keeps, vertex, one]));
        if (Wrong != null) return;
        if (made is not Parts both) return;
        Corners.Result = Numbers(both.Of[0]);
        PassOn(Keep(both.Of[1]));
        EndStage(Corners);
    }

    bool IsColor(TypeId type) => type == Found.Color || type == Found.Four;

    // Whether a pixel can write a value of the type: a color, or a record in which each part is a color or the depth.
    bool IsWritable(TypeId type)
    {
        if (IsColor(type)) return true;
        var name = NameOf(type);
        if (ShapeOf(type) is not ValueShape shape)
        {
            _ = Refuse($"a pixel answers a Color or a record of what it writes, and {name} is neither");
            return false;
        }
        var (colors, depths) = (0, 0);
        foreach (var part in shape.Parts)
        {
            if (IsColor(part.Type)) colors++;
            else if (part.Type == Types.Float) depths++;
            else _ = Refuse($"{part.Name} of {name} has the type {NameOf(part.Type)}, which is neither a color (Color or Vec4) nor a depth (float)");
            if (colors > 4) _ = Refuse($"{part.Name} of {name} is a color for a fifth target, and a pass has at most 4");
            if (depths > 1) _ = Refuse($"{part.Name} of {name} is a second depth, and a pixel has one");
        }
        return Wrong == null;
    }

    // What runs for each pixel. The type of its answer says what it writes: a Color or a Vec4 is the color for the next target, and a float is the
    // depth. null is a pixel that is not there.
    public void CutPixels(int drawing, Span at, Fun pixel)
    {
        BeginStage(Pixels);
        var function = Program.Functions[pixel.Function];
        frames.Add(new Frame { Number = drawing, Function = Program.Functions[drawing], Facts = FactsOf(pixel.Function), Values = [], Exit = -1, At = at });
        if (ShapeOf(function.Result) is not MaybeShape answer || !IsWritable(answer.Of)) return;
        var passed = Arriving(function.Locals[pixel.Keeps.Count].Type);
        if (Wrong != null) return;
        foreach (var each in Pixels.Mixed) _ = NewLocal(Types.Float, true);
        foreach (var each in Pixels.Whole) _ = NewLocal(Types.Int, true);
        var made = Opened(Inlined(pixel.Function, [.. pixel.Keeps, Numbered(passed, Pixels.Mixed.Count)]));
        if (Wrong != null) return;
        if (made is not OneOf either || either.Of[1] is not { } drawn) return;
        if (KnownBool(IsCaseOf(made, 1)) != true) Pixels.IsDrawn = KeptNumber(Number(IsCaseOf(made, 1)));
        if (IsColor(TypeOf(drawn))) Pixels.Result = Numbers(drawn);
        else if (drawn is Parts parts)
        {
            foreach (var part in parts.Of)
            {
                if (IsColor(TypeOf(part))) Pixels.Result = [.. Pixels.Result, .. Numbers(part)];
                else Pixels.Depth = KeptNumber(Number(part));
            }
        }
        EndStage(Pixels);
    }
}
