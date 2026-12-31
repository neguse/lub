using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The second step: what each type holds and what each method takes and gives. It looks into no body. What it reads of one declaration stands
// for as long as its text and the facts do. Then the members of each type are put together again, and that says which facts are others.
class DeclarationReader
{
    public required Names Names;
    public required TypeTable Table;
    public required Facts Facts;
    public required Backlog Backlog;
    public List<DeclaredMethod> Methods = []; // by MethodNumber
    public List<DeclaredMethod> Mains = []; // those that have ever had this name
    public List<DeclaredField> Statics = []; // by StaticNumber
    public List<KnownValue> Values = []; // by ValueNumber
    // What the later steps look at only when it has become something else.
    public bool HasOtherSizes = true; // of record structs, or a union has come
    public bool HasOtherOrder = true; // of statics
    public bool HasOtherGrowth = true; // of the types that stand for T's
    public bool HasOtherInterfaces = true; // of classes, or an interface has come
    public bool HasOtherNames = true; // of what is in the program, or types that are there no more
    List<DeclaredType> loose = [];
    bool hasOtherExtensions = false;

    // With nothing in it, and with a table of names of its own.
    public static DeclarationReader Make()
    {
        var table = TypeTable.Make();
        var facts = new Facts { Table = table };
        return new DeclarationReader { Names = new Names { Table = table, Facts = facts }, Table = table, Facts = facts, Backlog = new Backlog { } };
    }

    public void Update(List<DeclaredType> touched)
    {
        hasOtherExtensions = hasOtherExtensions || Names.HasOtherTypes;
        HasOtherOrder = HasOtherOrder || Names.HasOtherTypes;
        HasOtherInterfaces = HasOtherInterfaces || Names.HasOtherTypes;
        HasOtherNames = HasOtherNames || Names.HasOtherHeads;
        foreach (var type in touched) Match(type);
        Names.Settle();
        ReadStale();
        foreach (var type in loose) PutTogether(type);
        loose = [];
        if (hasOtherExtensions) FindExtensions();
        hasOtherExtensions = false;
    }

    void Loosen(DeclaredType type)
    {
        if (type.IsLoose) return;
        type.IsLoose = true;
        loose.Add(type);
    }

    // What has got an answer that is another one now. When it was read again already, or is there no more, nothing is left to do.
    void ReadStale()
    {
        var types = Backlog.Types;
        Backlog.Types = [];
        foreach (var type in types)
            if (type.Reading is { } reading && reading.IsStale) ReadType(type);
        var fields = Backlog.Fields;
        Backlog.Fields = [];
        foreach (var field in fields)
            if (field.Reading is { } reading && reading.IsStale) ReadField(TypeOf(field.In), field);
        var methods = Backlog.Methods;
        Backlog.Methods = [];
        foreach (var method in methods)
            if (method.Reading is { } reading && reading.IsStale) ReadMethod(TypeOf(method.In), method);
    }

    DeclaredType TypeOf(TypeNumber number) => Names.Types[number.Number] is { } type ? type : throw new Exception("nobody has declared this type");

    // ---- What the source says now, beside what it said before

    void Match(DeclaredType type)
    {
        type.IsTouched = false;
        var before = type.At;
        type.At = type.Sources.Count == 1 ? Names.PlaceOf(type.Sources[0]) : null;
        if (before is { } old && type.At is { } now && IsRight(type) && Names.Files[now.File].SaysTheSame(old, now))
        {
            MoveType(type, Names.DeclarationOf(type.Sources[0]), now.Start);
            return;
        }
        var fields = type.Fields;
        var methods = type.Methods;
        foreach (var field in fields) field.IsThere = false;
        foreach (var method in methods) method.IsThere = false;
        type.Fields = [];
        type.Methods = [];
        type.Misfits = [];
        foreach (var source in type.Sources) MatchSource(type, Names.Files[source.File], Names.DeclarationOf(source));
        foreach (var field in fields)
            if (!field.IsThere) DropField(field);
        foreach (var method in methods)
            if (!method.IsThere) DropMethod(method);
        ReadType(type);
        foreach (var field in type.Fields)
            if (field.Reading == null) ReadField(type, field);
        foreach (var method in type.Methods)
            if (method.Reading == null || method.Method is { } known && known.IsAlone != IsAlone(type, method)) ReadMethod(type, method);
    }

