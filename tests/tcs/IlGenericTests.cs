using Tcs;
namespace TinyCs.Tests;

public class IlGenericTests
{
    [Fact]
    public void RecursiveClosedReferencesShareOneSpecialization()
    {
        var program = IlExport.Export(["""
            public class Node<T> { public T Value; public Node<T> Next; }
            public class Use { public static Node<int> Root = new Node<int>(); }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Equal(2, program.Classes.Count);
        var labels = program.Labels;
        var node = program.Classes.Single(c => labels.Name(c.Id) != "Use");
        Assert.Equal(labels.Name(node.Id), IlType.Text(node.Fields[1].Type, labels));
    }

    [Fact]
    public void ClosedClassesSpecializeFieldsAndMethods()
    {
        var program = IlExport.Export(["""
            public class Box<T> {
                public T Value;
                public Box(T value) { Value = value; }
                public T Read() => Value;
            }
            public class Use {
                public static int Read() => new Box<int>(7).Read();
                public static float Other() => new Box<float>(1.5f).Read();
            }
            """]);
        Assert.Empty(program.Diagnostics);
        var labels = program.Labels;
        Assert.DoesNotContain(program.Classes, c => labels.Name(c.Id) == "Box");
        var boxes = program.Classes.Where(c => c.Fields.Count == 1).ToArray();
        Assert.Equal(2, boxes.Length);
        Assert.Contains(boxes, c => IlType.Text(c.Fields[0].Type, labels) == "int");
        Assert.Contains(boxes, c => IlType.Text(c.Fields[0].Type, labels) == "float");
        Assert.All(boxes, c => Assert.Equal(IlType.Text(c.Fields[0].Type, labels), IlType.Text(c.Methods.Single().ReturnType, labels)));
    }

    private const string BoxAndId = """
        public class Box<T> { public T Value; }
        public struct Pair<A, B> { public A First; public B Second; }
        """;

    private static string[] ClosedNames(string use)
    {
        var program = IlExport.Export([BoxAndId + use]);
        Assert.Empty(program.Diagnostics);
        var labels = program.Labels;
        var names = new List<string>();
        foreach (var c in program.Classes) names.Add(labels.Name(c.Id));
        foreach (var s in program.Structs) names.Add(labels.Name(s.Id));
        foreach (var c in program.Classes)
        {
            foreach (var m in c.Methods) names.Add(labels.Name(c.Id) + "." + labels.Name(m.Id));
        }
        return names.ToArray();
    }

    // The name of a closed type or method comes from the generic declaration and its type arguments alone
    [Fact]
    public void ClosedNamesComeFromTheDeclarationAndTheTypeArguments()
    {
        var names = ClosedNames("""
            public class Use {
                public static Box<int> A = new Box<int>();
                public static Pair<int, Box<string>> B;
                public static (int, float) C;
                public static int[] D = Id<int[]>(new int[1]);
                public static T Id<T>(T x) => x;
            }
            """);
        Assert.Contains("Box<int>", names);
        Assert.Contains("Box<string>", names);
        Assert.Contains("Pair<int,Box<string>>", names);
        Assert.Contains("System.ValueTuple<int,float>", names);
        Assert.Contains("Use.Id<int[]>(int[])", names);
    }

    // Another closed type or method that appears earlier in the program does not rename the ones that were there
    [Fact]
    public void ClosedNamesDoNotDependOnWhatElseIsClosed()
    {
        const string use = """
                public static Box<int> Keep = new Box<int>();
                public static int Call() => Id<int>(1);
                public static T Id<T>(T x) => x;
            }
            """;
        var before = ClosedNames("public class Use {\n" + use);
        var after = ClosedNames("public class Use {\n    public static Box<string> Extra;\n    public static float Other() => Id<float>(1f);\n" + use);
        Assert.All(before, name => Assert.Contains(name, after));
    }

    // A closed type is named in C# notation (`Box<A>`), which a declared type cannot spell
    [Fact]
    public void ClosedNamesAreNotTheNamesOfDeclaredTypes()
    {
        var program = IlExport.Export(["""
            public class A { }
            public class Box_of_A { }
            public class Box<T> { public T Value; }
            public class Use { public static Box<A> X = new Box<A>(); public static Box_of_A Y = new Box_of_A(); }
            """]);
        Assert.Empty(program.Diagnostics);
        Assert.Contains(program.Classes, c => program.Labels.Name(c.Id) == "Box<A>");
        Assert.Contains(program.Classes, c => program.Labels.Name(c.Id) == "Box_of_A");
    }
}
