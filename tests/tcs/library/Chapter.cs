using System.Linq;
using System.Text.RegularExpressions;

namespace LibraryTest;

// The tables of chapter 19 of docs/tcs/language.md whose first line is Head. They have every public method and field of the library, and what stands
// behind the /// in front of it. The heading above a table names the types that it is for. The sentence with Hidden in front of its names has the
// types that only the library itself sees.
static class Chapter
{
    const string Head = "| 宣言 | 働き |";
    const string Line = "| --- | --- |";
    const string Hidden = "そういう型は ";

    // What an internal interface asks for has to be public in C#. A game has no use for it.
    static readonly string[] OfTheReload = ["Dictionary.Rehash"];

    static readonly string[] Kinds = ["byte", "int", "long", "float", "double"];

    // One declaration; that of a type has no name.
    record Row(string Type, bool IsFound, string Name, string Declaration, string Text);

    // How many tables are not as the library has it. With `writes` they are written as they should be.
    public static int Compare(string library, string specification, bool writes)
    {
        var declared = Read(library).Where(row => !OfTheReload.Contains($"{row.Type}.{row.Name}")).ToArray();
        var lines = System.IO.File.ReadAllLines(specification).ToList();
        var forgotten = declared.Select(row => row.Type).ToHashSet();
        var (wrong, rows) = (0, 0);
        string[] types = [];
        for (var i = lines.FindIndex(line => line.StartsWith("## 19.")) + 1; i < lines.Count && !lines[i].StartsWith("## "); i++)
        {
            if (lines[i].StartsWith("### ")) types = [.. Regex.Matches(lines[i], @"`(\w+)").Select(name => name.Groups[1].Value)];
            if (lines[i] != Head) continue;
            var written = lines.Skip(i + 2).TakeWhile(line => line.StartsWith("| ")).ToArray();
            var wanted = Table(declared, types);
            forgotten.ExceptWith(types);
            rows += wanted.Length;
            if (!written.SequenceEqual(wanted))
            {
                wrong++;
                foreach (var line in wanted.Except(written)) System.Console.Error.WriteLine($"{(writes ? "wrote" : "chapter 19 has not")}: {line}");
                foreach (var line in written.Except(wanted)) System.Console.Error.WriteLine($"{(writes ? "took out" : "the library has not")}: {line}");
                if (wanted.ToHashSet().SetEquals(written)) System.Console.Error.WriteLine($"the table of {string.Join(" and ", types)} has another order");
                lines.RemoveRange(i + 1, written.Length + 1);
                lines.InsertRange(i + 1, [Line, .. wanted]);
            }
            i += wanted.Length + 1;
        }
        foreach (var type in forgotten.Order()) System.Console.Error.WriteLine($"no heading of chapter 19 with a table names {type}");
        System.Console.WriteLine($"{rows} rows of chapter 19, {wrong} tables that are not as the library has it");
        var unknown = CompareHidden(library, lines) ? 0 : 1;
        if (!writes) return wrong + forgotten.Count + unknown + (rows == 0 ? 1 : 0);
        System.IO.File.WriteAllText(specification, string.Join('\n', lines) + "\n");
        return forgotten.Count + unknown;
    }

    static bool CompareHidden(string library, System.Collections.Generic.List<string> lines)
    {
        var sentence = lines.SelectMany(line => line.Split('。')).Single(sentence => sentence.StartsWith(Hidden));
        var said = Regex.Matches(sentence, @"`(\w+)`").Select(name => name.Groups[1].Value);
        var declared = new[] { library, System.IO.Path.Combine(library, "tcs") }.SelectMany(folder => System.IO.Directory.GetFiles(folder, "*.cs"))
            .SelectMany(System.IO.File.ReadLines).Select(line => Regex.Match(line, @"^internal [\w ]*(?:class|union|record struct|enum|interface) (\w+)"))
            .Where(type => type.Success).Select(type => type.Groups[1].Value).Distinct().Order(System.StringComparer.Ordinal).ToArray();
        if (said.SequenceEqual(declared)) return true;
        System.Console.Error.WriteLine($"chapter 19 does not say what only the library sees: {string.Join(" ", declared.Select(type => $"`{type}`"))}");
        return false;
    }

    static string[] Table(Row[] declared, string[] types) =>
        [.. declared.Where(row => types.Contains(row.Type)).OrderBy(row => System.Array.IndexOf(types, row.Type)).ThenBy(row => row.IsFound)
            .GroupBy(row => (row.Type, row.Name)).Select(group => $"| {Together([.. group.Select(row => row.Declaration).Distinct()])} | {group.Select(row => row.Text).First(text => text != "")} |")];

    // Several of one name differ in one kind of number.
    static string Together(string[] declarations)
    {
        if (declarations.Length == 1) return $"`{declarations[0]}`";
        var words = declarations.Select(declaration => Regex.Matches(declaration, @"\w+|\W").Select(word => word.Value).ToArray()).ToArray();
        var kinds = words.Select(own => own.Where((word, at) => words.Any(other => other[at] != word)).Distinct().Single()).OrderBy(kind => System.Array.IndexOf(Kinds, kind));
        var one = words[0].Select((word, at) => words.Any(other => other[at] != word) ? "N" : word);
        return $"`{string.Concat(one)}` (`N` は {string.Join(" ", kinds.Select(kind => $"`{kind}`"))})";
    }

    static System.Collections.Generic.IEnumerable<Row> Read(string library)
    {
        foreach (var file in System.IO.Directory.GetFiles(library, "*.cs").Order(System.StringComparer.Ordinal))
        {
            var (type, whole, text) = ("", "", "");
            foreach (var line in System.IO.File.ReadLines(file))
            {
                if (Regex.Match(line, @"^ *///(.*)") is { Success: true } said)
                {
                    text += said.Groups[1].Value.Trim();
                    continue;
                }
                if (line.TrimStart().StartsWith('[')) continue;
                if (Regex.Match(line, @"^(\w[\w ]* )?(class|union|record struct|enum|interface) ((\w+)(<[\w, ]+>)?)") is { Success: true } heading)
                {
                    (type, whole) = heading.Groups[1].Value.Contains("internal") ? ("", "") : (heading.Groups[4].Value, heading.Groups[3].Value);
                    if (type != "" && text != "") yield return new Row(type, false, "", whole, text);
                }
                else if (type != "" && Regex.Match(line, @"^    public ((?:(?:static|partial|required|const) )*)(.+?) ((\w+)(?:<[\w, ]+>)?)(\(| =|;)") is { Success: true } member)
                {
                    var (words, result, name) = (member.Groups[1].Value, member.Groups[2].Value, member.Groups[4].Value);
                    var behind = member.Groups[5].Value == "(" ? UpToItsEnd(line[member.Groups[5].Index..]) : line[member.Groups[5].Index..].TrimEnd(';');
                    var isExtension = behind.StartsWith("(this ");
                    // Find.cs has functions for two tables.
                    var isFound = type is "FindValue" or "FindThing";
                    var of = isFound ? Regex.Match(behind, @"this (\w+)").Groups[1].Value : type;
                    var front = words.Contains("required") ? "required " : words.Contains("const") ? "const " : "";
                    var home = (words.Contains("static") || words.Contains("const")) && !isExtension ? $"{whole}." : "";
                    yield return new Row(of, isFound, name, $"{front}{result} {home}{member.Groups[3].Value}{behind}", text);
                }
                text = "";
            }
        }
    }

    static string UpToItsEnd(string text)
    {
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            if (text[i] == ')' && --depth == 0) return text[..(i + 1)];
        }
        throw new System.IO.InvalidDataException($"no ) in {text}");
    }
}
