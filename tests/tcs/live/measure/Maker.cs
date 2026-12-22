using Common;
using Layers;
using Parse;
using Syntax;

namespace Measure;

// A method of the program itself.
record struct Written(int File, MethodDeclaration Method, List<StatementSyntax> Body);

// Finds places all over a program where an edit of each kind can be made. All of these leave it a program, except where the kind says otherwise.
class Maker
{
    public required List<SourceFile> Files;
    public required int Most; // of each kind
    List<FileSyntax> trees = [];
    List<List<Token>> tokens = [];
    List<Written> methods = [];
    List<Edit> edits = [];

    public List<Edit> All()
    {
        for (var i = 0; i < Files.Count; i++)
        {
            trees.Add(Parser.Parse(i, Files[i]).Syntax);
            tokens.Add(Lexer.Read(Files[i].Text).Tokens);
            if (!Files[i].IsLibrary) ReadTypes(i);
        }
        foreach (var one in Spread(methods)) InBody(one);
        foreach (var one in Spread(methods)) Take("a mistake in a body", [new Change(one.File, one.Body[0].At.Start, one.Body[0].At.Start, "nothing.Here(); ")]);
        for (var i = 0; i < Files.Count; i++)
            if (!Files[i].IsLibrary && edits.Count(edit => edit.Kind == "a line above everything") < Most) Take("a line above everything", [new Change(i, 0, 0, "// One more.\n")]);
        foreach (var one in Spread(methods.Where(one => one.Method.Access == Access.Private))) Parameter("a parameter of a private method", one);
        foreach (var one in Spread(methods.Where(one => one.Method.Access == Access.Public))) Parameter("a parameter of a public method", one);
        foreach (var one in Spread(methods)) Take("a new method", [new Change(one.File, one.Method.At.End, one.Method.At.End, "\n    static int Zz() => 1;")]);
        Declarations();
        for (var i = 0; i < Most; i++) Take("a new file", [new Change(Files.Count, 0, 0, $"namespace Zz;\n\nstatic class Zz\n{{\n    public static int Of(int a) => a + {i};\n}}\n")]);
        foreach (var one in Spread(methods)) Rename(one);
        Consts();
        Parts();
        return edits;
    }

    void Take(string kind, List<Change> changes)
    {
        edits.Add(new Edit(kind, kind == "a mistake in a body", changes));
    }

    // As many as are wanted, from the first to the last.
    List<Written> Spread(List<Written> all)
    {
        List<Written> some = [];
        var step = Math.Max(all.Count / Most, 1);
        for (var i = 0; i < all.Count && some.Count < Most; i += step) some.Add(all[i]);
        return some;
    }

    void ReadTypes(int file)
    {
        foreach (var type in trees[file].Types)
            switch (type)
            {
                case ClassDeclaration own: ReadMethods(file, own.Methods); break;
                case ValueDeclaration own: ReadMethods(file, own.Methods); break;
                case UnionDeclaration own: ReadMethods(file, own.Methods); break;
                default: break;
            }
    }

    void ReadMethods(int file, List<MethodDeclaration> all)
    {
        foreach (var method in all)
            if (method.Body is BlockSyntax block && block.Statements.Count > 0 && method.Kind != MethodKind.Operator) methods.Add(new Written(file, method, block.Statements));
    }

    void InBody(Written one)
    {
        var at = one.Body[0].At.Start;
        Take("a statement in a body", [new Change(one.File, at, at, "var zz = 1; ")]);
        foreach (var token in tokens[one.File])
            if (token.Kind == TokenKind.IntegerLiteral && token.Start >= at && token.End <= one.Method.At.End)
            {
                if (token.Text.ToIntOrNull() is { } number && number < 100) Take("a number in a body", [new Change(one.File, token.Start, token.End, $"{number + 1}")]);
                return;
            }
    }

    // A caller does not have to give it, but it is asked for it.
    void Parameter(string kind, Written one)
    {
        var list = one.Method.Signature.Parameters;
        if (list.Any(parameter => parameter.Default != null)) return;
        var at = list.Count > 0 ? list[list.Count - 1].Name.At.End : one.Method.Signature.Name.At.End + 1;
        if (one.Method.Signature.Name.Text == "Main") return;
        Take(kind, [new Change(one.File, at, at, list.Count > 0 ? ", int zz = 0" : "int zz = 0")]);
    }

    void Declarations()
    {
        for (var i = 0; i < Files.Count; i++)
        {
            if (Files[i].IsLibrary || trees[i].Types.Count == 0) continue;
            var end = Files[i].Text.ByteCount();
            if (edits.Count(edit => edit.Kind == "a new type") < Most) Take("a new type", [new Change(i, end, end, "\nrecord struct Zz(int A, int B);\n")]);
            foreach (var type in trees[i].Types)
                if (type is ClassDeclaration own && !own.IsStatic && own.Fields.Count > 0 && edits.Count(edit => edit.Kind == "a new field") < Most)
                {
                    var at = own.Fields[own.Fields.Count - 1].At.End;
                    Take("a new field", [new Change(i, at, at, "\n    int zz = 0;")]);
                }
        }
    }

    void Rename(Written one)
    {
        var name = one.Method.Signature.Name.Text;
        if (name == "Main") return;
        List<Change> changes = [];
        for (var i = 0; i < Files.Count; i++)
            if (!Files[i].IsLibrary)
                foreach (var token in tokens[i])
                    if (token.Kind == TokenKind.Name && token.Text == name) changes.Add(new Change(i, token.Start, token.End, $"{name}Zz"));
        Take("another name everywhere", changes);
    }

    void Consts()
    {
        for (var i = 0; i < Files.Count; i++)
            foreach (var type in trees[i].Types)
                if (type is ClassDeclaration own)
                    foreach (var field in own.Fields)
                        if (field.Kind == FieldKind.Const && field.Initial is { } value && Number(value) is { } old)
                            Take("the value of a const", [new Change(i, value.At.Start, value.At.End, $"{old + 1}")]);
    }

    static int? Number(ExpressionSyntax value) => value.Form switch
    {
        NumberSyntax number => number.Text.ToIntOrNull(),
        _ => null,
    };

    // Everything that makes, takes apart or compares such a value has to look again.
    void Parts()
    {
        for (var i = 0; i < Files.Count; i++)
            foreach (var type in trees[i].Types)
                if (type is ValueDeclaration own && !Files[i].IsLibrary && own.Parts.Count > 0 && edits.Count(edit => edit.Kind == "a part of a record struct") < Most)
                {
                    var last = own.Parts[own.Parts.Count - 1];
                    if (last.Default == null) Take("a part of a record struct", [new Change(i, last.Name.At.End, last.Name.At.End, ", int Zz = 0")]);
                }
    }
}
