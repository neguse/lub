using Syntax;

namespace LiveTests;

// Every small edit of a few kinds, where Edits takes what comes up: each type, member, statement, using and interface of a class away, each
// interface without type parameters at each class of its file, and what stands side by side or has one name swapped. After each of them the program
// is again as it was.
static class Each
{
    // Of the library only the types of which the program `start` has something: nothing else can be different in it.
    public static IEnumerable<Doc[]> Of(Doc[] first, Il.Program start)
    {
        var used = Used(start);
        foreach (var file in first)
            foreach (var edits in In(file).Where(edit => !file.IsLibrary || edit.Type is { } type && used.Contains($"{file.Parsed.Syntax.Namespace?.Text}.{type}")).Select(edit => edit.Edits))
            {
                var now = first.ToArray();
                now[file.Number] = file.With(edits);
                yield return now;
                yield return first;
            }
    }

    // The whole names of its types and of those that its functions belong to, without what is in brackets.
    static HashSet<string> Used(Il.Program program)
    {
        var used = new HashSet<string>();
        foreach (var name in program.Types.Select(type => type.Name).Concat(program.Functions.Select(function => function.Name)).Concat(program.Statics.Select(one => one.Name)))
        {
            var whole = name.Split('<', '(')[0];
            used.Add(whole);
            if (whole.Contains('.')) used.Add(whole[..whole.LastIndexOf('.')]);
        }
        foreach (var external in program.Externals.Where(external => external.IsRuntime))
            if (external.Name.Split('_') is [var space, var type, ..]) used.Add($"{space}.{type}");
        return used;
    }

    // Type: the one in which the edit is, null outside of all.
    static IEnumerable<(string? Type, (int Start, int End, string Text)[] Edits)> In(Doc file)
    {
        var outline = file.Outline;
        foreach (var name in file.Parsed.Syntax.Usings) yield return (null, [(name.At.Start, name.At.End, "")]);
        for (var i = 0; i < outline.Types.Count; i++)
        {
            var (type, at) = outline.Types[i];
            yield return (at.Name, [(at.Start, at.End, "")]);
            if (i + 1 < outline.Types.Count) yield return (at.Name, Swapped(file, at, outline.Types[i + 1].At));
            if (type is ClassDeclaration { IsStatic: false } made)
                foreach (var texts in Interfaces(file, made))
                    if (Edits.WithInterfaces(file, made, at, texts) is { } edit) yield return (at.Name, [edit]);
            var members = outline.Members.Where(member => member.Type == i).Select(member => member.At).ToList();
            for (var j = 0; j < members.Count; j++)
            {
                yield return (at.Name, [(members[j].Start, members[j].End, "")]);
                for (var k = j + 1; k < members.Count; k++)
                    if (k == j + 1 || members[k].Name == members[j].Name) yield return (at.Name, Swapped(file, members[j], members[k]));
            }
        }
        if (file.IsLibrary) yield break;
        foreach (var block in outline.Blocks)
            foreach (var statement in block) yield return (null, [(statement.At.Start, statement.At.End, "")]);
    }

    // Those of a class with one less, and with one more.
    static IEnumerable<List<string>> Interfaces(Doc file, ClassDeclaration made)
    {
        var texts = made.Interfaces.Select(one => file.Of(one.At)).ToList();
        foreach (var text in texts) yield return texts.Where(other => other != text).ToList();
        foreach (var (type, at) in file.Outline.Types)
            if (type is InterfaceDeclaration && Bind.Names.HeadingOf(type).Parameters.Count == 0 && !texts.Contains(at.Name)) yield return [.. texts, at.Name];
    }

    static (int, int, string)[] Swapped(Doc file, Piece one, Piece other) =>
        [(one.Start, one.End, file.Between(other.Start, other.End)), (other.Start, other.End, file.Between(one.Start, one.End))];
}
