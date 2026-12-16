using Tcs;

namespace TinyCs.Tests;

// Instantiation: the closed instances of generic types and methods (Compiler/Assemble.cs), and the bound tree of a body with type arguments substituted (Compiler/Instantiate.cs)
public class InstantiateTests
{
    private const string Program = """
        using System.Collections.Generic;
        public interface IVisitor { string Visit<T>(T value); }
        public class Shower : IVisitor { public string Visit<T>(T value) { return "" + value; } }
        public class Box<T>
        {
            public T Value = default!;
            public Box<T>? Next;
            public Box(T value) { Value = value; }
            public T Get() { return Value; }
            public List<T> All() { return new List<T>(); }
            public void Put(T value) { }
            public void Put(int index) { }
        }
        public struct V { public int X; }
        public class Thing { public Thing() { } public override string ToString() { return "thing"; } }
        public static class P
        {
            public static T Id<T>(T x) { return x; }
            public static (int n, string s) Pair() { return (1, "a"); }
            public static void Main() { }
        }
        """;

    private static Compilation Bound(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session.Declarations!;
    }

    private static TypeDeclSym TypeOf(Compilation c, string name) => c.Symbols.Types.Single(t => t.Name == name);

    private static List<TypeSym> Args(params TypeSym[] args) => args.ToList();

    // ---- Identity ----

