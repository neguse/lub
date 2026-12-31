using Common;
using Il;
using Shapes;

namespace Bind;

// Every entry that there has ever been, by what it is made of, and with a number for the program. Which of them are in the program is asked in
// Walk.
class Entries
{
    public required DeclarationReader Declared;
    public required TypeTable Table;
    public required Numbered<TypeInfo> Types;
    public required Numbered<Function> Functions;
    public required Numbered<Static> Statics;
    public required Numbered<External> Externals;
    List<Entry?> types = []; // by TypeId
    Dictionary<AnswerKey, Entry> answers = [];

    public static Entries Make(DeclarationReader declared)
    {
        var entries = new Entries
        {
            Declared = declared,
            Table = declared.Table,
            Types = new Numbered<TypeInfo> { Hole = new TypeInfo { Name = "", Shape = Plain.None } },
            Functions = new Numbered<Function> { Hole = new Function { Name = "", Locals = [], ParameterCount = 0, Result = new TypeId(0), Body = [] } },
            Statics = new Numbered<Static> { Hole = new Static { Name = "", Type = new TypeId(0), IsReadonly = false, Initial = 0, Written = "", Reads = [] } },
            Externals = new Numbered<External> { Hole = new External { Name = "", IsRuntime = false, Parameters = [], Result = new TypeId(0) } },
        };
        foreach (var plain in Enum.GetValues<Plain>()) _ = entries.EntryOfType(new TypeId(entries.types.Count));
        return entries;
    }

    // `type` has no T in it.
    public Entry EntryOfType(TypeId type)
    {
        while (types.Count <= type.Number) types.Add(null);
        if (types[type.Number] is { } known) return known;
        var entry = new Entry { Source = new TypeSource(type), Arguments = [], Name = Table.Whole(type) };
        entry.Number = Types.NumberOf(entry.Name);
        types[type.Number] = entry;
        Use(type);
        return entry;
    }

    void Use(TypeId type)
    {
        if (Table.IsTooLong(type) || Table.Of(type) is not Declared declared) return;
        if (Declared.Names.Types[declared.Type.Number] is { } source) source.IsUsed = true;
        foreach (var argument in declared.Arguments) Use(argument);
    }

    public Entry EntryOfMethod(Method method, List<TypeId> arguments)
    {
        var declared = Declared.Methods[method.Number.Number];
        var row = Table.Row(arguments);
        if ((row == 0 ? declared.Entry : (declared.Entries ?? []).GetOrNull(row)) is { } known)
        {
            Rename(known, method);
            return known;
        }
        var entry = new Entry { Source = new MethodSource(declared), Arguments = arguments };
        foreach (var argument in arguments) Use(argument);
        if (row == 0) declared.Entry = entry;
        else
        {
            var all = declared.Entries ?? [];
            all[row] = entry;
            declared.Entries = all;
        }
        Rename(entry, method);
        return entry;
    }

    // Its name says also what the method takes, when that tells it from others.
    public void Rename(Entry entry, Method method)
    {
        if (entry.Method == method) return;
        entry.Method = method;
        entry.Name = NameOf(method, entry.Arguments);
        entry.Number = method.HasBody ? Functions.NumberOf(entry.Name) : Externals.NumberOf(entry.Name);
        Declared.Backlog.Drop(entry.Reading);
        entry.Reading = null;
    }

    string NameOf(Method method, List<TypeId> arguments)
    {
        var ofType = arguments.Count - method.OwnVariables;
        var type = $"{Table.WholeNameOf(method.In)}{Table.InBrackets(arguments.Take(ofType), Naming.Whole)}";
        var name = $"{type}.{method.Name}{Table.InBrackets(arguments.Skip(ofType), Naming.Whole)}";
        // Only what the parameters are tells operators, and methods for several kinds of numbers, apart.
        return method.IsAlone ? name : $"{name}({method.Parameters.Select(parameter => Table.Whole(Table.Fill(parameter.Type, arguments))).Join(", ")})";
    }

    public Entry EntryOfMaker(TypeId type)
    {
        var of = EntryOfType(type);
        if (of.Maker is { } known) return known;
        if (Table.Of(type) is not Declared declared || Declared.Names.Types[declared.Type.Number] is not { } source) throw new Exception($"{Table.Whole(type)} makes no objects");
        var entry = new Entry { Source = new MakerSource(source), Arguments = declared.Arguments, Name = $"new({Table.Whole(type)})" };
        entry.Number = Functions.NumberOf(entry.Name);
        of.Maker = entry;
        return entry;
    }

    public Entry EntryOfAnswer(Ability ability, TypeId type)
    {
        var key = new AnswerKey(ability, type);
        if (answers.GetOrNull(key) is { } known) return known;
        var entry = new Entry { Source = new AnswerSource(ability, type), Arguments = [type], Name = $"{Answers.NameOf(ability)}({Table.Whole(type)})" };
        entry.Number = Functions.NumberOf(entry.Name);
        answers[key] = entry;
        return entry;
    }

    public Entry EntryOfStatic(DeclaredField field)
    {
        if (field.Entry is { } known) return known;
        var entry = new Entry { Source = new InitialSource(field), Arguments = [], Name = $"{Table.WholeNameOf(field.In)}.{field.Syntax.Name.Text}" };
        entry.Number = Statics.NumberOf(entry.Name);
        field.Entry = entry;
        return entry;
    }

    public Entry EntryOfGame(DeclaredType type)
    {
        if (type.Game is { } known) return known;
        var entry = new Entry { Source = new GameSource(type), Arguments = [], Name = Table.WholeNameOf(type.Number) };
        entry.Number = Statics.NumberOf($"game({entry.Name})");
        type.Game = entry;
        return entry;
    }

    // The source of what may have T's, and of a static.
    public static Piece? PieceOf(Entry entry) => entry.Source switch
    {
        MethodSource x => x.Method.Body,
        MakerSource x => x.Type.Maker,
        InitialSource x => x.Field.Initial,
        AnswerSource or TypeSource or GameSource => null,
    };

    // ---- Those in the program

    // With nothing in it, or with what the last one had.
    public void Begin(bool isEmpty)
    {
        Types.Begin(isEmpty);
        Functions.Begin(isEmpty);
        Statics.Begin(isEmpty);
        Externals.Begin(isEmpty);
    }

    public void Finish()
    {
        Types.Finish();
        Functions.Finish();
        Statics.Finish();
        Externals.Finish();
    }
}

record struct AnswerKey(Ability Ability, TypeId Type);