    // Whether all that is known of it holds, with nothing in it that is wrong only when all of it is seen together.
    static bool IsRight(DeclaredType type) => type.Reading is { } reading && !reading.IsStale && type.Misfits.Count == 0 && type.Errors.Count == 0;

    void MatchSource(DeclaredType type, FileNames file, Declaration declaration)
    {
        switch (declaration)
        {
            case ClassDeclaration d:
                MatchFields(type, file, d.Fields);
                MatchMethods(type, file, d.Methods);
                break;
            case ValueDeclaration d:
                MatchFields(type, file, d.Fields);
                MatchMethods(type, file, d.Methods);
                break;
            case UnionDeclaration d:
                MatchFields(type, file, d.Fields);
                MatchMethods(type, file, d.Methods);
                break;
            case InterfaceDeclaration d:
                for (var i = 0; i < d.Methods.Count; i++) MatchMethod(type, file, AskedOf(d, i));
                break;
            case EnumDeclaration: break;
        }
    }

    void MatchFields(DeclaredType type, FileNames file, List<FieldDeclaration> fields)
    {
        foreach (var field in fields)
            if (field.Kind == FieldKind.Instance && type.Head is { } head && head.IsStatic) Misfit(type, field.Name.At, "a static class has no objects; write static in front of the field");
            else MatchField(type, file, field);
    }

    static void Misfit(DeclaredType type, Place at, string text)
    {
        type.Misfits.Add(new Error(at, text));
    }

    // The first of this name, then the second, as they stand in the text.
    void MatchField(DeclaredType type, FileNames file, FieldDeclaration syntax)
    {
        var field = FieldFor(type, syntax);
        field.IsThere = true;
        type.Fields.Add(field);
        if (field.Reading is { } reading && file.SaysTheSame(field.Syntax.At, syntax.At))
        {
            MoveField(field, syntax);
            return;
        }
        field.Syntax = syntax;
        Backlog.Drop(field.Reading);
        field.Reading = null;
    }

    static DeclaredField FieldFor(DeclaredType type, FieldDeclaration syntax)
    {
        var all = type.FieldsByName ?? [];
        type.FieldsByName = all;
        DeclaredField? last = null;
        for (var one = all.GetOrNull(syntax.Name.Text); one is { } known; one = known.Next)
        {
            if (!known.IsThere) return known;
            last = known;
        }
        var made = new DeclaredField { In = type.Number, Syntax = syntax };
        if (last is { } before) before.Next = made;
        else all[syntax.Name.Text] = made;
        return made;
    }

    DeclaredMethod MethodFor(DeclaredType type, MethodSyntax syntax)
    {
        var name = syntax.Signature.Name.Text;
        var all = type.MethodsByName ?? [];
        type.MethodsByName = all;
        DeclaredMethod? last = null;
        for (var one = all.GetOrNull(name); one is { } known; one = known.Next)
        {
            if (!known.IsThere) return known;
            last = known;
        }
        var made = new DeclaredMethod { Number = new MethodNumber(Methods.Count), In = type.Number, Syntax = syntax };
        Methods.Add(made);
        if (name == "Main") Mains.Add(made);
        if (last is { } before) before.Next = made;
        else all[name] = made;
        return made;
    }

    // ---- What says the same as before, and may stand elsewhere. It takes the new syntax also where it has not moved: the old one of the whole
    // file can go then.

    static void MoveType(DeclaredType type, Declaration declaration, int start)
    {
        Move(type.Reading, start);
        if (type.Maker is { } maker) Move(maker.Reading, start);
        switch (declaration)
        {
            case ClassDeclaration d: MoveMembers(type, d.Fields, d.Methods); break;
            case ValueDeclaration d:
                type.PartNames = d.Parts.Select(part => part.Name);
                foreach (var value in type.Defaults)
                    if (d.Parts.FirstOrNull(part => part.Name.Text == value.Name.Text) is { } part && part.Default is { } syntax) MoveValue(value, part.Name, syntax);
                MoveMembers(type, d.Fields, d.Methods);
                break;
            case UnionDeclaration d: MoveMembers(type, d.Fields, d.Methods); break;
            case InterfaceDeclaration d:
                for (var i = 0; i < d.Methods.Count; i++) MoveMethod(type.Methods[i], AskedOf(d, i));
                break;
            case EnumDeclaration: break;
        }
    }

