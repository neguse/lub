using Common;
using Il;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// Which names can stand at a place of a program that is being written. It reads the declarations like a Binder and keeps what it has made of them. Of all
// that the program does it reads one member only, the one with the place in it, and that only as far as the place. It writes no IL.
class Finder
{
    public required DeclarationReader Declared;
    public required Constants Constants;

    public static Finder Make()
    {
        var declared = DeclarationReader.Make();
        return new Finder { Declared = declared, Constants = new Constants { Declared = declared } };
    }

    // `files` is the whole program, which may have mistakes, and `cut` one of its files as far as the name that begins at byte `at` (Parser.ParseUpTo).
    public Candidates Find(List<Parsed> files, FileSyntax cut, int at)
    {
        Update(files);
        if (cut.Usings.Any(use => use.At.Start == at)) return Offers.OfNamespaces(Declared.Names, Declared.Names.Files[cut.File].Scope);
        var nothing = new Candidates([], "", false, null);
        if (cut.Types.Count == 0) return nothing;
        var last = cut.Types[cut.Types.Count - 1];
        var name = Names.HeadingOf(last).Name;
        // Of two types with one name only the first is there. For who writes in the other one, that is the one.
        if (TypeAt(cut.File, name.At) == null) Update(Alone(files, name));
        var scope = Declared.Names.Files[cut.File].Scope;
        if (TypeAt(cut.File, name.At) is not { } type || type.Head is not { } head) return nothing;
        var caret = new Caret { At = at, Declared = Declared };
        // It is gone from the start: when an answer that it gets becomes another one, nobody has to know.
        var reading = new Reading { Work = type, Backlog = Declared.Backlog, Start = at, IsGone = true };
        var contents = new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading, Caret = caret };
        ReadType(contents, new Site(scope, type.Number, VariablesAt(reading, cut.File, at, type, head)), type, last);
        return Offers.Finish(contents, caret);
    }

    // Whether most types that it knows are there no more. Each leaves something behind.
    public bool IsMostlyGone() => Declared.Names.Types.Count > 2 * Declared.Names.InOrder.Count + 100;

    void Update(List<Parsed> files)
    {
        List<DeclaredType> touched = [];
        Declared.Names.Update(files, touched);
        Declared.Update(touched);
        Constants.Update();
        Declared.Backlog.ForgetBodies();
    }

    // The program without the other types that have this name.
    static List<Parsed> Alone(List<Parsed> files, Name name)
    {
        var space = Names.SpaceOf(files[name.At.File]);
        return files.Select(file => Names.SpaceOf(file) == space && file.Syntax.Types.Any(type => IsOther(type, name)) ? file with { Syntax = Without(file.Syntax, name) } : file);
    }

    static FileSyntax Without(FileSyntax file, Name name) =>
        new FileSyntax { File = file.File, Usings = file.Usings, Namespace = file.Namespace, Types = file.Types.Where(type => !IsOther(type, name)) };

    static bool IsOther(Declaration type, Name name)
    {
        var other = Names.HeadingOf(type).Name;
        return other.Text == name.Text && other.At != name.At;
    }

    // The T's that the name can mean. Those of a method stand behind the type of its result, which can be written last.
    List<TypeId> VariablesAt(Reading reading, int file, int at, DeclaredType type, TypeHead head)
    {
        foreach (var method in type.Methods)
        {
            var signature = method.Syntax.Signature;
            if (signature.Result is { } result && result.At.File == file && result.At.Start <= at && at < signature.Name.At.Start) return Declared.VariablesOf(reading, head.Variables, signature);
        }
        return head.Variables;
    }

    void ReadType(Contents contents, Site site, DeclaredType type, Declaration declaration)
    {
        var reader = new TypeReader { Contents = contents, Site = site };
        switch (declaration)
        {
            case ClassDeclaration d:
                foreach (var one in d.Interfaces) _ = reader.Read(one, TypeUse.Interface);
                ReadMembers(contents, site, type, d.Fields, d.Methods);
                break;
            case ValueDeclaration d:
                foreach (var part in d.Parts) _ = ReadParameter(contents, site with { IsHead = true }, part, TypeUse.Field);
                ReadMembers(contents, site, type, d.Fields, d.Methods);
                break;
            case UnionDeclaration d:
                foreach (var one in d.Cases) _ = reader.Read(one, TypeUse.Case);
                ReadMembers(contents, site, type, d.Fields, d.Methods);
                break;
            case InterfaceDeclaration d:
                if (d.Methods.Count > 0) ReadMethod(contents, site, d.Methods[d.Methods.Count - 1], MethodKind.Instance, new NoBody());
                break;
            case EnumDeclaration: break;
        }
    }

    // The type whose name stands there in the whole program. null for one that can not be.
    DeclaredType? TypeAt(int file, Place name)
    {
        var known = Declared.Names.Files[file];
        var types = known.Parsed.Syntax.Types;
        for (var i = 0; i < types.Count; i++)
            if (Names.HeadingOf(types[i]).Name.At == name) return known.Types[i];
        return null;
    }

    // The place stands in the last field or in the last method, or in neither.
    void ReadMembers(Contents contents, Site site, DeclaredType type, List<FieldDeclaration> fields, List<MethodDeclaration> methods)
    {
        if (fields.Count > 0) ReadField(contents, site, type, fields[fields.Count - 1]);
        if (methods.Count == 0) return;
        var last = methods[methods.Count - 1];
        ReadMethod(contents, site, last.Signature, last.Kind, last.Body);
    }

    static void ReadField(Contents contents, Site site, DeclaredType type, FieldDeclaration field)
    {
        var reader = new TypeReader { Contents = contents, Site = site };
        var read = reader.Read(field.Type, field.Kind == FieldKind.Const ? TypeUse.Const : TypeUse.Field);
        if (field.Initial is not { } initial) return;
        var known = type.Fields.FirstOrNull(one => one.Syntax.Name.At == field.Name.At);
        ReadValue(contents, field.Kind == FieldKind.Instance ? site : site with { Variables = [] }, field.Name.At, initial, read,
            field.Kind == FieldKind.Const ? Purpose.Constant : Purpose.Initial, known is { } there ? there.Static : null);
    }

    static TypeId ReadParameter(Contents contents, Site site, ParameterSyntax parameter, TypeUse use)
    {
        var reader = new TypeReader { Contents = contents, Site = site };
        var type = reader.Read(parameter.Type, use);
        if (parameter.Default is { } value) ReadValue(contents, site, parameter.Name.At, value, type, Purpose.Constant, null);
        return type;
    }

    static void ReadValue(Contents contents, Site site, Place name, ExpressionSyntax value, TypeId type, Purpose purpose, StaticNumber? initial)
    {
        var body = BodyReader.Start(contents, site, name, purpose, type, false);
        body.Initial = initial;
        _ = Expressions.ReadAs(body, value, type);
    }

    void ReadMethod(Contents contents, Site ofType, Signature signature, MethodKind kind, Body syntax)
    {
        var site = ofType with { Variables = Declared.VariablesOf(contents.For, ofType.Variables, signature) };
        var reader = new TypeReader { Contents = contents, Site = site };
        var result = signature.Result is { } written ? reader.Read(written, TypeUse.Result) : Types.None;
        var types = signature.Parameters.Select(parameter => ReadParameter(contents, site, parameter, kind == MethodKind.Operator ? TypeUse.Operand : TypeUse.Parameter));
        var body = BodyReader.Start(contents, site, signature.Name.At, Purpose.Run, result, false);
        Bodies.DeclareParameters(body, kind, signature, types);
        // What will be a call behind the => is only a name so far.
        if (syntax is ArrowBody arrow && arrow.Value is ExpressionSyntax value && result == Types.None) _ = Expressions.Read(body, value);
        else _ = Bodies.ReadBody(body, syntax, result);
    }
}
