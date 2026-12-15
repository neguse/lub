using System.Text;
using Tcs;

// The constants (const fields, enum members, parameter defaults) are a layer of their own: the binder makes them from the signatures before any body is bound,
// so no body has a say in a value or in what working the values out reports, and the bodies only read them.
public class ConstTableTests
{
    // Constants that read each other in both orders, an enum member that reads a const, a cycle (CS0110), an initializer that is not constant (CS0133),
    // and defaults of parameters: constant ones and one that is not (CS1736).
    // Main is the last declaration, so an edit of its body moves no other declaration
    private const string Program = """
        using System;
        public enum Color { Red, Green = Circle.Size + 1, Blue }
        public static class Circle
        {
            public const int Twice = Size * 2;
            public const int Size = 3;
            public const float Pi = 3.14f;
            public const string Name = "c" + "ircle";
            public const int Loop = Again + 1;
            public const int Again = Loop;
            public const int NotConstant = Make();
            public static int Make() { return 1; }
            public static int Scale(int n = -Size, Color c = Color.Blue) { return n * (int)c; }
            public static int Odd(int n = Make()) { return n; }
        }
        public static class P
        {
            public static void Main()
            {
                Console.WriteLine(Circle.Twice + Circle.Scale());
            }
        }
        """;

    [Fact]
    public void EditingOneBody_KeepsEveryConstantAndItsDiagnostics()
    {
        // The edit reads constants first inside a lambda (a trial binding drops what it reports), names others, and has an error of its own
        var edited = Program.Replace("Console.WriteLine(Circle.Twice + Circle.Scale());",
            "Func<int, int> f = x => x + Circle.Loop + Circle.NotConstant; Console.WriteLine(f(Circle.Size) + (int)Color.Green + Circle.Scale(1) + Missing);");
        Assert.NotEqual(Program, edited);
        var before = Dump(Program);
        Assert.Contains("CS0110", before);
        Assert.Contains("CS0133", before);
        Assert.Contains("CS1736", before);
        Assert.Contains("Circle.Scale(n) = int -3\n", before);
        Assert.Equal(before, Dump(edited));
    }

    // The value of every constant the program declares and the diagnostics of the constants layer
    private static string Dump(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        session.Compile();
        var c = session.Declarations!;
        var consts = session.Consts!;
        var sb = new StringBuilder();
        foreach (var t in c.Symbols.Types)
        {
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.EnumMember || m.Kind == SymKind.Field && m.IsConst) sb.Append(t.Name).Append('.').Append(m.Name).Append(" = ").Append(Value(consts.Of(m))).Append('\n');
            }
        }
        foreach (var t in c.Symbols.Types)
        {
            foreach (var m in t.Members)
            {
                if (m.Params == null) continue;
                foreach (var p in m.Params)
                {
                    if (p.HasDefault) sb.Append(t.Name).Append('.').Append(m.Name).Append('(').Append(p.Name).Append(") = ").Append(consts.HasDefault(p) ? Value(consts.Default(p)) : "no value").Append('\n');
                }
            }
        }
        foreach (var d in consts.Diagnostics) sb.Append(d).Append('\n');
        return sb.ToString();
    }

    private static string Value(ConstValue? v)
    {
        if (v == null) return "none";
        switch (v.Kind)
        {
            case ConstKind.Int: return "int " + v.I;
            case ConstKind.Float: return "float " + v.F;
            case ConstKind.Bool: return "bool " + v.B;
            case ConstKind.String: return "string " + v.S;
        }
        return v.Kind.ToString();
    }
}