    static void MoveMembers(DeclaredType type, List<FieldDeclaration> fields, List<MethodDeclaration> methods)
    {
        for (var i = 0; i < fields.Count; i++) MoveField(type.Fields[i], fields[i]);
        for (var i = 0; i < methods.Count; i++) MoveMethod(type.Methods[i], SyntaxOf(methods[i]));
    }

    static void MoveField(DeclaredField field, FieldDeclaration syntax)
    {
        field.Syntax = syntax;
        var start = syntax.Name.At.Start;
        Move(field.Reading, start);
        if (field.Initial is { } initial) Move(initial.Reading, start);
        if (field.Value is { } value) MoveValue(value, syntax.Name, syntax.Initial);
    }

    static void MoveMethod(DeclaredMethod method, MethodSyntax syntax)
    {
        method.Syntax = syntax;
        var start = syntax.Signature.Name.At.Start;
        Move(method.Reading, start);
        if (method.Body is { } body) Move(body.Reading, start);
        for (var i = 0; i < syntax.Signature.Parameters.Count; i++)
            if (method.Defaults[i] is { } value) MoveValue(value, syntax.Signature.Parameters[i].Name, syntax.Signature.Parameters[i].Default);
    }

    static void Move(Reading? reading, int start)
    {
        if (reading is { } there) there.Move(start);
    }

    static void MoveValue(KnownValue value, Name name, ExpressionSyntax? syntax)
    {
        value.Name = name;
        value.Syntax = syntax;
        Move(value.Reading, name.At.Start);
    }

    void MatchMethods(DeclaredType type, FileNames file, List<MethodDeclaration> methods)
    {
        foreach (var method in methods)
        {
            var at = method.Signature.Name.At;
            if (WhyNoMethod(type, method.Kind) is { } why) Misfit(type, at, why);
            else MatchMethod(type, file, SyntaxOf(method));
        }
    }

    static MethodSyntax SyntaxOf(MethodDeclaration d) => new MethodSyntax(d.At, d.Signature, d.Kind, d.Access, d.Body, null);
    static MethodSyntax AskedOf(InterfaceDeclaration d, int i) => new MethodSyntax(null, d.Methods[i], MethodKind.Instance, Access.Public, new NoBody(), i);

    static string? WhyNoMethod(DeclaredType type, MethodKind kind) =>
        kind == MethodKind.Instance && type.Head is { } head && head.IsStatic ? "a static class has no objects; write static in front of the method" : null;

    void MatchMethod(DeclaredType type, FileNames file, MethodSyntax syntax)
    {
        var method = MethodFor(type, syntax);
        method.IsThere = true;
        type.Methods.Add(method);
        if (method.Reading != null && method.Syntax.Whole is { } before && syntax.Whole is { } now && file.SaysTheSame(before, now))
        {
            MoveMethod(method, syntax);
            return;
        }
        method.Syntax = syntax;
        Backlog.Drop(method.Reading);
        method.Reading = null;
    }

    // Of what is gone only the name is kept: the source would stay in memory for nothing.
    void DropField(DeclaredField field)
    {
        field.Syntax = field.Syntax with { Initial = null };
        Backlog.Drop(field.Reading);
        field.Reading = null;
        DropPiece(field.Initial);
        if (field.Value is { } value) DropValue(value);
    }

    void DropMethod(DeclaredMethod method)
    {
        method.Syntax = method.Syntax with { Body = new NoBody() };
        Backlog.Drop(method.Reading);
        method.Reading = null;
        DropPiece(method.Body);
        foreach (var one in method.Defaults)
            if (one is { } value) DropValue(value);
    }

    void DropPiece(Piece? piece)
    {
        if (piece is not { } gone) return;
        Backlog.Drop(gone.Reading);
        gone.Reading = null;
        gone.Written = null;
        if (gone.IsThere) Backlog.Gone.Add(gone);
        gone.IsThere = false;
    }

    // Constants gives it no value, as it has no source.
    void DropValue(KnownValue value)
    {
        value.Syntax = null;
        Renew(value);
    }

    // It is read by the step that is there for it.
    void Renew(KnownValue value)
    {
        Backlog.Drop(value.Reading);
        value.Reading = null;
        Backlog.Values.Add(value);
    }

    void RenewPiece(Piece piece)
    {
        Backlog.Drop(piece.Reading);
        piece.Reading = null;
        piece.Written = null;
        if (!piece.IsThere) Backlog.Came.Add(piece);
        piece.IsThere = true;
        Backlog.Pieces.Add(piece);
    }

