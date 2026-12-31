using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

namespace TcsTests;

// tcs-tests <root of the repository> [part of a name] [n: one in n of the longer lists of edits below is tried, instead of one in 16]
//
//   accept/*.cs   tcs and the C# compiler take the file, and both read the same tree, with the same types, constants and methods in it
//   refuse/*.cs   cases, each behind a line `//---- title`. A line that ends in `//! text` gives one error with that text in it, one that ends in
//                 `//! one //! two` gives two, and a line that is nothing but `//! text` speaks of the next line. No other line gives any
//   standard/*.cs cases like those of refuse/, whose titles begin with the clauses of the C# standard that they show (tools/tcs-spec). One without
//                 a `//!` is taken like a file of accept/
//   programs/*.cs cases like those of refuse/ and standard/, of several files: a line `//-- name.cs` begins one
//   format/*.cs   what tcs format makes of a file, and Roslyn too (Whitespace)
//   caret/*.cs    cases like those of programs/, of files that are being written: which names tcs offers at a place (Carets)
//   run/*.cs      programs that print: taken like those of accept/. run/run.sh runs them
//   the repo      all TinyC# in it: tcs reads the tree that the C# compiler reads, and takes itself, the engine with lubx, and every game as it
//                 takes a file of accept/. A game is a folder with a .csproj, with all that stands in it and below, and with the same of
//                 every folder that its .csproj refers to with Lub="Source" (src/project.c). One that does not compile says which error it
//                 gives, as docs/manual does
//   edits         accept/parse-*.cs with one token taken out, doubled or moved: never a crash, few errors for one mistake, and what tcs still
//                 reads, the C# compiler reads as the same tree. The cases of refuse/, standard/ and programs/ with such an edit, with a word
//                 exchanged for another of its kind, with a value, a type, a statement or a member put into something else, or with a name that
//                 C# or .NET knows instead of one of theirs, in one place and everywhere: what tcs still takes, the C# compiler takes too, with
//                 the same meaning. Where it refuses one, and says exactly what to write there (Advice), that is right there
//   one name      accept/*.cs, run/*.cs and the right ones of standard/ and programs/, in which one thing gets the name of another that stands beside it in some
//                 member: what tcs still takes, the C# compiler takes too, with the same meaning
//   cut short     accept/parse-*.cs and the cases of refuse/parse-*.cs, up to each of their characters, as a file that is still being written: what tcs reads
//                 and what it says stands inside of the text
//   the grammar   the rules in chapters 2, 3 and 18 of docs/tcs/language.md derive all of the above that tcs takes. Files that are made up from
//                 the rules, tcs reads, but for what the document says in words (Sentences). The lexer cuts the tokens of parse-tokens.cs and
//                 06-lexical.cs, with one character edited, as chapter 3 has it
//   the IL        what Bind makes of each of these programs is sound (src/tcs/Contract/Sound.cs), and Sound finds what is wrong in IL that was written by
//                 hand (Unsound)
//   pack          made-up programs with every kind of instruction and type: what Pack writes is read back as the same
//   names         a game with a type for each name that stands in the library, the engine and lubx: they mean what they meant, to tcs and to C#
//   the library   what docs/tcs/language.md says about names of .NET and about calls in an initial value is what tcs and the libraries have
//   tcs format    leaves the repo as it is, and brings all TinyC# of the above whose white space was damaged to what `dotnet format whitespace` makes of
//                 it, without another change (Whitespace)
//   docs/manual   the C# in the pages, as a part of a game, is taken like a file of accept/, but for the lines that say which error they give (Block)
//   the GPU       what the functions that a game hands to the GPU become, and the forms that the command line asks for (Stages)
//   the errors    each text of an error in Parse and Bind stands in an error that one of the above expects (Said)
//
// A file that ends in .ref.cs is a file of a library.
static class Program
{
    // As many as one removed token can give: the place itself, and what the text behind it then is.
    const int MostErrors = 3;

    // So many that every case of every union comes up.
    const int MadeUp = 100;

    // So many files are written by the grammar.
    const int Written = 4000;

    // One in so many of the edits that take a name out of a long list, and of those of the long files, is tried, for one of the others.
    const int Rare = 8;

    // Longer cases of refuse/ and standard/ are not edited.
    const int MostTokens = 150;

    const int MostShown = 200;
    static readonly int Threads = Math.Max(4, Environment.ProcessorCount / 2);

    // Where TinyC# stands in the repository besides tcs and its library, each folder without those in it.
    static readonly string[] Engine = ["cs-lib", "cs-lib/lub", "cs-lib/lubx"];
    static readonly string[] Programs = ["tests/tcs/run"];

    // The folders that games stand in.
    static readonly string[] Games = ["samples", "templates", "lider/samples", "lider/src", "lider/tests", "tests/cs", "tests/vm", "tests/dotnet/Lubx", ".claude/skills/verify-lub/features"];