    [Fact]
    public void TheSameGenericAndArguments_AreOneType()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var box = TypeOf(c, "Box");
        var closed = instances.Decl(box, Args(TypeSym.IntType))!;
        Assert.Same(closed, instances.Decl(box, Args(TypeSym.IntType)));
        Assert.Same(closed.Closed, instances.Close(c.Interner.OfDecl(box, Args(TypeSym.IntType))));
        Assert.Equal("Box<int>", closed.Name);
        Assert.Equal("Box<int>", Names.Type(closed));
        Assert.Empty(closed.TypeParams);
        Assert.Same(box, closed.Open);
        Assert.NotSame(closed, instances.Decl(box, Args(TypeSym.StringType)));
        // The `?` of a reference type argument does not make another type, at any depth
        var ofString = instances.Decl(box, Args(TypeSym.StringType))!;
        Assert.Same(ofString, instances.Decl(box, Args(TypeSym.StringType.WithAnnotation())));
        var lists = instances.Decl(box, Args(c.Interner.ListOf(TypeSym.StringType)))!;
        Assert.Same(lists, instances.Decl(box, Args(c.Interner.ListOf(TypeSym.StringType.WithAnnotation()))));
        // A type argument that is a generic type is its closed instance
        var nested = instances.Decl(box, Args(c.Interner.OfDecl(box, Args(TypeSym.IntType))))!;
        Assert.Equal("Box<Box<int>>", nested.Name);
        Assert.Same(closed.Closed, nested.OpenArgs![0]);
    }

    [Fact]
    public void ATuple_IsTheClosedValueTuple_WhateverItsElementNames()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var named = TypeOf(c, "P").Lookup("Pair")![0].Type;
        Assert.Equal(TypeKind.Tuple, named.Kind);
        var closed = instances.Close(named);
        Assert.Equal(TypeKind.Struct, closed.Kind);
        Assert.Equal("ValueTuple<int,string>", closed.Decl!.Name);
        var unnamed = c.Interner.Tuple(Args(TypeSym.IntType, TypeSym.StringType), null);
        Assert.Same(closed, instances.Close(unnamed));
        Assert.Equal("int", closed.Decl.Lookup("Item1")![0].Type.Name);
        // The closed type is the type the tuple names
        Assert.Same(named.Canon, closed.Canon);
        Assert.Same(closed.Canon, unnamed.Canon);
        Assert.NotSame(closed.Canon, c.Interner.Tuple(Args(TypeSym.IntType, TypeSym.IntType), null).Canon);
    }

    [Fact]
    public void TheMembersOfAClosedType_AreTheMembersOfTheGeneric_WithItsArguments()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var box = TypeOf(c, "Box");
        var closed = instances.Decl(box, Args(TypeSym.IntType))!;
        Assert.Equal(box.Members.Count, closed.Members.Count);
        for (int i = 0; i < box.Members.Count; i++)
        {
            Assert.Same(box.Members[i], closed.Members[i].Open);
            Assert.Same(closed, closed.Members[i].Owner);
            Assert.Equal(i, closed.Members[i].Slot);
        }
        Assert.Same(TypeSym.IntType, closed.Lookup("Value")![0].Type);
        Assert.Same(TypeSym.IntType, closed.Lookup("Get")![0].Type);
        Assert.Same(TypeSym.IntType, closed.Ctors[0].Params![0].Type);
        Assert.Equal(TypeKind.List, closed.Lookup("All")![0].Type.Kind);
        Assert.Same(TypeSym.IntType, closed.Lookup("All")![0].Type.Elem);
        // A member whose type is the generic type itself has the closed type
        Assert.Same(closed, closed.Lookup("Next")![0].Type.Decl);
        // Two overloads that have the same parameter types once closed are told apart by the types as declared
        Assert.Equal(["Put(int:!0)", "Put(int)"], closed.Members.Where(m => m.Name.StartsWith("Put")).Select(m => Names.Method(m)).ToArray());
    }

    [Fact]
    public void AClosedGenericMethod_IsOneMemberOfItsType()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var p = TypeOf(c, "P");
        var id = p.Lookup("Id")![0];
        var closed = instances.Method(id, Args(TypeSym.IntType))!;
        Assert.Same(closed, instances.Method(id, Args(TypeSym.IntType)));
        Assert.Equal("Id<int>", closed.Name);
        Assert.Equal("Id<int>(int)", Names.Method(closed));
        Assert.Null(closed.TypeParams);
        Assert.Same(id, closed.Open);
        Assert.Same(TypeSym.IntType, closed.Type);
        Assert.Same(TypeSym.IntType, closed.Params![0].Type);
        // It is a member of its type in assemble's table: the declaration of the type is not written
        Assert.Contains(closed, instances.Members(p));
        Assert.DoesNotContain(closed, p.Members);
        Assert.Equal("Id<Box<string>>", instances.Method(id, Args(c.Interner.OfDecl(TypeOf(c, "Box"), Args(TypeSym.StringType))))!.Name);
    }

    [Fact]
    public void AClosedGenericMethodOfAnInterface_IsMadeInEveryTypeThatImplementsIt()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var visit = TypeOf(c, "IVisitor").Lookup("Visit")![0];
        var closed = instances.Method(visit, Args(TypeSym.IntType))!;
        Assert.Equal("Visit<int>", closed.Name);
        var implemented = instances.Members(TypeOf(c, "Shower")).Single(m => m.Name == "Visit<int>");
        Assert.Same(TypeOf(c, "Shower").Lookup("Visit")![0], implemented.Open);
        // A call on the class names the same instance
        Assert.Same(implemented, instances.Method(TypeOf(c, "Shower").Lookup("Visit")![0], Args(TypeSym.IntType)));
        Assert.Equal("Visit<int>(int)", Names.Method(implemented));
    }

    // ---- What stops instantiation ----

    private static string ExportError(string program)
    {
        var export = IlExport.Export([program]);
        Assert.Empty(export.Classes);
        return string.Join("\n", export.Diagnostics);
    }

    // How deep type arguments nest in an instance: a closed instance is one more than its deepest argument
    [Fact]
    public void TheDepthOfAType_IsHowDeepItsTypeArgumentsNest()
    {
        var c = Bound(Program);
        var instances = new Instances(c.Symbols.Types, c.Interner, c.Ids, c);
        var box = TypeOf(c, "Box");
        Assert.Equal(0, Instances.Depth(TypeSym.IntType));
        Assert.Equal(1, Instances.Depth(c.Interner.ListOf(TypeSym.IntType)));
        Assert.Equal(1, Instances.Depth(instances.Decl(box, Args(TypeSym.IntType))!.Closed!));
        Assert.Equal(3, Instances.Depth(instances.Decl(box, Args(c.Interner.ListOf(c.Interner.OfDecl(box, Args(TypeSym.IntType)))))!.Closed!));
    }

    // A program that names instances without end (each A<T> has an A<List<T>>) stops at the limit, with an error where the type that nests deeper is written.
    // An instance as deep as the limit is made
    [Fact]
    public void InstantiationNestedBeyondTheLimit_IsAnErrorAtTheReference()
    {
        Assert.Equal(8, Assemble.DepthLimit);
        Assert.Equal(["(2,40): error TCS1001: unsupported syntax: type arguments nested deeper than 8: A<List<List<List<List<List<List<List<List<int>>>>>>>>>"], ExportError("""
            using System.Collections.Generic;
            public class A<T> { public A<List<T>>? Next; }
            public static class P { public static A<int>? Root; public static void Main() { } }
            """).Split("\n"));
        // In a body: each call names the next instance, and the error is at the statement that names the one too deep
        Assert.Equal(["(2,60): error TCS1001: unsupported syntax: type arguments nested deeper than 8: G.Deep<List<List<List<List<List<List<List<List<int>>>>>>>>>"], ExportError("""
            using System.Collections.Generic;
            public static class G { public static int Deep<T>(int n) { return n == 0 ? 0 : Deep<List<T>>(n - 1); } }
            public static class P { public static void Main() { G.Deep<int>(3); } }
            """).Split("\n"));
        var deepest = IlExport.Export(["""
            public class Box<T> { public T Value = default!; }
            public static class P { public static Box<Box<Box<Box<Box<Box<Box<int>>>>>>>? B; public static Box<Box<Box<Box<Box<Box<Box<Box<int>>>>>>>>? C; public static void Main() { } }
            """]);
        Assert.Empty(deepest.Diagnostics);
        Assert.Contains(deepest.Classes, c => deepest.Labels.Name(c.Id) == "Box<Box<Box<Box<Box<Box<Box<Box<int>>>>>>>>");
    }

    // A closed type is named by the generic and its type arguments in C# notation, which no declaration can spell
    [Fact]
    public void AClosedName_IsNotTheNameOfADeclaredType()
    {
        var export = IlExport.Export(["""
            public class Box<T> { public T Value = default!; }
            public class Box_of_int { }
            public static class P { public static Box<int>? B; public static Box_of_int? C; public static void Main() { } }
            """]);
        Assert.Empty(export.Diagnostics);
        Assert.Contains(export.Classes, c => export.Labels.Name(c.Id) == "Box<int>");
        Assert.Contains(export.Classes, c => export.Labels.Name(c.Id) == "Box_of_int");
    }

    [Fact]
    public void AGenericTypeInANamespace_IsClosedInItsNamespace()
    {
        var export = IlExport.Export(["""
            namespace N { public class Box<T> { public T Value = default!; } public static class P { public static Box<int>? B; public static void Main() { } } }
            namespace M { public class Box<T> { public T Value = default!; } public static class Q { public static Box<int>? B; } }
            """]);
        Assert.Empty(export.Diagnostics);
        Assert.Contains(export.Classes, c => export.Labels.Name(c.Id) == "N.Box<int>");
        Assert.Contains(export.Classes, c => export.Labels.Name(c.Id) == "M.Box<int>");
    }

    // What a body cannot do for one type argument is refused for that instance, where the body is
    [Fact]
    public void WhatOneInstanceCannotDo_IsRefusedForThatInstance()
    {
        const string generic = """
            public static class G { public static string Sw<T>(T x) { return x switch { int i => "int" + i, _ => "other" }; } }
            """;
        var fine = IlExport.Export([generic + "public static class P { public static void Main() { G.Sw(1); } }"]);
        Assert.Empty(fine.Diagnostics);
        var refused = IlExport.Export([generic + "public static class P { public static void Main() { G.Sw(1); G.Sw(\"s\"); } }"]);
        Assert.Equal(["(1,59): error TCS1001: unsupported syntax: pattern variable of int on string"], refused.Diagnostics);
    }

    // ---- Substitution into a bound tree ----

    private static TypeSym T(Compilation c) => c.Interner.TypeParam("T", 0, true, false);

    private static BoundExpr Closed(Compilation c, BoundExpr open, TypeSym argument)
    {
        var closing = new Instantiator(new Instances(c.Symbols.Types, c.Interner, c.Ids, c), null, Args(argument), 0);
        var closed = closing.Value(open);
        Assert.Empty(closing.Broken);
        return closed;
    }

    private static BoundExpr Value(TypeSym type) => new LocalPlace(new LocalSym("x", type), type, BoundPos.None);

    [Fact]
    public void ABodyThatNamesNoGeneric_IsTheSameTree()
    {
        var c = Bound(Program);
        var x = new LocalSym("x", TypeSym.IntType);
        var body = new BoundBlock([
            new BoundLocalDecl(x, new BoundConst(ConstValue.OfInt(1), TypeSym.IntType, BoundPos.None), TypeSym.IntType, BoundPos.None),
            new BoundReturn(new BoundBinary(BoundBinaryOp.IntAdd, new LocalPlace(x, TypeSym.IntType, BoundPos.None), new BoundConst(ConstValue.OfInt(2), TypeSym.IntType, BoundPos.None), TypeSym.IntType, BoundPos.None), BoundPos.None),
        ]);
        Assert.Same(body, new Instantiator(new Instances(c.Symbols.Types, c.Interner, c.Ids, c), null, null, 0).Body(body));
        Assert.Same(body, new Instantiator(new Instances(c.Symbols.Types, c.Interner, c.Ids, c), null, Args(TypeSym.StringType), 0).Body(body));
    }

    [Fact]
    public void TheDefaultValueOfATypeParameter_IsTheOneOfItsArgument()
    {
        var c = Bound(Program);
        var zero = new BoundDefault(T(c), BoundPos.None);
        Assert.Equal(0, Assert.IsType<BoundConst>(Closed(c, zero, TypeSym.IntType)).Value.I);
        Assert.Equal(ConstKind.Float, Assert.IsType<BoundConst>(Closed(c, zero, TypeSym.FloatType)).Value.Kind);
        Assert.Equal(ConstKind.Bool, Assert.IsType<BoundConst>(Closed(c, zero, TypeSym.BoolType)).Value.Kind);
        Assert.Equal(ConstKind.Null, Assert.IsType<BoundConst>(Closed(c, zero, TypeSym.StringType)).Value.Kind);
        Assert.Equal(ConstKind.Null, Assert.IsType<BoundConst>(Closed(c, zero, TypeOf(c, "Thing").SelfType())).Value.Kind);
        Assert.Equal("V", Assert.IsType<BoundDefault>(Closed(c, zero, TypeOf(c, "V").SelfType())).Type.Name);
    }

    [Fact]
    public void ANewValueOfATypeParameter_IsMadeByTheArgument()
    {
        var c = Bound(Program);
        var made = new BoundNew(null, [], T(c), BoundPos.None);
        var thing = Assert.IsType<BoundNew>(Closed(c, made, TypeOf(c, "Thing").SelfType()));
        Assert.Same(TypeOf(c, "Thing").Ctors[0], thing.Ctor);
        Assert.IsType<BoundDefault>(Closed(c, made, TypeOf(c, "V").SelfType()));
        Assert.Equal(0, Assert.IsType<BoundConst>(Closed(c, made, TypeSym.IntType)).Value.I);
    }

    [Fact]
    public void TheTextOfAValueOfATypeParameter_IsTheTextOfItsArgument()
    {
        var c = Bound(Program);
        BoundExpr Text(TypeSym argument) => Closed(c, new BoundConversion(BoundConversionKind.HeldToText, Value(T(c)), TypeSym.StringType, BoundPos.None), argument);
        Assert.Equal(BoundConversionKind.IntToText, Assert.IsType<BoundConversion>(Text(TypeSym.IntType)).Kind);
        Assert.Equal(BoundConversionKind.FloatToText, Assert.IsType<BoundConversion>(Text(TypeSym.FloatType)).Kind);
        Assert.Equal(BoundConversionKind.BoolToText, Assert.IsType<BoundConversion>(Text(TypeSym.BoolType)).Kind);
        Assert.Equal(BoundConversionKind.CharToText, Assert.IsType<BoundConversion>(Text(TypeSym.CharType)).Kind);
        Assert.Equal(BoundConversionKind.HeldToText, Assert.IsType<BoundConversion>(Text(TypeSym.ObjectType)).Kind);
        // A string is its own text, and a null one the empty text
        Assert.Equal(BoundBinaryOp.StringConcat, Assert.IsType<BoundBinary>(Text(TypeSym.StringType)).Op);
        // A type that declares ToString() gives its text: the object is held once, and a null one has the empty text
        var declared = Assert.IsType<BoundSequence>(Text(TypeOf(c, "Thing").SelfType()));
        Assert.Equal("<b0>", Assert.IsType<BoundLocalDecl>(declared.Before[0]).Local.IlName);
    }

    [Fact]
    public void AConversionOfAValueOfATypeParameter_IsTheOneOfItsArgument()
    {
        var c = Bound(Program);
        BoundExpr Wide(TypeSym argument) => Closed(c, new BoundConversion(BoundConversionKind.Reference, Value(T(c)), TypeSym.ObjectType, BoundPos.None), argument);
        Assert.Equal(BoundConversionKind.Box, Assert.IsType<BoundConversion>(Wide(TypeSym.IntType)).Kind);
        Assert.Equal(BoundConversionKind.Reference, Assert.IsType<BoundConversion>(Wide(TypeSym.StringType)).Kind);
        Assert.IsType<LocalPlace>(Wide(TypeSym.ObjectType));
        BoundExpr Narrow(TypeSym argument) => Closed(c, new BoundConversion(BoundConversionKind.Cast, Value(TypeSym.ObjectType), T(c), BoundPos.None), argument);
        Assert.Equal(BoundConversionKind.Unbox, Assert.IsType<BoundConversion>(Narrow(TypeSym.IntType)).Kind);
        Assert.Equal(BoundConversionKind.Unbox, Assert.IsType<BoundConversion>(Narrow(TypeSym.FloatType)).Kind);
        Assert.Equal(BoundConversionKind.Cast, Assert.IsType<BoundConversion>(Narrow(TypeSym.StringType)).Kind);
        Assert.Equal(BoundConversionKind.Cast, Assert.IsType<BoundConversion>(Narrow(TypeOf(c, "Thing").SelfType())).Kind);
    }

    [Fact]
    public void AComparisonOfAValueOfATypeParameterWithNull_IsNeverTrueForAValue()
    {
        var c = Bound(Program);
        var none = new BoundConst(new ConstValue(ConstKind.Null), T(c), BoundPos.None);
        var test = new BoundBinary(BoundBinaryOp.RefEq, Value(T(c)), none, TypeSym.BoolType, BoundPos.None);
        Assert.Equal(BoundBinaryOp.RefEq, Assert.IsType<BoundBinary>(Closed(c, test, TypeSym.StringType)).Op);
        var lifted = Assert.IsType<BoundLifted>(Closed(c, test, TypeSym.IntType));
        Assert.Equal(TypeKind.Nullable, lifted.L.Type.Kind);
        // Two values of a type parameter are compared as objects
        var same = Assert.IsType<BoundBinary>(Closed(c, new BoundBinary(BoundBinaryOp.RefEq, Value(T(c)), Value(T(c)), TypeSym.BoolType, BoundPos.None), TypeOf(c, "Thing").SelfType()));
        Assert.Equal(TypeKind.Object, same.L.Type.Kind);
        Assert.Equal(TypeKind.Object, same.R.Type.Kind);
    }
}
