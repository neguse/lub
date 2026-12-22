using Il;
using Shapes;

namespace Bind;

// Whether a switch covers everything and has no line that is never reached. Both are one question: is there a value that fits this line and
// none of the lines above? A line is a row of fits, one for each column; taking the first column apart puts its parts in front of the rest.
class Covering
{
    public required Contents Contents;

    // Such a value as text, or null when there is none.
    public string? Example(List<Fit> above, Fit line, TypeId on)
    {
        var rows = above.Select(fit => new Row { First = fit, Rest = null });
        var found = Find(rows, new Row { First = line, Rest = null }, new Column { First = on, Rest = null });
        return found is { } values ? values[0] : null;
    }

    // Whether the line, and each side of each `or` in it, takes something that is left: by the lines above and by the sides in front of it.
    public bool IsNeeded(List<Fit> above, Fit line, TypeId on) =>
        (line is EitherFit || Example(above, line, on) != null) && AreNeeded(above, line, fit => fit, on);

    // The same for all of an `or` in this part of a line. `whole` puts something else in the place of the part and gives the line.
    bool AreNeeded(List<Fit> above, Fit part, Func<Fit, Fit> whole, TypeId on)
    {
        switch (part)
        {
            case AnyFit: return true;
            case EitherFit either:
                List<Fit> before = [.. above];
                foreach (var way in either.Ways)
                {
                    if (Example(before, whole(way), on) == null || !AreNeeded(before, way, whole, on)) return false;
                    before.Add(whole(way));
                }
                return true;
            case OneFit one:
                for (var i = 0; i < one.Inside.Count; i++)
                {
                    var place = i;
                    if (!AreNeeded(above, one.Inside[i], inside => whole(new OneFit(one.Head, With(one.Inside, place, inside))), on)) return false;
                }
                return true;
        }
        throw new Exception("a fit that is none of the three");
    }

    static List<Fit> With(List<Fit> inside, int place, Fit fit)
    {
        List<Fit> all = [.. inside];
        all[place] = fit;
        return all;
    }

    // One text for each column.
    List<string>? Find(List<Row> above, Row? line, Column? columns)
    {
        if (line is not { } row || columns is not { } column) return above.Count == 0 ? [] : null;
        switch (row.First)
        {
            case EitherFit either:
                foreach (var way in either.Ways)
                    if (Find(above, new Row { First = way, Rest = row.Rest }, columns) is { } found) return found;
                return null;
            case OneFit one: return FindBehind(Spread(above), one.Head, one.Inside, row.Rest, column);
            case AnyFit: return FindAny(Spread(above), row.Rest, column);
        }
        throw new Exception("a fit that is none of the three");
    }

    List<string>? FindAny(List<Row> above, Row? rest, Column column)
    {
        HashSet<Head> heads = [];
        foreach (var row in above)
            if (row.First is OneFit one) heads.Add(one.Head);
        if (CountOf(column.First) is { } all && heads.Count == all)
        {
            foreach (var head in heads.Items())
                if (FindBehind(above, head, AnyFor(head, column.First), rest, column) is { } found) return found;
            return null;
        }
        // Some head is named nowhere, so only the lines that take everything are left.
        List<Row> open = [];
        foreach (var row in above)
            if (row.First is AnyFit) AddRest(open, row);
        return Find(open, rest, column.Rest) is { } behind ? [MissingIn(heads, column.First), .. behind] : null;
    }

    static void AddRest(List<Row> rows, Row row)
    {
        // At the end of a line nothing is left of it but that it was there.
        rows.Add(row.Rest is { } rest ? rest : End());
    }

    static Row End() => new Row { First = new AnyFit(null), Rest = null };

    // The lines that can have this head, with what is behind it in front of their rest.
    List<string>? FindBehind(List<Row> above, Head head, List<Fit> inside, Row? rest, Column column)
    {
        var types = InsideOf(head, column.First);
        List<Row> same = [];
        foreach (var row in above)
            switch (row.First)
            {
                case OneFit one:
                    if (one.Head == head) AddInFront(same, one.Inside, row.Rest);
                    break;
                case AnyFit: AddInFront(same, AnyFor(head, column.First), row.Rest); break;
                case EitherFit: break;
            }
        if (Find(same, InFront(inside, rest), ColumnsInFront(types, column.Rest)) is not { } found) return null;
        return [NameOf(head, column.First, found.Take(types.Count)), .. found.Skip(types.Count)];
    }