    static readonly ConcurrentQueue<string> failures = [];
    static int given; // to the C# compiler, because tcs takes them
    static readonly Said said = new();

    static int Main(string[] arguments)
    {
        var root = arguments[0];
        var part = arguments.ElementAtOrDefault(1) ?? "";
        var every = int.Parse(arguments.ElementAtOrDefault(2) ?? "16");
        var tests = Path.Combine(root, "tests", "tcs");
        var system = Path.Combine(root, "src", "tcs-system");
        var library = Files(system, "").Concat(Files(Path.Combine(system, "tcs"), "")).Select(file => file with { IsLibrary = true }).ToArray();
        var self = Directory.GetDirectories(Path.Combine(root, "src", "tcs")).Where(folder => Path.GetFileName(folder) != "dotnet").Order(StringComparer.Ordinal).SelectMany(folder => Files(folder, "")).ToArray();
        var engine = Engine.SelectMany(folder => Files(Path.Combine(root, folder), "")).Select(file => file with { IsLibrary = true }).ToArray();
        var games = Games.SelectMany(folder => Directory.GetFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories))
            .GroupBy(project => Path.GetDirectoryName(project)!).OrderBy(game => game.Key, StringComparer.Ordinal)
            .Select(game => (Folder: game.Key, Taken: game.SelectMany(TakenBy).Distinct().Order(StringComparer.Ordinal).ToArray())).ToArray();
        SourceText[] repo = [.. self, .. library, .. engine, .. Programs.SelectMany(folder => Files(Path.Combine(root, folder), "")), .. games.SelectMany(game => Files(game.Folder, "*")).DistinctBy(file => file.Path)];
        var watch = Stopwatch.StartNew();
        foreach (var file in repo) Tcs.Read(file.Text, file.IsLibrary);
        var reading = watch.ElapsedMilliseconds;

