using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using TcsTests;

namespace RandomTests;

// The programs as C#: compiled and run in this process.
sealed class DotNet
{
    const string Program = "random";

    static readonly EmitOptions WithPlaces = new(debugInformationFormat: DebugInformationFormat.PortablePdb);

    // What PlaceOf says where the C# compiler hides the line, and how often it did so and in all.
    public const string Hidden = "?";
    public int HiddenPlaces, Places;
    static readonly ConditionalWeakTable<Assembly, MetadataReader> placesOf = [];

    // A program without a file yet. The library is an assembly beside it, so it is compiled once.
    readonly CSharpCompilation empty;
    // What Aid counts. On the VM and in C each game has its own.
    readonly FieldInfo[] counters;
    // Gives the statics of these types their initial values, as on the VM and in C before anything runs.
    readonly Action<IEnumerable<System.Type>> makeStatics;

    public DotNet(string system, IEnumerable<SourceText> files)
    {
        var library = new CSharp(system).And(files).With(CSharp.Read($"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{Program}\")]")).WithAssemblyName("library");
        var (code, places) = Emit(library, out var errors) ?? throw new InvalidOperationException(errors[0].ToString());
        var made = AssemblyLoadContext.Default.LoadFromStream(code, places);
        counters = made.GetType("Lub.Aid")!.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        makeStatics = made.GetType("TinyInside.Statics")!.GetMethod("Make")!.CreateDelegate<Action<IEnumerable<System.Type>>>();
        empty = library.RemoveAllSyntaxTrees().AddReferences(MetadataReference.CreateFromImage(code.ToArray())).AddSyntaxTrees(CSharp.Read("global using TinySystem;")).WithAssemblyName(Program);
        Console.SetOut(new Heard(Console.Out));
    }

    // null with errors. Some of them, such as a name that is too long for the file, only come up while it writes.
    static (MemoryStream Code, MemoryStream Places)? Emit(CSharpCompilation program, out Diagnostic[] errors)
    {
        var (code, places) = (new MemoryStream(), new MemoryStream());
        var made = program.Emit(code, places, options: WithPlaces);
        errors = [.. made.Diagnostics.Where(one => one.Severity == DiagnosticSeverity.Error)];
        if (!made.Success) return null;
        code.Position = places.Position = 0;
        return (code, places);
    }

    // What each program prints, or why the C# compiler does not take it.
    public (Dictionary<string, string> Printed, Dictionary<string, string> Refused) Run(IReadOnlyList<Source> sources, int frames, int seconds)
    {
        Dictionary<string, string> refused = [];
        while (sources.Count > 0)
        {
            var trees = Read(sources);
            var program = empty.AddSyntaxTrees(trees);
            if (Emit(program, out var errors) is var (code, places))
            {
                var context = new AssemblyLoadContext(null, true);
                var assembly = context.LoadFromStream(code, places);
                places.Position = 0;
                placesOf.Add(assembly, MetadataReaderProvider.FromPortablePdbStream(places).GetMetadataReader());
                var printed = sources.ToDictionary(source => source.Name, source => assembly.GetType($"{source.Name}.Game") is { } game && game.GetInterface("IGame") != null ? Play(game, frames, seconds) : "");
                context.Unload();
                return (printed, refused);
            }
            var count = refused.Count;
            foreach (var (tree, source) in trees.Zip(sources))
                if (errors.FirstOrDefault(one => one.Location.SourceTree == tree) is { } mistake) refused.Add(source.Name, WordsOf(mistake, source));
            if (refused.Count == count) throw new InvalidOperationException(errors[0].ToString());
            sources = [.. sources.Where(source => !refused.ContainsKey(source.Name))];
        }
        return ([], refused);
    }

    // Why the C# compiler does not take those that it does not take.
    public Dictionary<string, string> Ask(IReadOnlyList<Source> sources)
    {
        Dictionary<string, string> refused = [];
        var trees = Read(sources);
        var program = empty.AddSyntaxTrees(trees);
        foreach (var (tree, source) in trees.Zip(sources))
            if (program.GetSemanticModel(tree).GetDiagnostics().FirstOrDefault(one => one.Severity == DiagnosticSeverity.Error) is { } mistake) refused.Add(source.Name, WordsOf(mistake, source));
        return refused;
    }

