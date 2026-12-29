// Throwaway. split <out.tcsb> [--no-lift] [--no-clamp] [--show <dir>] [--c <out.c>] <file>...: like `tcs vm`, with the draws taken apart between Bind and Emit.
using Stopwatch = System.Diagnostics.Stopwatch;
using System.IO;
using System.Linq;
using Common;
using Il;
using Layers;
using Shapes;
using Exprs = TinySystem.List<Il.Expression>;
using Stats = TinySystem.List<Il.Statement>;

namespace Splitting;

sealed record Report(string Name, string Vertex, string Fragment, int Slots, string Lists, Function Host);

sealed class Pass(Program p, bool lift, bool clamp, int native)
{
    public readonly System.Collections.Generic.List<Report> Reports = new();
    readonly TinySystem.List<Function> functions = [.. p.Functions]; readonly TinySystem.List<Home?> homes = [.. p.Homes];
    TypeId TypeNamed(string name) { for (var i = 0; i < p.Types.Count; i++) if (p.Types[i].Name == name) return new TypeId(i); throw new Refused("no type " + name); }

    public Program Run()
    {
        for (var i = 0; i < p.Functions.Count; i++) { var f = p.Functions[i]; if (f.Name == "" || f.Name.StartsWith("Lub.Gpu.")) continue; var body = Rewrite(f.Body, i); if (body != f.Body) functions[i] = new Function { Name = f.Name, Locals = f.Locals, ParameterCount = f.ParameterCount, Result = f.Result, Body = body }; }
        return new Program { Files = p.Files, Types = p.Types, Statics = p.Statics, StaticOrder = p.StaticOrder, Functions = functions, Homes = homes, Externals = p.Externals, Games = p.Games, Main = p.Main };
    }
    // No GPU: the draws stay calls of Gpu.Draw, and only what C# cannot say for every V is filled in, the mixing of its numbers.
    public Program Slow()
    {
        for (var i = 0; i < p.Functions.Count; i++)
        {
            var f = p.Functions[i]; if (!f.Name.StartsWith("Lub.Gpu.Mix<")) continue; Expression L(int k) => new LoadLocal(k, f.Locals[k].Type);
            Expression Mix(Expression a, Expression b, Expression c, TypeId t) => t == Types.Float ? Add(Add(Times(a, L(3)), Times(b, L(4))), Times(c, L(5))) : p.Types[t.Number].Shape is ValueShape s ? new NewValue([.. s.Parts.Select((q, k) => Mix(new LoadPart(a, k, q.Type), new LoadPart(b, k, q.Type), new LoadPart(c, k, q.Type), q.Type))], t) : a;
            Expression Add(Expression a, Expression b) => new Arithmetic(ArithmeticOperator.Add, NumberKind.Float, a, b); Expression Times(Expression a, Expression b) => new Arithmetic(ArithmeticOperator.Multiply, NumberKind.Float, a, b);
            functions[i] = new Function { Name = f.Name, Locals = f.Locals, ParameterCount = f.ParameterCount, Result = f.Result, Body = [new Statement(f.Body[0].At, new Return(Mix(L(0), L(1), L(2), f.Result)))] };
        }
        return new Program { Files = p.Files, Types = p.Types, Statics = p.Statics, StaticOrder = p.StaticOrder, Functions = functions, Homes = homes, Externals = p.Externals, Games = p.Games, Main = p.Main };
    }
    Stats Rewrite(Stats all, int inside)
    {
        Stats? now = null;
        for (var i = 0; i < all.Count; i++)
        {
            var s = all[i]; StatementForm to = s.Form;
            switch (s.Form)
            {
                case Evaluate { Value: Call c } when p.Functions[c.Function].Name.StartsWith("Lub.Gpu.Draw"): to = new Evaluate(Apart(c, s.At, inside)); break;
                case If x: { var (a, b) = (Rewrite(x.Then, inside), Rewrite(x.Else, inside)); if (a != x.Then || b != x.Else) to = new If(x.Condition, a, b); break; }
                case Loop x: { var a = Rewrite(x.Body, inside); if (a != x.Body) to = new Loop(x.Number, a, x.Step); break; }
                case Switch x: { var arms = x.Arms.Select(a => (a, Rewrite(a.Body, inside))).ToArray(); var other = x.Else == null ? null : Rewrite(x.Else, inside); if (other != x.Else || arms.Any(a => a.Item2 != a.a.Body)) to = new Switch(x.On, [.. arms.Select(a => new Arm(a.a.Numbers, a.Item2))], other); break; }
                default: continue;
            }
            if (to.Equals(s.Form)) continue; now ??= [.. all]; now[i] = new Statement(s.At, to);
        }
        return now ?? all;
    }

