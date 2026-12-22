using Common;
using Il;
using Shapes;

namespace Bind;

// Writes the entry of a type: its shape, and the functions that give what is left out of a part.
class ShapeWriter
{
    public required EntryWriter To;
    static readonly Place Nowhere = new Place(0, 0, 0);

    TypeId Number(TypeId type) => To.Type(type, Nowhere);

    public Shape Write(TypeId type)
    {
        switch (To.Contents.Table.Of(type))
        {
            case Plain x: return x;
            case Maybe x: return new MaybeShape(Number(x.Of));
            case Callable x: return FuncOf(x.Parameters, x.Result);
            case Tuple x:
                List<Part> parts = [];
                for (var i = 0; i < x.Types.Count; i++) parts.Add(new Part(x.Names[i] == "" ? $"Item{i + 1}" : x.Names[i], Number(x.Types[i]), null));
                return new ValueShape(parts);
            case Declared x: return OfDeclared(type, x);
            case Variable or Missing: break;
        }
        throw new Exception($"{To.Contents.Table.Whole(type)} is no type of a program");
    }

    FuncShape FuncOf(List<TypeId> parameters, TypeId result) => new FuncShape(parameters.Select(parameter => Number(parameter)), Number(result));

    Shape OfDeclared(TypeId type, Declared declared)
    {
        var table = To.Contents.Table;
        if (table.InList(type) is { } item) return new ListShape(Number(item));
        switch (To.Contents.ContentOf(declared.Type))
        {
            case EnumContent x: return new EnumShape(x.Names);
            case InterfaceContent x: return new InterfaceShape(x.Methods.Select(method => FuncOf(method.Parameters.Select(parameter => table.Fill(parameter.Type, declared.Arguments)), table.Fill(method.Result, declared.Arguments))));
            case UnionContent x: return new UnionShape(table.FillAll(x.Cases, declared.Arguments).Select(one => new UnionCase(Number(one), false)));
            case ValueContent x: return new ValueShape(x.Parts.Select(part => PartOf(type, part, declared.Arguments)));
            case ClassContent x: return ClassOf(type, x, declared);
            case null: break;
        }
        throw new Exception($"nobody declares {table.Whole(type)}");
    }

    Part PartOf(TypeId type, ValuePart part, List<TypeId> arguments)
    {
        var table = To.Contents.Table;
        var of = table.Fill(part.Type, arguments);
        var number = Number(of);
        if (part.Default is not { } value) return new Part(part.Name, number, null);
        var name = $"default({table.Whole(type)}.{part.Name})";
        var code = Given(Constants.Default(To.Contents.ValueOf(value), table, of));
        var function = To.Entries.Functions.NumberOf(name);
        var made = new Function { Name = name, Locals = [], ParameterCount = 0, Result = number, Body = [new Statement(To.Contents.PlaceOf(value), new Return(code))] };
        var known = To.Entries.Declared.Values[value.Number];
        if (!known.Entries.Contains(To.Entry)) known.Entries.Add(To.Entry);
        To.Add(function, made, known);
        return new Part(part.Name, number, function);
    }

    // What Constants.Default gives, with the numbers of the program.
    Expression Given(Expression code) => code switch
    {
        NewCase x => new NewCase(x.Case, Given(x.Of), Number(x.Type)),
        NewValue x => x with { Type = Number(x.Type) },
        EnumLiteral x => x with { Type = Number(x.Type) },
        _ => code,
    };

    ClassShape ClassOf(TypeId type, ClassContent content, Declared declared)
    {
        var table = To.Contents.Table;
        var fields = Lists.Repeat(new Field("", Types.None, false), content.Numbers);
        foreach (var field in content.Fields) fields[field.Number] = new Field(field.Name, Number(table.Fill(field.Type, declared.Arguments)), field.IsRequired);
        List<Implementation> implements = [];
        foreach (var one in To.Contents.InterfacesOf(type) ?? [])
            if (To.Contents.ContentIn(one) is { } asked && asked is InterfaceContent wanted && table.Of(one) is Declared known)
            {
                var number = Number(one);
                var methods = wanted.Methods.Select(method => To.Method(To.Contents.MethodIn(declared.Type, method.Name), declared.Arguments, Nowhere));
                for (var i = 0; i < methods.Count; i++) To.Entry.Does = Few.With(To.Entry.Does, new Implemented(new Ask(known.Type, i), methods[i]));
                implements.Add(new Implementation(number, methods.Select(method => method.Number)));
            }
        return new ClassShape(fields, To.Maker(type, Nowhere), implements);
    }
}