    public SemanticModel ModelOf(SyntaxTree tree) => empty.AddSyntaxTrees(tree).GetSemanticModel(tree);

    static SyntaxTree[] Read(IReadOnlyList<Source> sources) => [.. sources.Select(source => CSharp.Read(source.Text, source.Path))];

    static string WordsOf(Diagnostic mistake, Source source) => $"{mistake.Id} {mistake.GetMessage()}: {source.PlaceAt(mistake.Location.SourceSpan.Start)}";

    // On a thread of its own, which is left behind when it does not end.
    string Play(System.Type game, int frames, int seconds)
    {
        foreach (var counter in counters) counter.SetValue(null, 0);
        var heard = new StringBuilder();
        var thread = new Thread(() =>
        {
            Heard.Into = heard;
            Play(game, frames, heard);
        }, 1 << 26)
        { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(seconds)) ? heard.ToString() : "too long\n";
    }

    void Play(System.Type type, int frames, StringBuilder heard)
    {
        object? game = null;
        if (!Goes(() => makeStatics(type.Assembly.GetTypes().Where(one => one.Namespace == type.Namespace)), heard)) return;
        if (!Goes(() => game = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DoNotWrapExceptions, null, null, null), heard)) return;
        if (!Goes(type.GetMethod("Init")!.CreateDelegate<Action>(game), heard)) return;
        var frame = type.GetMethod("Frame")!.CreateDelegate<Action<float>>(game);
        for (var i = 0; i < frames; i++) Goes(() => frame(0.125f), heard);
    }

    bool Goes(Action run, StringBuilder heard)
    {
        try
        {
            run();
            return true;
        }
        catch (Exception stop)
        {
            var place = PlaceOf(stop);
            Interlocked.Increment(ref Places);
            if (place == Hidden) Interlocked.Increment(ref HiddenPlaces);
            heard.Append($"stopped: {TextOf(stop)}\n  at {place}\n");
            return false;
        }
    }

    // .NET has words of its own for what the processor stops. To C a text ends in front of a character 0.
    static string TextOf(Exception stop) => stop switch
    {
        DivideByZeroException => "divided by zero",
        OverflowException => "the lowest number divided by -1",
        _ => stop.Message.Split('\0')[0],
    };

    // The innermost line of TinyC#. What stands in a folder dotnet does the work of C. Only the text of the trace has the lines of a static's initial value.
    static string PlaceOf(Exception stop)
    {
        foreach (Match line in Regex.Matches(stop.StackTrace ?? "", @" in (.*):line (\d+)"))
            if (!line.Groups[1].Value.Contains("/dotnet/"))
            {
                var place = $"{Path.GetFileName(line.Groups[1].Value)}:{line.Groups[2].Value}";
                return IsHidden(stop, place) ? Hidden : place;
            }
        return "nowhere";
    }

    // The C# compiler gives no line to some of its own IL, as in front of a switch whose names a lambda uses. .NET then has the line before it.
    static bool IsHidden(Exception stop, string place)
    {
        var frame = new StackTrace(stop, true).GetFrames().FirstOrDefault(frame => $"{Path.GetFileName(frame.GetFileName())}:{frame.GetFileLineNumber()}" == place);
        if (frame?.GetMethod() is not { } method || !placesOf.TryGetValue(method.Module.Assembly, out var places)) return false;
        var lines = places.GetMethodDebugInformation(((MethodDefinitionHandle)MetadataTokens.EntityHandle(method.MetadataToken)).ToDebugInformationHandle()).GetSequencePoints();
        return lines.LastOrDefault(line => line.Offset <= frame.GetILOffset()).IsHidden;
    }

    // Everything that a thread of a game writes goes to that game.
    sealed class Heard(TextWriter others) : TextWriter
    {
        [ThreadStatic]
        public static StringBuilder? Into;

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char unit)
        {
            if (Into is { } into) into.Append(unit);
            else others.Write(unit);
        }

        public override void Write(string? text)
        {
            if (Into is { } into) into.Append(text);
            else others.Write(text);
        }
    }
}
