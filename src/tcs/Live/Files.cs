using Common;
using Layers;
using Parse;

namespace Live;

// The files of a program that is being edited. Each one keeps its number, which is the one in the places of its tree and of its errors.
class Files
{
    public List<Parsed> All = []; // one that is gone is an empty file
    Dictionary<string, int> numbers = [];

    // `changed` is every file that is new or says something else now, all of them at first, and `gone` the paths of those that are not there any more.
    public void Take(List<SourceFile> changed, List<string> gone)
    {
        foreach (var source in changed) TakeOne(source);
        foreach (var path in gone) TakeOne(new SourceFile(path, "", false));
    }

    public Parsed? Find(string path) => numbers.GetOrNull(path) is { } number ? All[number] : null;

    void TakeOne(SourceFile source)
    {
        var number = numbers.GetOrNull(source.Path) ?? All.Count;
        var parsed = Parser.Parse(number, source);
        if (number < All.Count)
        {
            All[number] = parsed;
            return;
        }
        numbers[source.Path] = number;
        All.Add(parsed);
    }
}