    // ---- The parts of a declaration, read

    TypeReader ReaderFor(Reading reading, FileScope scope, TypeNumber type, List<TypeId> variables) => new TypeReader
    {
        Contents = new Contents { Table = Table, Facts = Facts, For = reading },
        Site = new Site(scope, type, variables),
    };

    // Everything but the fields and the methods.
    void ReadType(DeclaredType type)
    {
        Backlog.Drop(type.Reading);
        type.Reading = null;
        Loosen(type);
        type.Content = null;
        type.Interfaces = [];
        if (type.Head is not { } head || head.Kind != TypeKind.Value)
            foreach (var value in type.Defaults) DropValue(value);
        if (type.Head is not { } there) return;
        var reading = Backlog.Begin(type, Names.HeadingOf(Names.DeclarationOf(type.Sources[0])).Name.At.Start);
        type.Reading = reading;
        foreach (var source in type.Sources)
        {
            var declaration = Names.DeclarationOf(source);
            AskVariables(reading, type, there, Names.HeadingOf(declaration).Parameters);
            var reader = ReaderFor(reading, Names.Files[source.File].Scope, type.Number, there.Variables);
            // The T's stand in all that is read here.
            _ = reader.Contents.HeadOf(type.Number);
            switch (declaration)
            {
                case ClassDeclaration d: ReadInterfaces(type, d, reader); break;
                case ValueDeclaration d: ReadParts(type, d, reader); break;
                case UnionDeclaration d: ReadCases(type, d, reader); break;
                case EnumDeclaration d: ReadEnum(type, d, reading); break;
                case InterfaceDeclaration d: AskSignatures(reading, d); break;
            }
        }
        Backlog.End(reading);
    }

    void AskVariables(Reading reading, DeclaredType type, TypeHead head, List<TypeParameter> parameters)
    {
        var name = Table.NameOf(type.Number);
        for (var i = 0; i < parameters.Count; i++)
        {
            var own = parameters[i].Name;
            if (Reserved.IsType(own.Text)) reading.Wrong(own.At, WrongName(own));
            else if (own.Text == name) reading.Wrong(own.At, $"{name} is the name of the type itself");
            else if (parameters.Take(i).Any(other => other.Name.Text == own.Text)) reading.Wrong(own.At, $"there is already {Words.A(own.Text)}");
        }
    }

    void ReadInterfaces(DeclaredType type, ClassDeclaration d, TypeReader reader)
    {
        var reading = reader.Contents.For;
        foreach (var syntax in d.Interfaces)
        {
            var asked = reader.Read(syntax, TypeUse.Interface);
            if (asked == TypeTable.Unknown) continue;
            if (!reader.Contents.IsInterface(asked)) reading.Wrong(syntax.At, $"{Table.Show(asked)} is no interface; a class only implements interfaces");
            else if (type.Interfaces.Any(other => reader.Contents.Bare(other) == reader.Contents.Bare(asked))) reading.Wrong(syntax.At, $"{Table.Show(asked)} stands here twice");
            else if (type.Interfaces.FirstOrNull(other => MayMeet(other, asked)) is { } like)
                reading.Wrong(syntax.At, $"{Table.Show(like)} and {Table.Show(asked)} may become the same; an interface with a type parameter in it stands here once");
            else type.Interfaces.Add(asked);
        }
    }

    // Whether the T's of the class could make one of the two. C# looks closer and lets IBox<T> stand beside IBox<List<T>>.
    bool MayMeet(TypeId a, TypeId b) =>
        Table.Of(a) is Declared x && Table.Of(b) is Declared y && x.Type == y.Type && (Table.IsOpen(a) || Table.IsOpen(b));

    void ReadParts(DeclaredType type, ValueDeclaration d, TypeReader reader)
    {
        List<ValuePart> parts = [];
        HashSet<string> withDefault = [];
        foreach (var part in d.Parts)
        {
            var read = reader.Read(part.Type, TypeUse.Field);
            ValueNumber? number = null;
            if (part.Default is { } syntax && !withDefault.Contains(part.Name.Text))
            {
                withDefault.Add(part.Name.Text);
                number = SetDefault(DefaultOf(type, part.Name), part.Name, syntax, read, reader.Site with { IsHead = true });
            }
            parts.Add(new ValuePart(part.Name.Text, read, number));
        }
        foreach (var value in type.Defaults)
            if (!withDefault.Contains(value.Name.Text)) DropValue(value);
        type.PartNames = d.Parts.Select(part => part.Name);
        AskDefaults(reader.Contents.For, d.Parts, "part");
        type.Content = new ValueContent(parts, false);
        AskSelf(type, d.Heading, reader.Contents.For);
    }

