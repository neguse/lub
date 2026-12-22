using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The last step but one: from the pieces to a program without a T. It begins with what a game can reach, fills in the types with which each
// piece is used, and gives everything its number in the program. Nothing before it knows these numbers.
class Gatherer
{
    public required Declarations Declarations;
    public required Pieces Pieces;
    public required List<Error> Errors;
    public required TypeTable Table; // the types of the declarations and all that come from filling in
    public required Contents Contents;
    public List<TypeInfo> Types = [];
    public List<Function> Functions = [];
    public List<Home?> Homes = [];
    public List<DraftStatic> Statics = [];
    public List<Place> StaticPlaces = [];
    public List<StaticNumber?> StaticSources = [];
    public List<External> Externals = [];
    Dictionary<TypeId, TypeId> types = [];
    Dictionary<FunctionKey, int> functions = [];
    Dictionary<StaticNumber, int> statics = [];
    Dictionary<FunctionKey, int> externals = [];
    HashSet<TypeId> asked = [];
    // Types that can not be. What would go wrong in their methods follows from that, and is not said again.
    HashSet<TypeId> bad = [];
    Queue<Job> jobs = [];

    public static Gatherer Start(Declarations declarations, Pieces pieces, List<Error> errors)
    {
        var table = TypeTable.Over(declarations.Table);
        var gatherer = new Gatherer
        {
            Declarations = declarations,
            Pieces = pieces,
            Errors = errors,
            Table = table,
            Contents = new Contents { Declarations = declarations, Table = table },
        };
        foreach (var plain in Enum.GetValues<Plain>())
        {
            var type = new TypeId(gatherer.Types.Count);
            gatherer.types[type] = type;
            gatherer.Types.Add(new TypeInfo { Name = table.Whole(type), Shape = plain });
        }
        return gatherer;
    }

    // Writes out everything that is asked for until nothing new comes up.
    public void Run()
    {
        while (jobs.Count > 0)
            switch (jobs.Dequeue())
            {
                case PieceJob x: Specializer.Write(this, x); break;
                case AnswerJob x: Functions[x.Function] = new Answers { To = this }.Write(x); break;
            }
        MarkBoxes();
    }

    void Wrong(Place at, string text) => Errors.Add(new Error(at, text));

    // ---- Types

    // The number in the program of a type without a T. `at` is where it is written or comes out.
    public TypeId Number(TypeId type, Place at)
    {
        if (types.GetOrNull(type) is { } known) return known;
        AskType(type, at);
        var number = new TypeId(Types.Count);
        types[type] = number;
        // A type can lead back to itself, so it has its number before its shape.
        var name = Table.Whole(type);
        Types.Add(new TypeInfo { Name = name, Shape = Plain.None });
        if (bad.Contains(type)) return number;
        Types[number.Number] = new TypeInfo { Name = name, Shape = ShapeOf(type, at) };
        return number;
    }

    // Whether the types that are filled in are good for the declaration.
    public void AskType(TypeId type, Place at)
    {
        if (asked.Contains(type)) return;
        asked.Add(type);
        var kind = Contents.ContainerOf(type);
        if (kind == ContainerKind.Dictionary || kind == ContainerKind.HashSet)
            if (Contents.NoAnswer(Ability.Same, Contents.ArgumentsOf(type)[0]) is { } why)
                WrongType(type, at, why);
        if (Contents.CasesOf(type) is not { } cases) return;
        for (var i = 0; i < cases.Count; i++)
            if (DeclarationReader.NoCase(Declarations, Table, cases[i]) is { } none) WrongType(type, at, none);
            else if (cases.Take(i).Any(other => Table.Bare(other) == Table.Bare(cases[i]))) WrongType(type, at, $"{Table.Show(cases[i])} would be a case twice");
    }

    void WrongType(TypeId type, Place at, string why)
    {
        Wrong(at, $"no {Table.Show(type)}: {why}");
        bad.Add(type);
    }

    bool IsInBadType(MethodNumber number, List<TypeId> arguments)
    {
        var method = Declarations.Methods[number.Number];
        return bad.Count > 0 && arguments.Count > method.OwnVariables && bad.Contains(Table.MakeDeclared(method.In, arguments.Take(arguments.Count - method.OwnVariables)));
    }

    Shape ShapeOf(TypeId type, Place at)
    {
        switch (Table.Of(type))
        {
            case Plain x: return x;
            case Maybe x: return new MaybeShape(Number(x.Of, at));
            case Callable x: return FuncOf(x.Parameters, x.Result, at);
            case Tuple x:
                List<Part> parts = [];
                for (var i = 0; i < x.Types.Count; i++) parts.Add(new Part(x.Names[i] == "" ? $"Item{i + 1}" : x.Names[i], Number(x.Types[i], at), null));
                return new ValueShape(parts);
            case Declared x: return ShapeOfDeclared(type, x, at);
            case Variable or Missing: break;
        }
        throw new Exception($"{Table.Whole(type)} is no type of a program");
    }

    FuncShape FuncOf(List<TypeId> parameters, TypeId result, Place at) => new FuncShape(parameters.Select(parameter => Number(parameter, at)), Number(result, at));

