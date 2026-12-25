using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The values that are known before the program runs: the consts, and what stands behind the `=` of a parameter or a part. One is read again
// whenever one that it needs has become another one, until nothing changes any more. That would never end where a value needs itself, so all
// values on such a circle have none.
class Constants
{
    public required DeclarationReader Declared;
    // Whether the last search has found a circle.
    bool hasCircles = false;

    public void Update()
    {
        var backlog = Declared.Backlog;
        while (backlog.Values.Count > 0)
        {
            var values = backlog.Values;
            backlog.Values = [];
            var canHaveCircles = hasCircles;
            foreach (var value in values)
            {
                if (value.Reading is { } before && !before.IsStale) continue;
                Read(value);
                if (value.Reading is { } reading && reading.Values != null) canHaveCircles = true;
            }
            if (canHaveCircles) FindCircles();
        }
    }

    void Read(KnownValue value)
    {
        Declared.Backlog.Drop(value.Reading);
        value.Reading = null;
        value.Found = value.Syntax is { } syntax && value.Site is { } site && value.Type != TypeTable.Unknown ? Evaluate(value, syntax, site) : new NoConstant();
        if (!value.IsCircle) value.Fact.Set(value.Found);
    }

    FixedValue Evaluate(KnownValue value, ExpressionSyntax syntax, Site site)
    {
        var start = value.Name.At.Start;
        var reading = Declared.Backlog.Begin(value, start);
        value.Reading = reading;
        Declared.Backlog.Moved(value);
        value.Fact.SetPlace(new Span(syntax.At.Start - start, syntax.At.End - start));
        var contents = new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading };
        var body = BodyReader.Start(contents, site, value.Name.At, Purpose.Constant, value.Type, false);
        var operand = Expressions.Read(body, syntax);
        var type = contents.Table.InMaybe(value.Type) ?? value.Type;
        FixedValue found = operand.Form is NullOperand && type != value.Type ? new NullConstant() : Of(body, operand, type) is { } known ? known : new NoConstant();
        Declared.Backlog.End(reading);
        return found;
    }

    // ---- Values that need themselves

    void FindCircles()
    {
        var edges = Declared.Values.Select(value => value.Reading is { } reading && reading.Values is { } needed ? needed.Select(one => one.Number) : []);
        var components = Components.Find(edges);
        hasCircles = false;
        for (var i = 0; i < edges.Count; i++)
        {
            var value = Declared.Values[i];
            var isCircle = edges[i].Any(needed => components[needed] == components[i]);
            if (isCircle) hasCircles = true;
            if (isCircle == value.IsCircle) continue;
            value.IsCircle = isCircle;
            value.Fact.Set(isCircle ? new NoConstant() : value.Found);
        }
    }

    // What is said of each circle once, at the const that stands first in the text.
    public void AddErrors(List<DeclaredType> types, List<Error> errors)
    {
        if (!hasCircles) return;
        var components = Components.Find(Declared.Values.Select(value => value.Reading is { } reading && reading.Values is { } needed ? needed.Select(one => one.Number) : []));
        HashSet<int> said = [];
        foreach (var type in types)
            foreach (var field in type.Fields)
                if (field.Value is { } value && value.IsCircle && !said.Contains(components[value.Number.Number]))
                {
                    said.Add(components[value.Number.Number]);
                    errors.Add(new Error(value.Name.At, $"{value.Name.Text} needs its own value"));
                }
    }

    // ---- What an operand says

    public const string OnlyKnown = "this has to be known before the program runs: a literal, a const, or a calculation with them";

    // The value of the operand as this type, or an error.
    public static Constant? Of(BodyReader body, Operand operand, TypeId type)
    {
        if (operand.Form is Failed || type == TypeTable.Unknown) return null;
        if (operand.Form is Typed typed && typed.Constant is { } value)
        {
            if (!Conversions.Can(body, operand, type))
            {
                _ = Conversions.To(body, operand, type);
                return null;
            }
            if (body.Contents.CasesOf(type) != null)
            {
                body.Wrong(operand.At, $"what stands for {Words.A(body.Table().Show(type))} that is left out can only be null");
                return null;
            }
            return Numbers.KindOf(type) is { } kind ? Numbers.Change(value, kind) : value;
        }
        if (operand.Form is CharacterOperand character)
        {
            if (Numbers.KindOf(type) is { } wide && wide != NumberKind.Byte) return Numbers.Change(character.Number, wide);
            _ = Conversions.To(body, operand, type);
            return null;
        }
        if (operand.Form is NullOperand)
        {
            _ = Conversions.To(body, operand, type);
            return null;
        }
        body.Wrong(operand.At, OnlyKnown);
        return null;
    }

    public static string Show(Constant value) => value switch
    {
        bool x => $"{x}",
        int x => $"{x}",
        long x => $"{x}",
        float x => $"{x}",
        double x => $"{x}",
        string x => $"\"{x}\"",
        EnumConstant x => $"{x.Number}",
    };

    // What stands for a parameter or a part that is left out.
    public static Expression Default(FixedValue value, TypeTable table, TypeId type) => value switch
    {
        Constant known => table.InMaybe(type) is { } inside ? new NewCase(1, Numbers.Literal(known, inside), type) : Numbers.Literal(known, type),
        NullConstant => new NewCase(0, Writer.Nothing, type),
        NoConstant => Writer.Broken,
    };
}