    // How much one holds is wrong here already, and not only where one is used.
    static void AskSelf(DeclaredType type, Heading heading, Reading reading)
    {
        if (type.Head is { } head) reading.Mentions = Few.With(reading.Mentions, new Mention(head.Self, heading.Name.At));
    }

    KnownValue DefaultOf(DeclaredType type, Name name)
    {
        if (type.Defaults.FirstOrNull(one => one.Name.Text == name.Text) is { } known) return known;
        var value = NewValue(name, false);
        type.Defaults.Add(value);
        return value;
    }

    KnownValue NewValue(Name name, bool isConst)
    {
        var number = Facts.AddValue();
        var value = new KnownValue { Number = number, Fact = Facts.ValueOf(number), Name = name, IsConst = isConst };
        Values.Add(value);
        return value;
    }

    ValueNumber SetDefault(KnownValue value, Name name, ExpressionSyntax? syntax, TypeId type, Site site)
    {
        value.Name = name;
        value.Syntax = syntax;
        // Until it has been read again it has no value: that of before is none of this type, and others may be read first.
        if (value.Type != type) value.Fact.Set(new NoConstant());
        value.Type = type;
        value.Site = site;
        Renew(value);
        return value.Number;
    }

    static void AskDefaults(Reading reading, List<ParameterSyntax> parameters, string what)
    {
        var isLeftOut = false;
        foreach (var parameter in parameters)
        {
            if (parameter.Default != null) isLeftOut = true;
            else if (isLeftOut) reading.Wrong(parameter.Name.At, $"a {what} without a value stands in front of those that have one");
        }
    }

    void ReadCases(DeclaredType type, UnionDeclaration d, TypeReader reader)
    {
        List<TypeId> cases = [];
        HashSet<TypeId> bare = [];
        foreach (var syntax in d.Cases)
        {
            var one = reader.Read(syntax, TypeUse.Case);
            if (one == TypeTable.Unknown) continue;
            if (reader.Contents.NoCase(one) is { } why) reader.Contents.For.Wrong(syntax.At, why);
            else if (bare.Contains(reader.Contents.Bare(one))) reader.Contents.For.Wrong(syntax.At, $"{Table.Show(one)} is a case already");
            else
            {
                cases.Add(one);
                bare.Add(reader.Contents.Bare(one));
            }
        }
        type.Content = new UnionContent(cases);
        AskSelf(type, d.Heading, reader.Contents.For);
    }

    static void ReadEnum(DeclaredType type, EnumDeclaration d, Reading reading)
    {
        List<EnumName> names = [];
        HashSet<string> known = [];
        Dictionary<int, string> ofNumber = [];
        var next = 0;
        foreach (var member in d.Members)
        {
            var name = member.Name;
            if (member.Number is { } number) next = NumberOf(reading, number) ?? next;
            else if (next == int.MinValue) reading.Wrong(name.At, "the name in front of it has the highest number there is; write one here too");
            if (name.Text == "value__") reading.Wrong(name.At, WrongName(name));
            if (known.Contains(name.Text)) reading.Wrong(name.At, $"there is already {Words.A(name.Text)}");
            else if (ofNumber.GetOrNull(next) is { } same) reading.Wrong(name.At, $"{same} has the number {next} already, and each name has its own");
            else
            {
                known.Add(name.Text);
                ofNumber[next] = name.Text;
                names.Add(new EnumName(name.Text, next));
            }
            next++;
        }
        type.Content = new EnumContent(names);
    }

    static int? NumberOf(Reading reading, WrittenNumber syntax)
    {
        if (Literals.Read(syntax.Text, syntax.IsNegative) is { } known && known is int fits) return fits;
        reading.Wrong(syntax.At, "the number of a name is a whole number of the kind int");
        return null;
    }

    static void AskSignatures(Reading reading, InterfaceDeclaration d)
    {
        foreach (var signature in d.Methods)
        {
            if (signature.TypeParameters.Count > 0) reading.Wrong(signature.TypeParameters[0].Name.At, "a method of an interface has no type parameters");
            foreach (var parameter in signature.Parameters)
                if (parameter.Default is { } value) reading.Wrong(value.At, "a method of an interface has no values for what is left out");
        }
    }

