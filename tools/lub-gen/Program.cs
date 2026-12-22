using LubGen;

// lub-gen DIRECTORY: reads the declarations in the checkout at DIRECTORY and writes
//   include/lub/lub_api.h        the C API
//   src/gen/lub_glue.c           the same functions for a program in TinyC#
//   dotnet/Lub/Lub.g.cs          the same functions for a game on .NET
//   web/gen/lub-api-docs.json    the texts for the site
// With --check it writes nothing and fails when one of them would change.
var isCheck = args.Contains("--check");
var root = Path.GetFullPath(args.FirstOrDefault(one => !one.StartsWith("--")) ?? ".");
string[] sources = ["cs-lib/Lub.ref.cs", "cs-lib/lub/Math.cs", "cs-lib/lub/Color.cs", "cs-lib/lub/Blends.cs", "cs-lib/lubx/Vorbis.ref.cs"];
string In(string path) => Path.Combine([root, .. path.Split('/')]);
try
{
    var api = Api.Read(sources.Select(path => (In(path), path)));
    (string Path, string Text)[] outputs =
    [
        ("include/lub/lub_api.h", CHeader.Write(api)),
        ("src/gen/lub_glue.c", CGlue.Write(api)),
        ("dotnet/Lub/Lub.g.cs", DotNet.Write(api)),
        ("web/gen/lub-api-docs.json", Docs.Write(api, [.. sources.Select(path => File.ReadAllBytes(In(path)))])),
    ];
    var stale = 0;
    foreach (var (path, text) in outputs)
    {
        var full = In(path);
        if (File.Exists(full) && File.ReadAllText(full) == text) continue;
        stale++;
        Console.WriteLine($"{(isCheck ? "stale" : "wrote")} {path}");
        if (isCheck) continue;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
    return isCheck && stale > 0 ? 1 : 0;
}
catch (Mistake mistake)
{
    Console.Error.WriteLine($"lub-gen: {mistake.Message}");
    return 1;
}
