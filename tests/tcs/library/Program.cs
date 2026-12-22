using System.Linq;
using System.Text;
using LibraryTest;

// library calls <directory of tcs-system>               the C that tests/tcs/c/library_test.c needs
// library cases <directory of tcs-system> [count]       calls with the results of .NET, about `count` for each function
// library floats <part> <parts>                         the functions of one float, for every bit pattern
// library names <directory of tcs-system> <language.md>  chapter 19 against the public names of the library
var output = System.Console.OpenStandardOutput();
switch (args)
{
    case ["calls", var library]:
        output.Write(Encoding.UTF8.GetBytes(Calls.Write([.. Declared.Read(library), Cases.Scrub])));
        return 0;
    case ["cases", var library, .. var rest]:
        {
            using var buffer = new System.IO.BufferedStream(output, 1 << 20);
            var writer = new CaseWriter(buffer);
            Cases.Write(writer, new Inputs(rest is [var count] ? int.Parse(count) : 2000000));
            var forgotten = Declared.Read(library).Select(one => one.CName).Where(name => writer.Written(name) == 0).Except(Cases.WithoutCounterpart).ToArray();
            foreach (var name in forgotten) System.Console.Error.WriteLine($"no calls of {name}");
            return forgotten.Length;
        }
    case ["floats", var part, var parts]:
        {
            using var buffer = new System.IO.BufferedStream(output, 1 << 20);
            Cases.OfOneFloat(new CaseWriter(buffer), () => Inputs.AllFloats(int.Parse(part), int.Parse(parts)));
            return 0;
        }
    case ["names", var library, var specification]:
        return Names.Compare(library, specification);
    default:
        System.Console.Error.WriteLine("library calls|cases|floats|names");
        return 2;
}