    Shape ShapeOfDeclared(TypeId type, Declared declared, Place at)
    {
        if (Table.InList(type) is { } item) return new ListShape(Number(item, at));
        switch (Declarations.Members[declared.Type.Number].Content)
        {
            case EnumContent x: return new EnumShape(x.Names);
            case InterfaceContent x: return new InterfaceShape(x.Methods.Select(method => FuncOfMethod(Declarations.Methods[method.Number], declared.Arguments, at)));
            case UnionContent x: return new UnionShape(Table.FillAll(x.Cases, declared.Arguments).Select(one => new UnionCase(Number(one, at), false)));
            case ValueContent x: return new ValueShape(x.Parts.Select(part => PartOf(type, part, declared.Arguments, at)));
            case ClassContent x: return ClassOf(type, x, declared, at);
        }
        throw new Exception("a content that has no shape");
    }

    FuncShape FuncOfMethod(Method method, List<TypeId> arguments, Place at) =>
        FuncOf(method.Parameters.Select(parameter => Table.Fill(parameter.Type, arguments)), Table.Fill(method.Result, arguments), at);

    Part PartOf(TypeId type, ValuePart part, List<TypeId> arguments, Place at)
    {
        var of = Table.Fill(part.Type, arguments);
        var number = Number(of, at);
        if (part.Default is not { } value) return new Part(part.Name.Text, number, null);
        var code = Constants.Default(value, Table, of);
        var home = new Home(part.Name.At.File, part.Name.At.Start);
        var span = new Span(value.Syntax.At.Start - home.Start, value.Syntax.At.End - home.Start);
        var body = new Statement(span, new Return(Specializer.Renumber(this, code, value.Syntax.At)));
        var function = AddFunction(new Function { Name = $"default({Table.Whole(type)}.{part.Name.Text})", Locals = [], ParameterCount = 0, Result = number, Body = [body] }, home);
        return new Part(part.Name.Text, number, function);
    }

    ClassShape ClassOf(TypeId type, ClassContent content, Declared declared, Place at)
    {
        var fields = content.Fields.Select(field => new Field(field.Name.Text, Number(Table.Fill(field.Type, declared.Arguments), at), field.Initial == null));
        List<Implementation> implements = [];
        foreach (var one in Table.FillAll(content.Interfaces, declared.Arguments))
            if (Contents.MembersOf(one) is { } asks && asks.Content is InterfaceContent wanted)
                implements.Add(new Implementation(Number(one, at), wanted.Methods.Select(method => MethodOf(declared, Declarations.Methods[method.Number].Name.Text, at))));
        return new ClassShape(fields, MakerOf(type, declared, at), implements);
    }

    public int MethodOf(Declared declared, string name, Place at)
    {
        if (Declarations.Members[declared.Type.Number].ByName.GetOrNull(name) is { } member && member is MethodMember methods) return FunctionOf(methods.Methods[0], declared.Arguments, at, null);
        throw new Exception($"nobody has seen that {name} is missing");
    }

    // The bits of a union stand side by side, so a case that can hold the union itself has to stand elsewhere.
    void MarkBoxes()
    {
        List<List<int>> edges = [];
        foreach (var type in Types) edges.Add(HeldBy(type.Shape));
        var components = Components.Find(edges);
        for (var i = 0; i < Types.Count; i++)
            if (Types[i].Shape is UnionShape held)
            {
                var own = components[i];
                Types[i] = new TypeInfo { Name = Types[i].Name, Shape = new UnionShape(held.Cases.Select(one => one with { IsBoxed = components[one.Type.Number] == own })) };
            }
    }

    static List<int> HeldBy(Shape shape) => shape switch
    {
        ValueShape x => x.Parts.Select(part => part.Type.Number),
        MaybeShape x => [x.Of.Number],
        UnionShape x => x.Cases.Select(one => one.Type.Number),
        Plain or EnumShape or ClassShape or InterfaceShape or ListShape or FuncShape => [],
    };

    // ---- Functions

    public int AddFunction(Function function, Home? home)
    {
        Functions.Add(function);
        Homes.Add(home);
        return Functions.Count - 1;
    }

    static Function Empty() => new Function { Name = "", Locals = [], ParameterCount = 0, Result = new TypeId(0), Body = [] };

    // The number of a method with these types for its T's. `at` is where it is used, and `from` where the program asked for the piece that uses it:
    // what is wrong with a type inside of the library is wrong there.
    public int FunctionOf(MethodNumber number, List<TypeId> arguments, Place at, Place? from)
    {
        var key = new FunctionKey(new MethodSource(number), Table.Row(arguments));
        if (functions.GetOrNull(key) is { } known) return known;
        if (Pieces.Methods[number.Number] is not { } written) throw new Exception($"{Declarations.Methods[number.Number].Name.Text} has no body");
        if (IsInBadType(number, arguments)) return AddFunction(Empty(), null);
        return AddPiece(key, written, NameOf(number, arguments), arguments, arguments.Count == 0 ? null : from ?? at);
    }