    // ---- A field

    void ReadField(DeclaredType type, DeclaredField field)
    {
        Backlog.Drop(field.Reading);
        Loosen(type);
        var syntax = field.Syntax;
        var reading = Backlog.Begin(field, syntax.Name.At.Start);
        field.Reading = reading;
        if (type.Head is not { } head) return;
        var reader = ReaderFor(reading, Names.Files[syntax.At.File].Scope, type.Number, head.Variables);
        _ = reader.Contents.HeadOf(type.Number);
        field.Type = reader.Read(syntax.Type, TypeUse.Field);
        var isPlain = field.Type != TypeTable.Unknown && (Table.Of(field.Type) is Plain || reader.Contents.IsEnum(field.Type));
        var isConst = syntax.Kind == FieldKind.Const;
        if (syntax.Kind != FieldKind.Instance && head.Variables.Count > 0)
            reading.Wrong(syntax.Name.At, "a type with type parameters has no static fields and no consts; put them into a static class");
        if (isConst && !isPlain && field.Type != TypeTable.Unknown) reading.Wrong(syntax.Type.At, "a const is a number, a bool, a string or a name of an enum; write static readonly");
        if (syntax.Kind == FieldKind.StaticReadonly && isPlain) reading.Wrong(syntax.Name.At, $"write const for {Table.A(field.Type)}");
        // The T's of the type say nothing in here, as there are none.
        var site = reader.Site with { Variables = [] };
        if (isConst)
        {
            var value = field.Value ?? NewValue(syntax.Name, true);
            field.Value = value;
            _ = SetDefault(value, syntax.Name, syntax.Initial, isPlain ? field.Type : TypeTable.Unknown, site);
        }
        else if (field.Value is { } gone) DropValue(gone);
        if (syntax.Kind == FieldKind.Static || syntax.Kind == FieldKind.StaticReadonly)
        {
            if (field.Static == null)
            {
                field.Static = new StaticNumber(Statics.Count);
                Statics.Add(field);
            }
            var initial = field.Initial ?? new Piece { Of = field };
            field.Initial = initial;
            RenewPiece(initial);
        }
        else DropPiece(field.Initial);
        Backlog.End(reading);
    }

    // ---- A method

    // Whether it is the only one of its name. Of the operators none is, as their names say too little.
    static bool IsAlone(DeclaredType type, DeclaredMethod method)
    {
        if (method.Syntax.Kind == MethodKind.Operator) return false;
        for (var one = (type.MethodsByName ?? []).GetOrNull(method.Syntax.Signature.Name.Text); one is { } known; one = known.Next)
            if (known.IsThere && known != method) return false;
        return true;
    }

