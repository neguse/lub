using System.Linq;
using System.Text.RegularExpressions;

namespace LibraryTest;

// A `partial` method as a library file declares it, and the C function that it means.
sealed record Declared(string Space, string Class, string Name, string[] Parameters, string Result, bool IsOverloaded)
{
    static readonly Regex Class_ = new(@"^\s*(?:internal )?static partial class (\w+)$");
    static readonly Regex Method = new(@"^\s*(?:public|internal) static partial (.+?) (\w+)(?:<T>)?\((.*)\);$");

    // docs/tcs/design.md, chapter 6: with several of one name, the kind of the first argument tells them apart.
    public string CName => $"{Space}_{Class}_{Name}{(IsOverloaded ? "_" + Parameters[0] : "")}";

    public static Declared[] Read(string library)
    {
        var all = new System.Collections.Generic.List<Declared>();
        foreach (var file in System.IO.Directory.GetFiles(library, "*.cs", System.IO.SearchOption.AllDirectories).Order(System.StringComparer.Ordinal))
        {
            if (file.Contains("/dotnet/") || file.EndsWith("/List.ref.cs")) continue;
            var (space, type) = ("", "");
            foreach (var line in System.IO.File.ReadLines(file))
            {
                if (line.StartsWith("namespace ")) space = line["namespace ".Length..^1];
                if (Class_.Match(line) is { Success: true } c) type = c.Groups[1].Value;
                if (type is "Keys" or "Lists" || !line.Contains(" partial ") || !line.Contains('(')) continue;
                var m = Method.Match(line);
                if (!m.Success) throw new System.Exception($"{file}: not understood: {line}");
                var parameters = m.Groups[3].Value.Split(", ", System.StringSplitOptions.RemoveEmptyEntries);
                all.Add(new(space, type, m.Groups[2].Value, [.. parameters.Select(p => p.Replace("this ", "")).Select(p => p[..p.LastIndexOf(' ')])],
                    m.Groups[1].Value, false));
            }
        }
        // A method that TinyC# writes itself counts too, when it has the same name.
        var names = System.IO.Directory.GetFiles(library, "*.cs").SelectMany(file => Methods(file)).ToLookup(name => name);
        return [.. all.Select(one => one with { IsOverloaded = names[$"{one.Class}.{one.Name}"].Count() > 1 })];
    }

    static System.Collections.Generic.IEnumerable<string> Methods(string file)
    {
        var type = "";
        foreach (var line in System.IO.File.ReadLines(file))
        {
            if (Regex.Match(line, @"^\w[\w ]* class (\w+)") is { Success: true } c) type = c.Groups[1].Value;
            if (Regex.Match(line, @"^    (?:public |internal )?static (?:partial )?[^=]*? (\w+)(?:<\w+>)?\(") is { Success: true } m)
                yield return $"{type}.{m.Groups[1].Value}";
        }
    }
}