    static void AddInFront(List<Row> rows, List<Fit> inside, Row? rest)
    {
        rows.Add(InFront(inside, rest) is { } row ? row : End());
    }

    static Row? InFront(List<Fit> inside, Row? rest)
    {
        var row = rest;
        for (var i = inside.Count - 1; i >= 0; i--) row = new Row { First = inside[i], Rest = row };
        return row;
    }

    static Column? ColumnsInFront(List<TypeId> types, Column? rest)
    {
        var column = rest;
        for (var i = types.Count - 1; i >= 0; i--) column = new Column { First = types[i], Rest = column };
        return column;
    }

    // Each way of an `or` as a line of its own.
    static List<Row> Spread(List<Row> rows)
    {
        if (!rows.Any(row => row.First is EitherFit)) return rows;
        List<Row> spread = [];
        foreach (var row in rows) SpreadInto(spread, row);
        return spread;
    }

    static void SpreadInto(List<Row> rows, Row row)
    {
        if (row.First is EitherFit either) foreach (var way in either.Ways) SpreadInto(rows, new Row { First = way, Rest = row.Rest });
        else rows.Add(row);
    }

    // ---- What heads there are

    // How many a value of the type can have; null when there is no end of them.
    public int? CountOf(TypeId type)
    {
        if (type == Types.Bool) return 2;
        if (type == Types.Byte) return 256;
        return Contents.Table.Of(type) switch
        {
            Maybe => 2,
            Tuple => 1,
            Declared => Contents.EnumOf(type) is { } names ? NumbersOf(names).Count : Contents.CasesOf(type) is { } cases ? cases.Count : null,
            _ => null,
        };
    }

    static HashSet<int> NumbersOf(EnumContent content)
    {
        HashSet<int> numbers = [];
        foreach (var name in content.Names) numbers.Add(name.Number);
        return numbers;
    }

    // The types of what is behind a head.
    List<TypeId> InsideOf(Head head, TypeId type) => Contents.Table.Of(type) switch
    {
        Maybe x => head.Case == 1 ? [x.Of] : [],
        Tuple x => x.Types,
        Declared => Contents.CasesOf(type) is { } cases ? [cases[head.Case]] : [],
        _ => [],
    };

    List<Fit> AnyFor(Head head, TypeId type) => InsideOf(head, type).Select(inside => Any());
    static Fit Any() => new AnyFit(null);

    // ---- Values as text, for the error

    string NameOf(Head head, TypeId type, List<string> inside)
    {
        if (head.Value is { } value) return NameOfConstant(value);
        return Contents.Table.Of(type) switch
        {
            Maybe => head.Case == 0 ? "null" : inside[0] == "_" ? "{ } x" : inside[0],
            Tuple => $"({inside.Join(", ")})",
            _ => Contents.CasesOf(type) is { } cases ? Contents.Table.Show(cases[head.Case]) : "_",
        };
    }

    string NameOfConstant(Constant value) => value switch
    {
        bool x => x ? "true" : "false",
        int x => $"{x}",
        long x => $"{x}",
        string x => $"\"{x}\"",
        EnumConstant x => NameOfEnum(x),
        _ => "_",
    };

    string NameOfEnum(EnumConstant value)
    {
        if (Contents.EnumOf(value.Type) is { } content && content.Names.FirstOrNull(name => name.Number == value.Number) is { } found)
            return $"{Contents.Table.Show(value.Type)}.{found.Name}";
        return $"{value.Number}";
    }

    string MissingIn(HashSet<Head> heads, TypeId type)
    {
        if (type == Types.Bool) return heads.Contains(Fits.Known(true)) ? "false" : "true";
        if (Contents.EnumOf(type) is { } content)
            return content.Names.FirstOrNull(name => !heads.Contains(new Head(0, new EnumConstant(name.Number, type)))) is { } missing
                ? NameOfEnum(new EnumConstant(missing.Number, type))
                : "_";
        var isMaybe = Contents.Table.InMaybe(type) != null;
        var count = isMaybe ? 2 : Contents.CasesOf(type) is { } cases ? cases.Count : 0;
        for (var i = 0; i < count; i++)
        {
            var head = new Head(i, null);
            if (!heads.Contains(head)) return heads.Count == 0 ? "_" : NameOf(head, type, ["_"]);
        }
        return "_";
    }
}

class Row
{
    public required Fit First;
    public required Row? Rest;
}

class Column
{
    public required TypeId First;
    public required Column? Rest;
}