    void ReadMethod(DeclaredType type, DeclaredMethod method)
    {
        // Its text can be the same, when only an answer or another method of its name has changed.
        var isNew = method.Reading == null;
        Backlog.Drop(method.Reading);
        Loosen(type);
        var syntax = method.Syntax;
        var signature = syntax.Signature;
        var name = signature.Name;
        var reading = Backlog.Begin(method, name.At.Start);
        method.Reading = reading;
        if (type.Head is not { } head) return;
        var variables = VariablesOf(reading, head.Variables, signature);
        var reader = ReaderFor(reading, Names.Files[name.At.File].Scope, type.Number, variables);
        _ = reader.Contents.HeadOf(type.Number);
        List<Parameter> parameters = [];
        for (var i = 0; i < signature.Parameters.Count; i++)
        {
            var parameter = signature.Parameters[i];
            var own = parameter.Name;
            if (parameters.Any(other => other.Name == own.Text)) reading.Wrong(own.At, $"there are two parameters {own.Text}");
            if (variables.Any(variable => Table.Show(variable) == own.Text)) reading.Wrong(own.At, $"{own.Text} is a type parameter");
            var read = reader.Read(parameter.Type, syntax.Kind == MethodKind.Operator ? TypeUse.Operand : TypeUse.Parameter);
            if (i == method.Defaults.Count) method.Defaults.Add(null);
            ValueNumber? number = null;
            if (parameter.Default is { } value)
            {
                var held = method.Defaults[i] ?? NewValue(own, false);
                method.Defaults[i] = held;
                number = SetDefault(held, own, value, read, reader.Site);
            }
            else if (method.Defaults[i] is { } gone) DropValue(gone);
            parameters.Add(new Parameter(own.Text, read, number));
        }
        for (var i = signature.Parameters.Count; i < method.Defaults.Count; i++)
            if (method.Defaults[i] is { } gone) DropValue(gone);
        method.BareTypes = parameters.Select(parameter => reader.Contents.Bare(parameter.Type));
        AskDefaults(reading, signature.Parameters, "parameter");
        var made = new Method
        {
            Number = method.Number,
            Name = name.Text,
            In = type.Number,
            Kind = syntax.Kind,
            Access = syntax.Kind == MethodKind.Operator ? Access.Public : syntax.Access,
            Variables = variables,
            OwnVariables = signature.TypeParameters.Count,
            Parameters = parameters,
            Result = signature.Result is { } written ? reader.Read(written, TypeUse.Result) : Types.None,
            HasBody = syntax.Body is not NoBody,
            Asked = syntax.Asked,
            IsForInitial = signature.IsForInitial || head.IsForInitial,
            IsAlone = IsAlone(type, method),
        };
        if (syntax.Kind == MethodKind.Extension) AskExtension(reader.Contents, head, made, name);
        if (syntax.Kind == MethodKind.Operator) AskOperator(reading, head, made, signature);
        // On .NET a game stands in the assembly of the library, and C# would see this where the game calls an extension method of its own that has its name.
        if (syntax.Kind != MethodKind.Static && syntax.Access == Access.Internal)
            reading.Wrong(name.At, $"an internal method is static{(syntax.Kind == MethodKind.Extension ? " and no extension method" : "")}; it takes the object as a parameter");
        var isOther = method.Method is not { } before || !Alike.Methods(before, made);
        if (isOther) SetMethod(method, made);
        if (made.HasBody)
        {
            var body = method.Body ?? new Piece { Of = method };
            method.Body = body;
            if (isNew || isOther) RenewPiece(body);
        }
        else
        {
            // The one that had its name before may have had a body, and an empty piece would stand for a wrong one.
            DropPiece(method.Body);
            method.Body = null;
        }
        Backlog.End(reading);
    }

    // What a method that is written in C is called there, with these types for its T's.
    public string NameInC(Method method, List<TypeId> arguments)
    {
        var space = TypeOf(method.In).Space;
        var name = $"{(space == "" ? "" : $"{space}_")}{Table.NameOf(method.In)}_{method.Name}";
        return method.IsAlone || method.Parameters.Count == 0 ? name : $"{name}_{Table.Short(Table.Fill(method.Parameters[0].Type, arguments))}";
    }

    // For as long as its name in the program stays, only what is made of it has to be written again.
    void SetMethod(DeclaredMethod method, Method made)
    {
        if (method.Method is { } old && old.IsAlone && made.IsAlone && old.HasBody == made.HasBody && old.Variables.Count == made.Variables.Count && old.OwnVariables == made.OwnVariables)
        {
            if (method.Entry is { } entry) Backlog.Entries.Add(entry);
            foreach (var (_, one) in (method.Entries ?? []).Pairs()) Backlog.Entries.Add(one);
        }
        else if (method.Method != null) HasOtherNames = true;
        method.Method = made;
    }

    // The T's of the type, and behind them its own.
    public List<TypeId> VariablesOf(Reading reading, List<TypeId> ofType, Signature signature)
    {
        List<TypeId> variables = [.. ofType];
        foreach (var parameter in signature.TypeParameters)
        {
            var own = parameter.Name;
            if (variables.Any(other => Table.Show(other) == own.Text)) reading.Wrong(own.At, $"there is already {Words.A(own.Text)}");
            if (Reserved.IsType(own.Text)) reading.Wrong(own.At, WrongName(own));
            variables.Add(Table.MakeVariable(variables.Count, own.Text, parameter.Constraint));
        }
        return variables;
    }

    void AskExtension(Contents contents, TypeHead head, Method method, Name name)
    {
        if (method.Parameters.Count == 0) return;
        var extended = method.Parameters[0].Type;
        if (Table.Of(extended) is Variable) contents.For.Wrong(name.At, "an extension method for every type is not possible; name a type behind this");
        if (!head.IsLibrary && Reserved.IsExtension(name.Text, contents, extended)) contents.For.Wrong(name.At, WrongName(name));
    }