        var language = File.ReadAllText(Path.Combine(root, "docs", "tcs", "language.md"));
        var grammar = new Sentences(language);
        var tcs = new Tcs(library);
        var csharp = new Lazy<CSharp>(() => new CSharp(system));
        var accept = Files(Path.Combine(tests, "accept"), "");
        var all = new List<(string Name, Action<string> Run)>();
        // The longest one first, so that the others run beside it.
        all.Add(("src/tcs", name => Accept(name, self, Files(Path.Combine(root, "src", "tcs", "dotnet"), "").ToArray(), tcs, csharp.Value)));
        foreach (var file in repo) all.Add((file.NameIn(root), name => Same(name, file, grammar)));
        // Each of the programs that run is taken like a file of accept/, with the small engine that they share.
        var toy = Files(Path.Combine(tests, "run"), "").Where(file => file.IsLibrary).ToArray();
        var toyInNet = Files(Path.Combine(tests, "run", "dotnet"), "").Where(file => Path.GetFileName(file.Path) == "Engine.cs").ToArray();
        foreach (var file in Files(Path.Combine(tests, "run"), "").Where(file => !file.IsLibrary))
            all.Add(($"{file.NameIn(tests)} as a program", name => Accept(name, [.. toy, file], toyInNet, tcs, csharp.Value)));
        foreach (var file in accept) all.Add((file.NameIn(tests), name => Accept(name, file, tcs, csharp.Value, grammar)));
        var small = new List<(string Name, SourceText[] Files)>();
        var right = new List<(string Name, SourceText[] Files)>(); // those that both compilers take
        foreach (var file in Files(Path.Combine(tests, "refuse"), "").Concat(Files(Path.Combine(tests, "standard"), "")))
            foreach (var one in Case.Split(file))
            {
                var alone = file with { Text = one.Text };
                var title = $"{file.NameIn(tests)}: {one.Title}";
                if (one.Expected.Count > 0 || file.IsIn("refuse")) all.Add((title, name => Refuse(name, one, tcs)));
                else all.Add((title, name =>
                {
                    Same(name, alone, grammar);
                    Accept(name, [alone], [], tcs, csharp.Value);
                }
                    ));
                if (!Path.GetFileName(file.Path).StartsWith("parse-") && Tcs.TokensOf(one.Text).Count < MostTokens) small.Add((title, [alone]));
                if (one.Expected.Count == 0) right.Add((title, [alone]));
            }
        foreach (var file in Files(Path.Combine(tests, "programs"), ""))
            foreach (var one in Case.Split(file))
            {
                var files = one.Files();
                var title = $"{file.NameIn(tests)}: {one.Title}";
                all.Add((title, name => Play(name, files, one.Expected, tcs, csharp.Value)));
                small.Add((title, files));
                if (one.Expected.Count == 0) right.Add((title, files));
            }
        foreach (var file in Files(Path.Combine(tests, "caret"), ""))
            foreach (var one in Case.Split(file))
                all.Add(($"{file.NameIn(tests)}: {one.Title}", name =>
                {
                    foreach (var wrong in Carets.Wrong(one, tcs)) Fail(name, wrong);
                }
                ));
        foreach (var file in accept.Concat(Files(Path.Combine(tests, "refuse"), "")).Where(file => Path.GetFileName(file.Path).StartsWith("parse-")))
        {
            string[] texts = file.IsIn("accept") ? [file.Text] : [.. Case.Split(file).Select(one => one.Text.TrimStart('\n'))];
            foreach (var some in texts.Chunk(20))
                all.Add(($"{file.NameIn(tests)} cut short", name =>
                {
                    foreach (var text in some) Cut(name, text, file.IsLibrary);
                }
                ));
        }
        // No file of these folders can be one.
        all.Add(("a file that is not UTF-8", name => Judge(name, Tcs.Misread(Parse.Parser.Parse(0, new Common.SourceFile("", null, false))), [new Mistake(1, "this file is not UTF-8")])));
        // A part of the edits of one file is one test, so that a long file does not hold up the others.
        foreach (var file in accept.Where(file => file.NameIn(tests).StartsWith("accept/parse-")))
            foreach (var edits in Edits.Of(file).Concat(Some(Edits.Wrapped(file), every)).Chunk(100)) all.Add(($"edits of {file.NameIn(tests)}", name => Array.ForEach(edits, edit => Edited(name, file, edit))));
        // With a mistake in this file no edit that has it beside itself would be compared with C#.
        all.Add(("what the edits put values into", name => Accept(name, Edits.Around, tcs, csharp.Value, grammar)));
        var tcsOfEdits = new Tcs(library, goesOn: true);
        foreach (var some in small.Chunk(10))
            all.Add(($"edits of {some[0].Name} and on", name =>
            {
                foreach (var (title, files) in some)
                {
                    for (var i = 0; i < files.Length; i++)
                    {
                        var exchanged = Some(Edits.Exchanges(files[i], files), every);
                        var misnamed = Some(Edits.Misnamed(files[i]), every * Rare);
                        foreach (var edit in Edits.Of(files[i]).Concat(exchanged).Concat(misnamed)) Changed(title, files, i, edit, tcsOfEdits, csharp.Value, grammar);
                        foreach (var edit in Some(Edits.Wrapped(files[i]), every)) Changed(title, [.. files, Edits.Around], i, edit, tcsOfEdits, csharp.Value, grammar);
                    }
                    // tcs asks the engine for its IGame by name.
                    if (files.Any(file => file.Path == "lub.ref.cs")) continue;
                    foreach (var (word, other) in Some(Edits.Renames(files), every * Rare))
                        Compare($"{title}: {word} becomes {other} everywhere", [.. files.Select(file => Edits.Renamed(file, word, other))], [], tcsOfEdits, csharp.Value);
                }
            }
            ));
        void Everywhere(string title, SourceText[] files, SourceText[] engine, SourceText[] inNet, int every) => all.Add(($"names at each place of {title}", name =>
        {
            foreach (var missing in Carets.Missing([.. engine, .. files], inNet, every, tcs, csharp.Value)) Fail(name, missing);
        }
        ));
        all.Add(("names at each place of src/tcs", name =>
        {
            foreach (var missing in Carets.Missing(self, Files(Path.Combine(root, "src", "tcs", "dotnet"), "").ToArray(), every * Rare, tcs, csharp.Value)) Fail(name, missing);
        }
        ));
        foreach (var (title, files) in right) Everywhere(title, files, [], [], 1);
        foreach (var file in accept) Everywhere(file.NameIn(tests), [file], [], [], 1);
        var ofLibrary = library.SelectMany(file => Carets.NamesIn(CSharp.Read(file.Text, file.Path))).Distinct().ToArray();
        foreach (var some in right.Concat(accept.Select(file => (Name: file.NameIn(tests), Files: new[] { file }))).Chunk(20))
            all.Add(($"other names at places of {some[0].Name} and on", name =>
            {
                foreach (var (title, files) in some)
                    foreach (var untrue in Carets.Untrue(title, files, ofLibrary, every, tcs, tcsOfEdits)) Fail($"{name}: {title}", untrue);
            }
            ));
        foreach (var file in Files(Path.Combine(tests, "run"), "").Where(file => !file.IsLibrary)) Everywhere(file.NameIn(tests), [file], toy, toyInNet, 1);
        foreach (var some in small.Chunk(20))
            all.Add(($"names at edits of {some[0].Name} and on", name =>
            {
                foreach (var (title, files) in some)
                    for (var i = 0; i < files.Length; i++)
                        foreach (var wrong in Carets.Forgetful(files, i, Some(Edits.Of(files[i]), every), tcs)) Fail($"{name}: {title}", wrong);
            }
            ));
        void Namesakes(string title, SourceText[] files, SourceText[] engine, SourceText[] inNet, int every) => all.Add(($"one name for two in {title}", name =>
        {
            foreach (var one in Some(csharp.Value.Namesakes(files, [.. engine, .. inNet]), every))
                Compare($"{name}: {one.Name} becomes {one.Other}", [.. engine, .. one.In(files)], inNet, tcsOfEdits, csharp.Value);
        }
        ));
        foreach (var (title, files) in right) Namesakes(title, files, [], [], 1);
        foreach (var file in accept.Where(file => !Path.GetFileName(file.Path).StartsWith("parse-"))) Namesakes(file.NameIn(tests), [file], [], [], every * Rare);
        foreach (var file in Files(Path.Combine(tests, "run"), "").Where(file => !file.IsLibrary)) Namesakes(file.NameIn(tests), [file], toy, toyInNet, every * Rare);
        foreach (var seeds in Enumerable.Range(0, Written).Chunk(500))
            all.Add(($"written by the grammar with {seeds[0]} and on", name =>
            {
                foreach (var seed in seeds) Read(name, grammar.Write(seed), grammar);
            }
            ));
        var tokens = Files(tests, "*").Where(file => file.IsIn("accept") && file.NameIn(tests).Contains("parse-tokens") || file.NameIn(tests) == "standard/06-lexical.cs")
            .SelectMany(file => Tcs.TokensOf(file.Text).Select(token => Edits.TextAt(file, token))).Where(token => token.Length < 24).Distinct().ToArray();
        // Most of them are names, and those are alike.
        foreach (var some in tokens.Where(token => !char.IsLetter(token[0])).Concat(tokens.Where(token => char.IsLetter(token[0])).Take(20)).Concat(Sentences.Keywords).Chunk(20))
            all.Add(($"edits of the token {some[0]} and on", name =>
            {
                foreach (var text in some.SelectMany(Edits.OfToken).Distinct())
                    if (grammar.DifferentToken(text) is { } difference) Fail($"{name}: {text}", difference);
            }
            ));
        foreach (var (title, words, body) in Unsound.All)
            all.Add(($"the IL: {title}", name =>
            {
                if (Unsound.Difference(tcs, words, body) is { } difference) Fail(name, difference);
            }
            ));
        foreach (var file in Files(Path.Combine(tests, "format"), ""))
            foreach (var (title, before, after, inCSharp) in Whitespace.Examples(file))
                all.Add(($"{file.NameIn(tests)}: {title}", name =>
                {
                    if (Whitespace.Wrong(before, after, inCSharp) is { } wrong) Fail(name, wrong);
                }
                ));
        void Format(string title, SourceText[] files, int damages) => all.Add(($"format {title}", name =>
        {
            foreach (var file in files)
            {
                if (Whitespace.Difference(file) is { } difference) Fail($"{name} {file.Path}", difference);
                for (var seed = 0; seed < damages; seed++)
                    if (Whitespace.Difference(file, seed) is { } other) Fail($"{name} {file.Path} damage {seed}", other);
            }
        }
        ));
        foreach (var file in repo.Concat(accept))
            all.Add(($"format {file.NameIn(root)}", name =>
            {
                if ((Whitespace.Change(file) ?? Whitespace.Change(Windows(file))) is { } change) Fail(name, change);
            }
            ));
        foreach (var file in repo) Format($"{file.NameIn(root)} with damages", [file], 4);
        foreach (var (title, files) in right) Format(title, files, 4);
        foreach (var file in accept) Format(file.NameIn(tests), [file], 40);
        foreach (var seeds in Enumerable.Range(0, Written).Chunk(100))
            Format($"written by the grammar with {seeds[0]} and on", [.. seeds.Select(seed => grammar.Write(seed)).Where(file => Tcs.Read(file.Text, file.IsLibrary).Errors.Count == 0 && Whitespace.IsClear(file))], 2);
        for (var i = 0; i < MadeUp; i++)
        {
            var seed = i;
            all.Add(($"pack {seed}", name =>
            {
                if (Packed.Difference(seed) is { } difference) Fail(name, difference);
            }
            ));
        }

