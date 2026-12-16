using Tcs;

namespace TinyCs.Tests;

// The identity of types and entities (Compiler/Types.cs TypeTable, Compiler/Identity.cs): a compile makes each type once and compares types by their canonical object;
// every declared entity has an EntityId made from its declaration, interned in the session and compared by Hash across sessions
public class IdentityTests
{
    private const string Program = """
        using System;
        using System.Collections.Generic;
        using N;
        namespace N
        {
            public enum Color { Red, Green }
            public interface IShape { int Area(); }
            public record Point(int X, int Y);
        }
        public struct Pair<A, B> { public A First; public B Second; }
        public class Box<T> : IShape
        {
            public T Value = default!;
            public Box<T>? Next;
            public string? Label;
            public Box(T value) { Value = value; }
            public int Area() { return 1; }
            public T Get() { return Value; }
            public static Box<T> operator +(Box<T> a, Box<T> b) { return a; }
            public U Map<U>(Func<T, U> f) { return f(Value); }
            public void Put(T value) { }
            public void Put(int index) { }
            public void Put(out int index) { index = 0; }
        }
        public static class P
        {
            public static T Id<T>(T x) { return x; }
            public static S Keep<S>(S x) where S : struct { return x; }
            public static (int n, string s) Pair() { return (1, "a"); }
            public static (int, string) Unnamed() { return (2, "b"); }
            public static List<int> Ints = new List<int>();
            public static int[] Array = new int[1];
            public static int? Maybe;
            public static Func<int, int>? Twice;
            public static Dictionary<string, Color> Colors = new Dictionary<string, Color>();
            public static Pair<int, Color> Both;
            public static void Main() { }
        }
        """;

    private static Session NewSession(string program)
    {
        var session = new Session("") { KeepDeclarations = true };
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        inputs.AddTo(session);
        return session;
    }

    private static Compilation Declared(Session session)
    {
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session.Declarations!;
    }

    private static TypeDeclSym TypeOf(Compilation c, string name) => c.Symbols.Types.Single(t => t.Name == name);

    private static bool SameHash(Hash128 a, Hash128 b) => Identity.SameHash(a, b);

    // Every type the declarations of a compile name, at every depth
    private static List<TypeSym> TypesOf(Compilation c)
    {
        var all = new List<TypeSym>();
        void Add(TypeSym t)
        {
            if (all.Contains(t)) return;
            all.Add(t);
            if (t.Args != null) foreach (var a in t.Args) Add(a);
            if (t.Ret != null) Add(t.Ret);
            Add(t.WithoutAnnotation());
            Add(t.Canon);
        }
        foreach (var d in c.Symbols.Types)
        {
            Add(d.SelfType());
            foreach (var i in d.Interfaces) Add(i);
            foreach (var m in d.Members.Concat(d.Ctors))
            {
                Add(m.Type);
                foreach (var p in m.Params ?? []) Add(p.Type);
            }
        }
        return all;
    }

    [Fact]
    public void InternedTypes_AreEqualExactlyWhenTheirIdsAre()
    {
        var c = Declared(NewSession(Program));
        var types = c.Interner;
        var box = TypeOf(c, "Box");
        var p = TypeOf(c, "P");
        // A type is made once: the same parts give the same object
        Assert.Same(types.ListOf(TypeSym.IntType), types.ListOf(TypeSym.IntType));
        Assert.Same(types.OfDecl(box, [TypeSym.IntType]), types.OfDecl(box, [TypeSym.IntType]));
        Assert.Same(p.Lookup("Ints")![0].Type, types.ListOf(TypeSym.IntType));
        Assert.Same(TypeSym.StringType.WithAnnotation(), TypeSym.StringType.WithAnnotation());
        Assert.Same(box.SelfType(), box.SelfType());
        // What is written of a type does not make another type: the `?` of a reference type, tuple element names, the struct mark of a type parameter
        Assert.NotSame(box.Lookup("Label")![0].Type, TypeSym.StringType);
        Assert.Same(box.Lookup("Label")![0].Type.Canon, TypeSym.StringType);
        Assert.Same(p.Lookup("Pair")![0].Type.Canon, p.Lookup("Unnamed")![0].Type.Canon);
        var keep = p.Lookup("Keep")![0];
        Assert.True(keep.Params![0].Type.IsStructParam);
        Assert.Same(keep.Params[0].Type.Canon, types.TypeParam("S", 0, true, false));
        // A type parameter of a method is not the type parameter of a type at the same position
        Assert.NotSame(types.TypeParam("T", 0, true, false).Canon, types.TypeParam("T", 0, false, false).Canon);
        // A closed instance is the generic with its type arguments, and a tuple is the library's ValueTuple of its elements
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        Assert.Same(instances.Decl(box, [TypeSym.IntType])!.Closed!.Canon, types.OfDecl(box, [TypeSym.IntType]).Canon);
        Assert.Same(instances.Close(p.Lookup("Pair")![0].Type).Canon, p.Lookup("Unnamed")![0].Type.Canon);
        // Over every type the declarations name: two types are the same object of Canon exactly when their Ids are equal
        var all = TypesOf(c);
        Assert.True(all.Count > 40, all.Count.ToString());
        foreach (var a in all)
        {
            foreach (var b in all)
            {
                Assert.True((a.Canon == b.Canon) == SameHash(a.Id, b.Id), a.Display() + " / " + b.Display());
            }
        }
    }