    void AskOperator(Reading reading, TypeHead head, Method method, Signature signature)
    {
        var at = signature.Name.At;
        if (signature.Parameters.FirstOrNull(parameter => parameter.Default != null) is { } left) reading.Wrong(left.Name.At, "an operator takes both sides; no value stands for one");
        if (!method.Parameters.Any(parameter => parameter.Type == head.Self || parameter.Type == TypeTable.Unknown))
            reading.Wrong(at, $"one side of the operator is {Table.A(head.Self)}");
    }

    static string WrongName(Name name) => $"{name.Text} is a name that C# gives by itself; take another one";

    // ---- All members of a type, put together: what each name means, and which facts are others now

    void PutTogether(DeclaredType type)
    {
        type.IsLoose = false;
        var facts = type.Facts;
        if (type.Head is not { } head)
        {
            SetErrors(type, []);
            _ = facts.Content.Set(null);
            HasOtherSizes = HasOtherSizes || type.HasSize;
            type.HasSize = false;
            _ = facts.Interfaces.Set([]);
            facts.Required.Set([]);
            _ = facts.Order.Set([]);
            facts.SetMembers([]);
            SetExtensions(type, []);
            DropPiece(type.Maker);
            type.MakerFields = [];
            return;
        }
        var members = Members.Of(Table, type, head);
        SetErrors(type, members.Errors);
        type.Content = head.Kind switch
        {
            TypeKind.Class => new ClassContent(members.Fields, type.FieldCount),
            TypeKind.Interface => new InterfaceContent(members.Asked),
            TypeKind.Value => type.Content is ValueContent x ? x with { HasOperators = members.HasOperators } : type.Content,
            TypeKind.Union or TypeKind.Enum => type.Content,
        };
        var wasValue = type.HasSize;
        type.HasSize = type.Content is ValueContent or UnionContent;
        if (facts.Content.Set(type.Content))
        {
            HasOtherSizes = HasOtherSizes || wasValue || type.HasSize;
            HasOtherGrowth = HasOtherGrowth || head.Variables.Count > 0;
        }
        if (facts.Interfaces.Set(type.Interfaces))
        {
            HasOtherInterfaces = true;
            HasOtherGrowth = HasOtherGrowth || head.Variables.Count > 0;
        }
        facts.Required.Set(members.Required);
        if (facts.Order.Set(members.Statics)) HasOtherOrder = true;
        facts.SetMembers(members.ByName);
        SetExtensions(type, members.Extensions);
        SetMaker(type, head);
    }

    void SetErrors(DeclaredType type, List<Error> errors)
    {
        if (type.Errors.Count > 0) Backlog.WrongDeclarations--;
        if (errors.Count > 0) Backlog.WrongDeclarations++;
        type.Errors = errors;
    }

    // All initial values in the objects of a class are one piece, under the name of the class.
    void SetMaker(DeclaredType type, TypeHead head)
    {
        if (head.Kind != TypeKind.Class || head.IsStatic)
        {
            DropPiece(type.Maker);
            type.MakerFields = [];
            return;
        }
        var at = Names.HeadingOf(Names.DeclarationOf(type.Sources[0])).Name.At;
        List<MakerField> fields = [];
        foreach (var field in type.Fields)
            if (field.Syntax.Kind == FieldKind.Instance && field.Syntax.Initial != null && field.Reading is { } reading)
                fields.Add(new MakerField(field.Number, reading, field.Syntax.Name.At.Start - at.Start));
        var maker = type.Maker ?? new Piece { Of = type };
        type.Maker = maker;
        if (maker.Reading is { } made && maker.Written is { } written && written.Name.File == at.File && Alike.All(type.MakerFields, fields, (one, other) => one == other))
        {
            made.Move(at.Start);
            return;
        }
        type.MakerFields = fields;
        RenewPiece(maker);
    }

    // ---- Which types have an extension method of a name

    void SetExtensions(DeclaredType type, List<string> names)
    {
        if (Alike.Names(type.Extensions, names)) return;
        type.Extensions = names;
        hasOtherExtensions = true;
    }

    void FindExtensions()
    {
        Dictionary<string, Dictionary<string, List<TypeNumber>>> all = [];
        foreach (var type in Names.InOrder)
            foreach (var name in type.Extensions)
            {
                if (!all.ContainsKey(type.Space)) all[type.Space] = [];
                var inside = all[type.Space];
                if (!inside.ContainsKey(name)) inside[name] = [];
                inside[name].Add(type.Number);
            }
        Facts.SetExtensions(all);
    }
}