        var engineInNet = Files(Path.Combine(root, "dotnet", "Lub"), "").ToArray();
        var csharpOfEngine = new Lazy<CSharp>(() => csharp.Value.And(engineInNet));
        all.Add(("the engine", name => Accept(name, engine, [], tcs, csharpOfEngine.Value)));
        var tcsWithEngine = new Tcs([.. library, .. engine], goesOn: true);
        var csharpWithEngine = new Lazy<CSharp>(() => csharpOfEngine.Value.And(engine));
        foreach (var (title, wrong) in Stages.All)
            all.Add(($"the GPU: {title}", name =>
            {
                if (wrong(tcsWithEngine) is { } difference) Fail(name, difference);
            }
            ));
        // The errors that the lines speak of, or else both compilers take the files.
        static void Play(string name, SourceText[] files, IReadOnlyList<Mistake> expected, Tcs tcs, CSharp csharp)
        {
            if (expected.Count == 0) Accept(name, files, [], tcs, csharp);
            else Judge(name, tcs.Check(tcs.With(files)), expected);
        }
        // The files of other folders are looked at in the game that they are, so here they stand with the library, and are read once for all games that take them.
        foreach (var alike in games.GroupBy(game => string.Join("\n", game.Taken)))
        {
            var taken = alike.First().Taken.SelectMany(folder => Files(folder, "*")).ToArray();
            var tcsWithTaken = taken.Length == 0 ? tcsWithEngine : new Tcs([.. library, .. engine, .. taken], goesOn: true);
            var csharpWithTaken = new Lazy<CSharp>(() => taken.Length == 0 ? csharpWithEngine.Value : csharpWithEngine.Value.And(taken));
            foreach (var (folder, _) in alike)
                all.Add(($"{Path.GetRelativePath(root, folder).Replace('\\', '/')} as a game", name =>
                {
                    var files = Files(folder, "*").ToArray();
                    var expected = files.SelectMany(Block.ErrorsIn).ToArray();
                    Play(name, files, expected, tcsWithTaken, csharpWithTaken.Value);
                    if (expected.Length > 0) return;
                    foreach (var missing in Carets.Missing(files, [], every * Rare, tcsWithTaken, csharpWithTaken.Value)) Fail($"{name}, its names", missing);
                }
                ));
        }
        foreach (var page in Files(Path.Combine(root, "docs", "manual"), "", "*.md"))
            foreach (var block in Block.Split(page))
                all.Add(($"{page.NameIn(root)} {block.Title}", name =>
                {
                    if (block.Expected.Count == 0)
                        foreach (var file in block.Files) Same(name, file, grammar);
                    if (Tcs.Read(block.Whole.Text, false).Errors.Count == 0 && Whitespace.Change(block.Whole) is { } change) Fail(name, change);
                    Play(name, block.Files, block.Expected, tcsWithEngine, csharpWithEngine.Value);
                }
                ));
        SourceText[] inNet = [.. Files(Path.Combine(system, "dotnet"), ""), .. engineInNet];
        all.Add(("names of a game", name => AnyNames(name, library, engine, inNet, tcs, csharp.Value)));

