using System.Linq;
using System.Text.RegularExpressions;

namespace LibraryTest;

// The table in chapter 19 of docs/tcs/language.md names every public method and field of the library, and nothing else.
static class Names
{
    // What the language knows by itself and .NET has already.
    static readonly string[] OfTheLanguage = ["Enum", "int"];

    // What an internal interface asks for has to be public in C#. A game has no use for it.
    static readonly string[] OfTheReload = ["Dictionary.Rehash"];

    public static int Compare(string library, string specification)
    {
        var declared = Declared(library).Except(OfTheReload).ToHashSet();
        var written = Written(specification).ToHashSet();
        foreach (var name in declared.Except(written).Order()) System.Console.Error.WriteLine($"chapter 19 leaves out {name}");
        foreach (var name in written.Except(declared).Order()) System.Console.Error.WriteLine($"chapter 19 has {name}, and the library does not");
        System.Console.WriteLine($"{declared.Count} names of the library, {written.Count} in chapter 19");
        return declared.SetEquals(written) && declared.Count > 0 ? 0 : 1;
    }

    static System.Collections.Generic.IEnumerable<string> Declared(string library)
    {
        foreach (var file in System.IO.Directory.GetFiles(library, "*.cs"))
        {
            var type = "";
            foreach (var line in System.IO.File.ReadLines(file))
            {
                if (Regex.Match(line, @"^(\w[\w ]* )?(class|union|record struct|enum|interface) (\w+)") is { Success: true } c)
                    type = c.Groups[1].Value.Contains("internal") ? "" : c.Groups[3].Value;
                // The name is the word in front of the first bracket, = or semicolon, without type arguments.
                var member = Regex.Match(line, @"^    public (?:static |partial |const |required )*(?:[^(=;]|\([^)]*\))+? (\w+)(?:<[\w, ]+>)?(\((?:this (\w+))?| =|;)");
                if (type != "" && member.Success) yield return $"{Row(type, member.Groups[3].Value)}.{member.Groups[1].Value}";
            }
        }
    }

    // Find.cs has functions for two rows.
    static string Row(string type, string receiver) => type is "FindValue" or "FindThing" ? receiver == "Dictionary" ? "Dictionary" : "Lists" : type;

    static System.Collections.Generic.IEnumerable<string> Written(string specification)
    {
        var chapter = System.IO.File.ReadLines(specification).SkipWhile(line => !line.StartsWith("## 19.")).Skip(1).TakeWhile(line => !line.StartsWith("## "));
        foreach (var line in chapter.Where(line => line.StartsWith("| `") || line.StartsWith("| 数")))
        {
            var cells = line.Split(" | ");
            // The row is that of the last name in the first cell: `List<T>` の拡張 (`Lists`) means Lists.
            var type = Regex.Matches(cells[0], @"`(\w+)").Select(m => m.Groups[1].Value).LastOrDefault("int");
            if (OfTheLanguage.Contains(type)) continue;
            foreach (Match name in Regex.Matches(cells[1], @"`(?:\w+(?:<\w+>)?\.)?(\w+)(?:\(\))?`"))
                if (!Kinds.Contains(name.Groups[1].Value)) yield return $"{type}.{name.Groups[1].Value}";
        }
    }

    // Types that a row mentions.
    static readonly string[] Kinds = ["float", "double", "int", "long", "byte", "string"];
}