    // Its lambdas stand behind it.
    int AddPiece(FunctionKey key, Written written, string name, List<TypeId> arguments, Place? from)
    {
        var first = Functions.Count;
        functions[key] = first;
        foreach (var function in written.Functions) _ = AddFunction(Empty(), written.Home);
        if (written.Errors.Count == 0) jobs.Enqueue(new PieceJob(written, first, name, arguments, from));
        return first;
    }

    public string NameOf(MethodNumber number, List<TypeId> arguments)
    {
        var method = Declarations.Methods[number.Number];
        var ofType = arguments.Count - method.OwnVariables;
        var type = $"{Declarations.Names.Types[method.In.Number].WholeName}{Table.InBrackets(arguments.Take(ofType), true)}";
        var name = $"{type}.{method.Name.Text}{Table.InBrackets(arguments.Skip(ofType), true)}";
        // Only what the parameters are tells operators, and methods for several kinds of numbers, apart.
        return IsAlone(number, method) ? name : $"{name}({method.Parameters.Select(parameter => Table.Whole(Table.Fill(parameter.Type, arguments))).Join(", ")})";
    }

    public bool IsAlone(MethodNumber number, Method method)
    {
        if (method.Kind == MethodKind.Operator) return false;
        return Declarations.Members[method.In.Number].ByName.GetOrNull(method.Name.Text) is not { } member || member is not MethodMember same || same.Methods.Count == 1;
    }

    int MakerOf(TypeId type, Declared declared, Place at)
    {
        var key = new FunctionKey(new MakerSource(declared.Type), Table.Row(declared.Arguments));
        if (functions.GetOrNull(key) is { } known) return known;
        if (Pieces.Makers[declared.Type.Number] is not { } written) throw new Exception($"{Table.Whole(type)} makes no objects");
        return AddPiece(key, written, $"new({Table.Whole(type)})", declared.Arguments, declared.Arguments.Count == 0 ? null : at);
    }

    // The function that answers a question about a type.
    public int AnswerOf(Ability ability, TypeId type, Place at)
    {
        var key = new FunctionKey(new AnswerSource(ability), Table.Row([type]));
        if (functions.GetOrNull(key) is { } known) return known;
        var function = AddFunction(Empty(), null);
        functions[key] = function;
        jobs.Enqueue(new AnswerJob(ability, type, function, at));
        return function;
    }

    // ---- Statics and functions written in C

    public int StaticOf(StaticNumber number)
    {
        if (statics.GetOrNull(number) is { } known) return known;
        var field = Declarations.Statics[number.Number];
        var name = $"{Declarations.Names.Types[field.In.Number].WholeName}.{field.Name.Text}";
        var added = AddStatic(new DraftStatic(name, Number(field.Type, field.Initial.At), field.IsReadonly, 0, []), field.Name.At, number);
        statics[number] = added;
        Statics[added] = Statics[added] with { Initial = AddPiece(new FunctionKey(new InitialSource(number), 0), Pieces.Initials[number.Number], $"initial({name})", [], null) };
        return added;
    }

    public int AddStatic(DraftStatic one, Place at, StaticNumber? source)
    {
        Statics.Add(one);
        StaticPlaces.Add(at);
        StaticSources.Add(source);
        return Statics.Count - 1;
    }

    public int ExternalOf(MethodNumber number, List<TypeId> arguments, Place at)
    {
        var key = new FunctionKey(new MethodSource(number), Table.Row(arguments));
        if (externals.GetOrNull(key) is { } known) return known;
        var method = Declarations.Methods[number.Number];
        var type = Declarations.Names.Types[method.In.Number];
        var space = Declarations.Names.Files[method.File].Namespace;
        var name = $"{(space == "" ? "" : $"{space}_")}{type.Name}_{method.Name.Text}";
        var types = method.Parameters.Select(parameter => Table.Fill(parameter.Type, arguments));
        if (!IsAlone(number, method) && types.Count > 0) name = $"{name}_{Table.Show(types[0])}";
        if (method.Kind == MethodKind.Instance) types = [Table.MakeDeclared(method.In, arguments), .. types];
        Externals.Add(new External
        {
            Name = name,
            IsRuntime = space == NameTable.Library,
            Parameters = types.Select(one => Number(one, at)),
            Result = Number(Table.Fill(method.Result, arguments), at),
        });
        externals[key] = Externals.Count - 1;
        return Externals.Count - 1;
    }
}

// A static of which not everything is known yet.
record struct DraftStatic(string Name, TypeId Type, bool IsReadonly, int Initial, List<int> Reads);

// What a function of the program was made from, and with which types: a row of Table.
record struct FunctionKey(Source Source, int Row);
union Source(MethodSource, MakerSource, InitialSource, AnswerSource);
record struct MethodSource(MethodNumber Method);
record struct MakerSource(TypeNumber Type);
record struct InitialSource(StaticNumber Static);
record struct AnswerSource(Ability Ability);

// What is still to be written, as the functions from number First on.
union Job(PieceJob, AnswerJob);
record struct PieceJob(Written Written, int First, string Name, List<TypeId> Arguments, Place? From);
record struct AnswerJob(Ability Ability, TypeId Type, int Function, Place At);