    // The types a body names are interned in the session: a second compile in one session, after an edit of Main's body that binds it again (its locals are
    // new objects) and closes every instance again, finds the very objects the first one made, of a built-in type, of a library generic, of a declared class,
    // of a generic type the program closes and of a tuple. An edit of a signature declares the files again, and the types of the new symbol table are new objects
    [Fact]
    public void CompilingTwiceInOneSession_GivesTheSameTypeObjects()
    {
        const string program = """
            using System.Collections.Generic;
            public class C { public int V; }
            public class Box<T> { public T Value; public Box(T v) { Value = v; } }
            public static class P
            {
                public static void Main()
                {
                    int n = 1;
                    var list = new List<int>();
                    var c = new C();
                    var box = new Box<int>(n);
                    (int, string) pair = (n, "a");
                    System.Console.WriteLine(n + list.Count + c.V + box.Value + pair.Item1);
                }
            }
            """;
        var session = NewSession(program);
        session.ExportOnly = true;
        Assert.True(session.Compile().Ok);
        var first = Locals(session);
        session.SetSource("p.cs", program.Replace("int n = 1;", "int n = 2;"));
        Assert.True(session.Compile().Ok);
        Assert.False(session.Redeclared);
        Assert.Equal(1, session.Bound);
        var second = Locals(session);
        Assert.Equal(["n", "list", "c", "box", "pair"], first.Select(l => l.Name));
        for (int i = 0; i < first.Count; i++)
        {
            Assert.NotSame(first[i], second[i]);
            Assert.Same(first[i].Type, second[i].Type);
        }
        Assert.Same(TypeSym.IntType, second[0].Type);
        session.SetSource("p.cs", program.Replace("public int V;", "public int V; public int W;"));
        Assert.True(session.Compile().Ok);
        Assert.True(session.Redeclared);
        var third = Locals(session);
        Assert.NotSame(first[2].Type, third[2].Type);
        Assert.True(SameHash(first[2].Type.Id, third[2].Type.Id));
    }

    // The locals of P.Main as the last compile bound it
    private static List<LocalSym> Locals(Session session)
    {
        var main = session.Declarations!.Symbols.Types.Single(t => t.Name == "P").Members.Single(m => m.Name == "Main");
        return session.Bodies!.Body(main)!.Locals.Where(l => !l.IsParam && !l.IsTemp && l.Name != "").ToList();
    }

    // Every declaration of the program, with its identity
    private static List<(string Name, EntityId Id)> Entities(Compilation c)
    {
        var r = new List<(string, EntityId)>();
        foreach (var d in c.Symbols.Types)
        {
            if (c.File(d.Decl).Path != "p.cs") continue;
            r.Add((d.FullName, d.Id));
            foreach (var m in d.Members.Concat(d.Ctors))
            {
                Assert.NotNull(m.Id);
                r.Add((d.FullName + "." + m.Name + "(" + string.Join(",", (m.Params ?? []).Select(x => x.Type.Display())) + ")", m.Id!));
            }
        }
        return r;
    }