    Expression Apart(Call c, Span at, int inside)
    {
        var many = p.Functions[c.Function].Name.StartsWith("Lub.Gpu.DrawMany"); var s = new Splitter(p, lift, clamp, native); var given = new Exprs(); var place = new System.Collections.Generic.Dictionary<string, int>();
        int Take(Expression e) { given.Add(e); s.HostLocals.Add(new Local("", Types.Of(e))); return given.Count - 1; }
        var corners = Take(c.Arguments[0]); var times = many ? Take(c.Arguments[1]) : -1; var n = many ? 2 : 1;
        Fun Function(Expression e) { var f = e is NewFunc x ? x : throw new Refused("a Gpu.Draw takes its functions where it is written"); return new Fun(f.Function, f.Keeps.Select(k => { var key = Splitter.Key(k); if (!place.TryGetValue(key, out var q)) place[key] = q = Take(k); return (V)new Once(new LoadLocal(q, Types.Of(k))); }).ToArray()); }
        var (corner, pixel) = (Function(c.Arguments[n]), Function(c.Arguments[n + 1])); var options = Take(c.Arguments[n + 2]);
        var (vertex, fragment) = s.Draw(corner, pixel, many); var name = $"{p.Functions[inside].Name}#draw{Reports.Count}";

        // The CPU side: lets, the rows of the lists, the words, the draw.
        int Local(TypeId t) { s.HostLocals.Add(new Local("", t)); return s.HostLocals.Count - 1; }
        Expression Get(int l) => new LoadLocal(l, s.HostLocals[l].Type); Expression Int(int k) => new IntLiteral(k); Expression Add(Expression a, Expression b) => new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, a, b);
        var four = TypeNamed("Lub.Vec4"); var ints = TypeNamed("TinySystem.List<Lub.Vec4>"); Exprs Fours(System.Collections.Generic.IEnumerable<Expression> l) => [.. l.Chunk(4).Select(c => (Expression)new NewValue([.. c, .. Enumerable.Repeat((Expression)new FloatLiteral(0), 4 - c.Length)], four))]; var head = (s.Slots.Count + 3) / 4; Stats body = []; void Do(StatementForm f) => body.Add(new Statement(at, f)); Stats Then(params StatementForm[] fs) => [.. fs.Select(f => new Statement(at, f))]; var nothing = new Return(new NewValue([], Types.None));
        Expression few = new Compare(Relation.LessOrEqual, NumberKind.Int, Get(corners), Int(0)); if (many) few = new Or(few, new Compare(Relation.LessOrEqual, NumberKind.Int, Get(times), Int(0))); Do(new If(few, Then(nothing), []));
        foreach (var (l, e) in s.Lets) Do(new StoreLocal(l, e));
        var rows = Local(ints); if (s.Lists.Count > 0) Do(new StoreLocal(rows, new NewList([], ints)));
        foreach (var list in s.Lists)
        {
            var item = (p.Types[Types.Of(list.E).Number].Shape is ListShape listed ? listed.Item : throw new Refused("no list")); var (i, one) = (Local(Types.Int), Local(item)); Do(new StoreLocal(list.Offset, Add(new LoadCount(Get(rows)), Int(head)))); Do(new StoreLocal(i, Int(0)));
            Stats each = Then(new If(new Compare(Relation.GreaterOrEqual, NumberKind.Int, Get(i), new LoadCount(list.E)), Then(new Break(0)), []), new StoreLocal(one, new LoadItem(list.E, Get(i), item))); foreach (var row in Fours(list.Columns.Select(q => q.Word(Get(one))))) each.Add(new Statement(at, new AddItem(Get(rows), row)));
            Do(new Loop(0, each, Then(new StoreLocal(i, Add(Get(i), Int(1))))));
            Do(new If(new Compare(Relation.Equal, NumberKind.Int, new LoadCount(list.E), Int(0)), [.. Fours(list.Columns.Select(_ => (Expression)new FloatLiteral(0))).Select(r => new Statement(at, new AddItem(Get(rows), r)))], []));
        }
        var words = Local(ints); Do(new StoreLocal(words, new NewList(Fours(s.Slots), ints))); if (s.Lists.Count > 0) Do(new AddItems(Get(words), Get(rows)));
        Do(new Evaluate(new Call(s.FunctionNamed("Lub.Split.Draw"), [new StringLiteral(name), new StringLiteral(vertex), new StringLiteral(fragment), Get(corners), many ? Get(times) : Int(1), Get(words), new NewList([.. s.Textures], TypeNamed("TinySystem.List<Lub.TextureRef>")), Get(options)], Types.None))); Do(nothing);
        var host = new Function { Name = name, Locals = [.. s.HostLocals], ParameterCount = given.Count, Result = Types.None, Body = body }; functions.Add(host); homes.Add(p.Homes[inside]);
        Reports.Add(new Report(name, vertex, fragment, s.Slots.Count, string.Join(", ", s.Lists.Select(l => $"{p.Types[Types.Of(l.E).Number].Name}: {l.Columns.Count} words of each item")), host)); return new Call(functions.Count - 1, given, Types.None);
    }
}

