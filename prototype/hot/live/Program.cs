// Throwaway. live <file of a step>...: every file is the whole game source at one save. A path that ends in .bad is a save with a mistake.
using Common;
using Layers;
using Live;
using System.Linq;
var clone = System.IO.Path.GetFullPath(System.AppContext.BaseDirectory + "../../../../../../");
TinySystem.List<SourceFile> library = [];
foreach (var pattern in new[] { "src/tcs-system", "src/tcs-system/tcs", "cs-lib", "cs-lib/lub", "cs-lib/lubx" })
    foreach (var path in System.IO.Directory.GetFiles(clone + pattern, "*.cs").OrderBy(x => x, System.StringComparer.Ordinal)) library.Add(new SourceFile(path, System.IO.File.ReadAllText(path), true));
if (args.Length > 0 && args[0] == "fuzz") { Fuzz.Run(library, args[1..]); return; }
var session = new Session { };
var isFirst = true;
foreach (var step in System.Environment.GetCommandLineArgs().Skip(1))
{
    TinySystem.List<SourceFile> files = [];
    if (isFirst) foreach (var one in library) files.Add(one);
    files.Add(new SourceFile("Harbor.cs", System.IO.File.ReadAllText(step), false));
    isFirst = false;
    var name = System.IO.Path.GetFileName(step);
    try
    {
        session.Files.Take(files, []);
        if (session.Bind() is Il.Program bound && System.Environment.GetEnvironmentVariable("SHOW") is { } show)
            for (var i = 0; i < bound.Functions.Count; i++)
                if (show.Split(',').Any(x => bound.Functions[i].Name.Contains(x))) System.Console.WriteLine($"   {i} '{bound.Functions[i].Name}' statements {bound.Functions[i].Body.Count} result {bound.Functions[i].Result.Number} locals {bound.Functions[i].Locals.Count}/{bound.Functions[i].ParameterCount}");
        var answer = session.Update([], []);
        System.Console.WriteLine($"{name}: {(answer is Refused r ? "refused: " + r.Errors[0].Text : "bytes")}");
    }
    catch (System.Exception e) { System.Console.WriteLine($"{name}: {e}"); break; }
}