    [Fact]
    public void EveryDeclaredEntity_HasOneIdentity_MadeFromItsDeclaration()
    {
        var session = NewSession(Program);
        var first = Entities(Declared(session));
        // Distinct entities have distinct identities
        Assert.Equal(first.Count, first.Select(e => e.Id).Distinct().Count());
        Assert.Equal(first.Count, first.Select(e => e.Id.Hash).Distinct().Count());
        // Compiling again in the session gives the same objects; another session gives the same hashes
        var again = Entities(Declared(session));
        Assert.Equal(first.Select(e => e.Name), again.Select(e => e.Name));
        for (int i = 0; i < first.Count; i++) Assert.Same(first[i].Id, again[i].Id);
        var other = Entities(Declared(NewSession(Program)));
        for (int i = 0; i < first.Count; i++)
        {
            Assert.NotSame(first[i].Id, other[i].Id);
            Assert.True(SameHash(first[i].Id.Hash, other[i].Id.Hash), first[i].Name);
        }
        // A declaration added elsewhere, and another overload, change no other identity
        var added = Entities(Declared(NewSession(Program.Replace("public void Put(T value) { }", "public void Put(T value) { }\n public void Put(string s, int n) { }")
            .Replace("public record Point", "public class Other { public int Put; }\n    public record Point"))));
        foreach (var e in first) Assert.Contains(added, a => a.Name == e.Name && SameHash(a.Id.Hash, e.Id.Hash));
    }

    [Fact]
    public void AMethodsIdentity_IsItsOwnerNameAndParameters()
    {
        var c = Declared(NewSession(Program));
        var box = TypeOf(c, "Box");
        var puts = box.Lookup("Put")!;
        Assert.Equal(3, puts.Select(m => m.Id).Distinct().Count());
        var put = puts[0].Id!;
        Assert.Equal(EntityKind.Method, put.Kind);
        Assert.Same(box.Id, put.Owner);
        Assert.Equal("Put", put.DeclaredName);
        Assert.Equal(ParamMode.Out, puts[2].Id!.Params[0].Mode);
        Assert.Same(c.Ids.Method(box.Id, "Put", 0, [new ParamKey(box.SelfType().Args![0].Id, ParamMode.Value)]), put);
        // A type is owned by its namespace (none for the global one), and a generic method has its arity
        Assert.Null(box.Id.Owner);
        Assert.Equal(EntityKind.Namespace, TypeOf(c, "Color").Id.Owner!.Kind);
        Assert.Equal("N", TypeOf(c, "Color").Id.Owner!.DeclaredName);
        Assert.Equal(1, box.Lookup("Map")![0].Id!.Arity);
        // An operator is the method of its metadata name
        Assert.Equal("op_Addition", box.Lookup("op_Addition")![0].Id!.DeclaredName);
        // A redeclaration has the identity of the declaration it repeats (CS0111)
        var session = NewSession(Program.Replace("public void Put(int index) { }", "public void Put(int index) { }\n public void Put(int other) { }"));
        Assert.Contains(session.Compile().Diagnostics, d => d.Code == "CS0111");
    }

    [Fact]
    public void AClosedInstance_IsItsGenericWithTheTypeArguments()
    {
        var c = Declared(NewSession(Program));
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var box = TypeOf(c, "Box");
        var closed = instances.Decl(box, [TypeSym.IntType])!;
        Assert.Same(c.Ids.Instance(box.Id, [TypeSym.IntType.Id]), closed.Id);
        // A member of a closed type is the open member with the type's arguments, and a closed generic method adds its own
        Assert.Same(c.Ids.Instance(box.Lookup("Get")![0].Id!, [TypeSym.IntType.Id]), closed.Lookup("Get")![0].Id);
        var map = instances.Method(closed.Lookup("Map")![0], [TypeSym.StringType])!;
        Assert.Same(c.Ids.Instance(box.Lookup("Map")![0].Id!, [TypeSym.IntType.Id, TypeSym.StringType.Id]), map.Id);
        var id = TypeOf(c, "P").Lookup("Id")![0];
        Assert.Same(c.Ids.Instance(id.Id!, [TypeSym.FloatType.Id]), instances.Method(id, [TypeSym.FloatType])!.Id);
    }
}