static class Split
{
    static int Main(string[] a)
    {
        var slow = false; var (output, lift, clamp, native, show, c, files, lib, time) = (a[0], true, true, 0, (string?)null, (string?)null, new TinySystem.List<SourceFile>(), false, false);
        for (var i = 1; i < a.Length; i++) switch (a[i]) { case "--no-lift": lift = false; break; case "--no-clamp": clamp = false; break; case "--native-normalize": native = 1; break; case "--quick-normalize": native = 2; break; case "--slow": slow = true; break; case "--time": time = true; break; case "--show": show = a[++i]; break; case "--c": c = a[++i]; break; case "--lib": lib = true; break; default: files.Add(new SourceFile(a[i], File.ReadAllText(a[i]), lib || a[i].EndsWith(".ref.cs"))); lib = false; break; }
        if (Cli.Check.BindOrNull(files) is not { } program) return 1; Pass pass; Program done;
        try { pass = new Pass(program, lift, clamp, native); done = slow ? pass.Slow() : pass.Run(); } catch (Refused r) { var first = true; foreach (var (f, start) in r.Path) { if (program.Homes[f] is not { } home) continue; var file = program.Files[home.File]; var at = home.Start + start; var line = Common.Lines.At(file.LineStarts, at); System.Console.Error.WriteLine(first ? $"{file.Path}({line + 1},{at - file.LineStarts[line] + 1}): error: {r.Message}" : $"  called at {file.Path}({line + 1},{at - file.LineStarts[line] + 1})"); first = false; } return 2; }
        foreach (var line in Sound.Check(done)) { System.Console.Error.WriteLine("unsound: " + line); }
        foreach (var r in pass.Reports) { System.Console.WriteLine($"{r.Name}: {r.Slots} words before the lists; {r.Lists}"); if (show != null) { Directory.CreateDirectory(show); var n = r.Name.Replace("#", "_").Split('(')[0]; File.WriteAllText($"{show}/{n}.vs.slang", r.Vertex); File.WriteAllText($"{show}/{n}.fs.slang", r.Fragment); File.WriteAllLines($"{show}/{n}.host.txt", IlText.Lines(done, r.Host)); } }
        if (time) { var t = new System.Collections.Generic.List<double>(); for (var i = 0; i < 300; i++) { var s = Stopwatch.GetTimestamp(); new Pass(program, lift, clamp, native).Run(); t.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds); } t.Sort(); System.Console.WriteLine($"the pass: median {t[150]:F2} ms of 300 (on .NET)"); }
        if (c != null) File.WriteAllText(c, WriteC.CWriter.Write(Emit.Emitter.Join(done, [.. done.Functions.Select(f => Emit.Emitter.Emit(f))])));
        File.WriteAllBytes(output, Pack.Packer.Pack(new Live.Session { }.Take(done)).ToArray()); return 0;
    }
}