        all.Add(("names of .NET in docs/tcs/language.md", name => Habits(name, language)));
        all.Add(("calls in an initial value in docs/tcs/language.md", name => Initials(name, language, library.Concat(engine))));

        var chosen = all.Where(test => test.Name.Contains(part)).ToArray();
        Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = Threads }, test =>
        {
            try
            {
                test.Run(test.Name);
            }
            catch (Exception exception)
            {
                Fail(test.Name, exception.ToString());
            }
        });

        // Only all tests together give all errors. Habits.cs is the table of what to write instead of a name of .NET.
        if (chosen.Length == all.Count)
            foreach (var missing in said.Missing(self.Where(file => (file.IsIn("Parse") || file.IsIn("Bind")) && Path.GetFileName(file.Path) != "Habits.cs")))
                Fail("every error stands in a test", missing);

        foreach (var failure in failures.Order().Take(MostShown)) Console.WriteLine(failure);
        if (failures.Count > MostShown) Console.WriteLine($"and {failures.Count - MostShown} more");
        Console.WriteLine($"{chosen.Length} tests, {failures.Count} failures, {watch.Elapsed.TotalSeconds:F1} s. The C# compiler was asked about {given} programs. tcs read the {repo.Length} files of the repo in {reading} ms, its first run");
        return failures.IsEmpty && chosen.Length > 0 ? 0 : 1;
    }

    static void Fail(string name, string why) => failures.Enqueue($"FAIL {name}\n  {why}");

    // The files of the folder with such a name; those of the folders in it too, when `below` is "*".
    static IEnumerable<SourceText> Files(string folder, string below, string named = "*.cs") =>
        Directory.GetFiles(folder, named, below == "*" ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .Where(path => !Path.GetRelativePath(folder, path).Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin" || part.StartsWith('.')))
            .Select(path => new SourceText(path, File.ReadAllText(path), Tcs.IsLibrary(path)))
            .ToArray();

    // The other folders that a game takes its files from, those of the folders that it takes among them.
    static IEnumerable<string> TakenBy(string project) =>
        XDocument.Load(project).Descendants("ProjectReference").Where(reference => (string?)reference.Attribute("Lub") == "Source")
            .Select(reference => Path.GetFullPath((string)reference.Attribute("Include")!, Path.GetDirectoryName(project)!))
            .SelectMany(other => TakenBy(other).Append(Path.GetDirectoryName(other)!));

    // The text as another editor would save it: with a mark in front and two characters at the end of each line.
    static SourceText Windows(SourceText file) => file with { Text = "\uFEFF" + file.Text.ReplaceLineEndings("\r\n") };

    // The same tokens without comments, on as few lines as can be, and with `between` deciding what stands between two of them.
    static SourceText Joined(SourceText file, Func<char, char, string> between)
    {
        var bytes = Encoding.UTF8.GetBytes(file.Text);
        var text = new StringBuilder();
        Span? before = null;
        foreach (var token in Tcs.TokensOf(file.Text))
        {
            // The pieces of a $"..." stand as close as they stood.
            if (before is { } last && token.Start > last.End) text.Append(between((char)bytes[last.End - 1], (char)bytes[token.Start]));
            text.Append(Encoding.UTF8.GetString(bytes[token.Start..token.End]));
            before = token;
        }
        return file with { Text = text.ToString() };
    }

    static string Close(char left, char right) => IsSign(left) == IsSign(right) ? " " : "";
    static bool IsSign(char c) => !char.IsLetterOrDigit(c) && c is not ('_' or '"' or '\'' or '$');

    static void Same(string name, SourceText file, Sentences grammar)
    {
        var parsed = Tcs.Read(file.Text, file.IsLibrary);
        if (parsed.Errors.Count > 0) Fail(name, Show(Tcs.Misread(parsed)));
        else if (Tcs.Difference(file.Text, parsed, CSharp.Read(file.Text)) is { } difference) Fail(name, difference);
        else if (grammar.Strange(file) is { } strange) Fail(name, strange);
    }

    static void Accept(string name, SourceText file, Tcs tcs, CSharp csharp, Sentences grammar)
    {
        Same(name, file, grammar);
        Same($"{name} with CR LF", Windows(file), grammar);
        Same($"{name} on one line", Joined(file, (_, _) => " "), grammar);
        Same($"{name} without spaces", Joined(file, Close), grammar);
        Accept(name, [file], [], tcs, csharp);
    }

    // The files as one program. `beside` is what only the C# compiler needs of it.
    static void Accept(string name, SourceText[] files, SourceText[] beside, Tcs tcs, CSharp csharp)
    {
        if (Compare(name, files, beside, tcs, csharp) is { Count: > 0 } mistakes) Fail(name, Show(mistakes));
    }

    // What tcs says of the program. When it takes it, the C# compiler has to take it too, and to mean the same.
    static IReadOnlyList<Mistake> Compare(string name, SourceText[] files, SourceText[] beside, Tcs tcs, CSharp csharp) =>
        tcs.Look(tcs.With(files), known =>
        {
            Interlocked.Increment(ref given);
            var trees = files.Select(file => CSharp.Read(file.Text, file.Path)).ToArray();
            var program = csharp.With([.. trees, .. beside.Select(file => CSharp.Read(file.Text, file.Path))]);
            var meaning = new Semantics(known, program);
            Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = Threads }, i =>
            {
                var file = files[i];
                var own = files.Length == 1 ? name : $"{name} {Path.GetFileName(file.Path)}";
                var errors = CSharp.Mistakes(program, trees[i], file.IsLibrary).ToArray();
                if (errors.Length > 0) Fail(own, $"the C# compiler refuses it\n  {string.Join("\n  ", errors)}");
                else if (meaning.Differences(tcs.Count + i, file.Text, trees[i]) is { Count: > 0 } differences)
                    Fail(own, $"{differences.Count} differences to C#\n  {string.Join("\n  ", differences.Take(MostShown))}");
            });
        });

    // `inNet` holds the files that only the C# compiler reads, those of the library among them.
    static void AnyNames(string name, SourceText[] system, SourceText[] engine, SourceText[] inNet, Tcs tcs, CSharp csharp)
    {
        var used = CSharp.TypeNames(system.Concat(engine).Concat(inNet).Select(file => file.Text));
        // What the language keeps for itself: a game can not have a type with such a name.
        foreach (var kept in new[] { "Exception", "Enum", "Func", "System", "Microsoft", "TinySystem", "TinyInside", "Lub", "Lubx" }) used.Remove(kept);
        foreach (var kept in used.Keys.Where(Bind.Reserved.IsType).ToArray()) used.Remove(kept);
        Try(new SourceText("Game.cs", string.Join("\n", used.Select(one => $"class {one.Key}{one.Value} {{ }}")), false));
        // What only the library uses is not in the way of a game that has the name in another namespace.
        var inside = CSharp.DeclaredIn("TinyInside", system.Concat(inNet).Select(file => file.Text));
        if (inside.Length == 0) Fail(name, "the library has no TinyInside");
        Try(
            new SourceText("Cave.cs", $"namespace Cave;\n{string.Join("\n", inside.Select(one => $"class {one} {{ }}"))}", false),
            new SourceText("Game.cs", $"using Cave;\nclass Game\n{{\n{string.Join("\n", inside.Select(one => $"    int Of{one}({one} one) => 3;"))}\n}}", false));

        void Try(params SourceText[] game)
        {
            if (tcs.Check(tcs.With([.. engine, .. game])) is { Count: > 0 } mistakes) Fail(name, Show(mistakes));
            var beside = inNet.Where(file => !file.IsIn("tcs-system")).Concat(engine).Concat(game).Select(file => CSharp.Read(file.Text, file.Path)).ToArray();
            if (csharp.Broken(beside).Take(MostShown).ToArray() is { Length: > 0 } broken) Fail(name, $"the C# compiler refuses it\n  {string.Join("\n  ", broken)}");
        }
    }

    // The first column of the table in chapter 20.1 has every name for which an error says what to write instead, and no other.
    static void Habits(string name, string language)
    {
        var rows = language.Split("### 20.1 ")[1].Split('\n').Where(line => line.StartsWith("| `"));
        var told = rows.SelectMany(row => row.Split('|')[1].Split('`').Where((_, i) => i % 2 == 1)).ToArray();
        var known = Bind.Habits.Ways.Pairs().Select(pair => pair.Key);
        if (told.Except(known).Concat(known.Except(told)).ToArray() is { Length: > 0 } other) Fail(name, $"only on one side: {string.Join(" ", other)}");
        if (told.Distinct().Count() < told.Length) Fail(name, "a name stands there twice");
    }

    // The sentence in chapter 7.1 names all that has [Initial], and nothing else.
    static void Initials(string name, string language, IEnumerable<SourceText> libraries)
    {
        var sentence = language.Split("計算だけをするもので、")[1].Split("で全部である")[0];
        var told = sentence.Split('`').Where((_, i) => i % 2 == 1).ToArray();
        var known = CSharp.MarkedInitial(libraries.Select(file => file.Text));
        if (told.Except(known).Concat(known.Except(told)).ToArray() is { Length: > 0 } other) Fail(name, $"only on one side: {string.Join(" ", other)}");
    }

    static void Refuse(string name, Case one, Tcs tcs)
    {
        var mistakes = tcs.Check(one.Text, one.IsLibrary);
        TcsOutline.Of(Tcs.Read(one.Text, one.IsLibrary).Syntax);
        if (one.Expected.Count == 0) Fail(name, "no line says //!");
        else Judge(name, mistakes, one.Expected);
        Follow(name, [new SourceText("", one.Text, one.IsLibrary)], mistakes, tcs);
    }

    // Whoever writes what an error says to write there has not that wrong there any more.
    static void Follow(string name, SourceText[] files, IReadOnlyList<Mistake> mistakes, Tcs tcs)
    {
        foreach (var mistake in mistakes)
        {
            var number = Array.FindIndex(files, file => mistake.Line > 0 && file.Path == mistake.Path);
            if (number < 0 || Advice.In(mistake, files[number]) is not { } edit) continue;
            var edited = edit.In(files[number]);
            var own = $"{name}: {edit.Of(files[number])}, as the error says";
            var behind = edit.At.Start + edit.Instead.Length;
            if (Tcs.Read(edited.Text, edited.IsLibrary) is { Errors.Count: > 0 } parsed) Fail(own, Show(Tcs.Misread(parsed)));
            else if (!CSharp.IsCastOrNumber(edited.Text, edit.At.Start, behind)) Fail(own, "that is only a part of what then stands there");
            else if (tcs.Look(tcs.With([.. files[..number], edited, .. files[(number + 1)..]]), _ => { }) is { Count: > 0 } after
                && after.Where(other => other.Path == mistake.Path && other.At.Start >= edit.At.Start && other.At.Start < behind && Advice.IsUseless(mistake, other)
                    && !mistakes.Any(one => one != mistake && one.Text == other.Text && one.At.Start >= edit.At.Start && one.At.End <= edit.At.End)).ToArray() is { Length: > 0 } still)
                Fail(own, TextsOf(still));
        }
    }

    // Each line gives as many errors as it has to, with the texts it has to have, in this order.
    static void Judge(string name, IReadOnlyList<Mistake> mistakes, IReadOnlyList<Mistake> expected)
    {
        foreach (var mistake in mistakes) said.Add(mistake.Text);
        var wrong = new List<string>();
        foreach (var line in expected.Concat(mistakes).Select(mistake => mistake.Line).Distinct().Order())
        {
            var wanted = expected.Where(mistake => mistake.Line == line).ToArray();
            var said = mistakes.Where(mistake => mistake.Line == line).ToArray();
            if (wanted.Length == said.Length && wanted.Zip(said).All(pair => pair.Second.Text.Contains(pair.First.Text))) continue;
            wrong.Add($"line {line}: expected {TextsOf(wanted)}\n    tcs says {TextsOf(said)}");
        }
        if (wrong.Count > 0) Fail(name, string.Join("\n  ", wrong));
    }

    static string TextsOf(Mistake[] mistakes) => mistakes.Length == 0 ? "nothing" : string.Join(" | ", mistakes.Select(mistake => mistake.Text));

    static string Show(IEnumerable<Mistake> mistakes) => string.Join("\n  ", mistakes.Select(mistake => $"{mistake.Path} line {mistake.Line}: {mistake.Text}".TrimStart()));

    // What tcs takes of a small program after an edit of one file is what the grammar derives, and C# with the same meaning.
    static void Changed(string name, SourceText[] files, int number, Edit edit, Tcs tcs, CSharp csharp, Sentences grammar)
    {
        var edited = edit.In(files[number]);
        if (Tcs.Read(edited.Text, edited.IsLibrary).Errors.Count > 0) return;
        var own = $"{name}: {edit.Of(files[number])}";
        SourceText[] all = [.. files[..number], edited, .. files[(number + 1)..]];
        if (Compare(own, all, [], tcs, csharp) is { Count: > 0 } mistakes) Follow(own, all, mistakes, tcs);
        else if (grammar.Strange(edited) is { } strange) Fail(own, strange);
    }

    // One in so many of them, always the same ones, but not in step with a list that comes again and again in them.
    public static IEnumerable<T> Some<T>(IEnumerable<T> all, int every) => all.Where((_, n) => ((uint)n * 2654435761u >> 12) % every == 0);

    // What the grammar derives, Parse takes, and C# reads it as the same, or the document says why not.
    static void Read(string name, SourceText written, Sentences grammar)
    {
        var parsed = Tcs.Read(written.Text, written.IsLibrary);
        foreach (var mistake in Tcs.Misread(parsed))
            if (!grammar.IsSaid(mistake.Text)) Fail($"{name}: {written.Path}", $"{mistake.Text}\n  {written.Text}");
        if (parsed.Errors.Count == 0 && Unlike(written.Text, parsed) is { } difference) Fail($"{name}: {written.Path}", $"{difference}\n  {written.Text}");
    }

    // Why C# does not read this as the same as tcs does, or null.
    static string? Unlike(string text, Layers.Parsed parsed)
    {
        var tree = CSharp.Read(text);
        // Bind finds out that the pair in ((a, b))[0] and the array in (a * [])b are no types. Parse takes them for values.
        if (CSharp.CastsToNoName(tree)) return null;
        return CSharp.FirstSyntaxError(tree) is { } error ? $"tcs takes it, the C# compiler says\n  {error}" : Tcs.Difference(text, parsed, tree);
    }

    // The text up to each of its characters, with both kinds of line ends.
    static void Cut(string name, string text, bool isLibrary)
    {
        foreach (var whole in new[] { text, text.ReplaceLineEndings("\r\n") })
            for (var end = 0; end <= whole.Length; end++)
            {
                if (end < whole.Length && char.IsLowSurrogate(whole[end])) continue;
                if (Tcs.Outside(whole[..end], isLibrary) is not { } outside) continue;
                Fail($"{name} behind ...{whole[Math.Max(0, end - 30)..end].ReplaceLineEndings("\\n")}", outside);
                return;
            }
    }

    static void Edited(string name, SourceText file, Edit edit)
    {
        var text = edit.In(file).Text;
        var parsed = Tcs.Read(text, file.IsLibrary);
        if (parsed.Errors.Count == 0)
        {
            if (Unlike(text, parsed) is { } difference) Fail(What(), difference);
        }
        else if (edit.Instead.Length == 0)
        {
            TcsOutline.Of(parsed.Syntax);
            if (parsed.Errors.Count > MostErrors) Fail(What(), Show(Tcs.Misread(parsed)));
        }

        string What() => $"{name}: {edit.Of(file)}";
    }
}

// One case of a file in refuse/, standard/ or programs/. Its lines keep the numbers they have in the file.
record Case(string Title, string Text, bool IsLibrary, IReadOnlyList<Mistake> Expected)
{
    const string Begin = "//----";
    const string Mark = "//!";
    const string BeginFile = "//-- ";

    public static IEnumerable<Case> Split(SourceText file)
    {
        var lines = file.Text.Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(Begin)).ToArray();
        for (var i = 0; i < starts.Length; i++)
        {
            var end = i + 1 < starts.Length ? starts[i + 1] : lines.Length;
            var own = lines[..end].Select((line, number) => number < starts[i] ? "" : line).ToArray();
            var expected = own.Index().SelectMany(line =>
                line.Item.Split(Mark).Skip(1).Select(text => new Mistake(line.Index + (line.Item.TrimStart().StartsWith(Mark) ? 2 : 1), text.Trim())));
            yield return new Case(lines[starts[i]][Begin.Length..].Trim(), string.Join('\n', own), file.IsLibrary, expected.ToArray());
        }
    }

    // The files of a case in programs/.
    public SourceText[] Files()
    {
        var lines = Text.Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(BeginFile)).ToArray();
        return starts.Select((start, i) =>
        {
            var path = lines[start][BeginFile.Length..].Trim();
            var own = lines[..(i + 1 < starts.Length ? starts[i + 1] : lines.Length)].Select((line, number) => number <= start ? "" : line);
            return new SourceText(path, string.Join('\n', own), Tcs.IsLibrary(path));
        }).ToArray();
    }
}
