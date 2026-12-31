using Common;
using Il;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// All names that can stand at a caret. Where a reader looks up one name, a function here goes over everything that it could find.
static class Offers
{
    // ---- A name alone: the locals, the last one first, then the members of the own type, then the types

    public static void OfValue(BodyReader body, Caret caret)
    {
        caret.InValue = body;
        for (BodyReader? around = body; around is { } reader; around = reader.Around) AddLocals(reader, caret);
        AddOwn(body, caret);
        // A statement can begin with any type, in front of a new local. Elsewhere a type is there for what stands behind its point, or as a cast of a number.
        foreach (var variable in body.Where().Variables)
            if (caret.IsStatement) AddBuiltIn(caret, body.Table().Short(variable), CandidateKind.TypeParameter);
        foreach (var type in TypesIn(caret, body.Where().Scope))
        {
            var canName = CanName(body, type);
            if (canName) caret.Named.Add(type.Number);
            if (canName && HasOfType(body, type) || caret.IsStatement && type.Head is { } head && !head.IsStatic) AddType(caret, type);
        }
        foreach (var name in TypeReader.PlainNames)
            if (caret.IsStatement || TypeReader.PlainNamed(name) is { } plain && Numbers.KindOf(plain) != null) AddBuiltIn(caret, name, CandidateKind.BuiltIn);
        if (body.Purpose == Purpose.Run) AddBuiltIn(caret, Known.Enum, CandidateKind.BuiltIn);
    }

    // Whether its name can stand in front of a point here.
    static bool CanName(BodyReader body, DeclaredType type) =>
        type.Head is { } head && Lookup.CanMeanType(body, body.Table().NameOf(type.Number), head.Variables.Count);

    // Whether the body can use something that stands behind that point.
    static bool HasOfType(BodyReader body, DeclaredType type) =>
        IsEnum(type) || type.Fields.Any(field => CanRead(body, type, field, false, true)) || type.Methods.Any(method => method.Method is { } made && IsOfType(made) && CanCall(body, made));

    static bool IsEnum(DeclaredType type) => type.Head is { } head && head.Kind == TypeKind.Enum;
    static bool IsOfType(Method method) => method.Kind != MethodKind.Instance && method.Kind != MethodKind.Operator;

    static void AddLocals(BodyReader body, Caret caret)
    {
        foreach (var name in body.Scopes.Names())
        {
            if (name == "this" || body.Scopes.Find(name) is not { } local) continue;
            if (body.IsSet(local)) caret.Add(new Offer(name, CandidateKind.Local, "", body.Locals[local].Type, "", body.Places[local]));
            else caret.Hide(name);
        }
        caret.GoOut();
    }

    static void AddOwn(BodyReader body, Caret caret)
    {
        if (body.Where().IsHead || caret.TypeOf(body.Where().In) is not { } type || type.Head is not { } head) return;
        // A lambda in a method of a value can not use the value itself.
        AddMembers(body, caret, type, head.Variables, body.This != null || body.HasThis() && head.Kind == TypeKind.Class, true);
        caret.GoOut();
    }

    static void AddBuiltIn(Caret caret, string name, CandidateKind kind)
    {
        caret.Add(new Offer(name, kind, "", TypeTable.Unknown, "", null));
    }

    // ---- Types

    // Those that a name can mean in the file, and first the ones that stand around it.
    static List<DeclaredType> TypesIn(Caret caret, FileScope scope)
    {
        var names = caret.Declared.Names;
        List<DeclaredType> near = [];
        List<DeclaredType> far = [];
        foreach (var type in names.InOrder)
        {
            var isNear = type.Space == scope.Namespace || type.Space == "";
            if (!isNear && !scope.Uses.Contains(type.Space)) continue;
            if (names.Find(scope, names.Table.NameOf(type.Number)) is not TypeNumber found || found != type.Number) continue;
            if (isNear) near.Add(type);
            else far.Add(type);
        }
        return [.. near, .. far];
    }

    static void AddType(Caret caret, DeclaredType type, string then = "")
    {
        if (type.Head is not { } head) return;
        var heading = Names.HeadingOf(caret.Declared.Names.DeclarationOf(type.Sources[0]));
        caret.Offers.Add(new Offer(heading.Name.Text, KindOf(head), caret.Declared.Table.InBrackets(head.Variables, Naming.Short), TypeTable.Unknown, heading.Doc, heading.Name.At, then));
    }

    // What goes on with a new one of the type.
    static string BehindNew(TypeHead head) => head.Variables.Count > 0 ? "<" : head.Kind == TypeKind.Value ? "(" : " { ";

    static CandidateKind KindOf(TypeHead head) => head.Kind switch
    {
        TypeKind.Class => head.IsStatic ? CandidateKind.StaticClass : CandidateKind.Class,
        TypeKind.Value => CandidateKind.Value,
        TypeKind.Union => CandidateKind.Union,
        TypeKind.Enum => CandidateKind.Enum,
        TypeKind.Interface => CandidateKind.Interface,
    };

    // Where a type is written.
    public static void OfType(Contents contents, Caret caret, Site site, TypeUse use)
    {
        var isAny = use != TypeUse.New && use != TypeUse.Interface && use != TypeUse.OfEnum;
        foreach (var variable in site.Variables)
            if (isAny && use != TypeUse.Const) AddBuiltIn(caret, contents.Table.Short(variable), CandidateKind.TypeParameter);
            else caret.Hide(contents.Table.Short(variable));
        caret.GoOut();
        foreach (var type in TypesIn(caret, site.Scope))
            if (type.Head is { } head && CanStand(contents, site, head, use) && !caret.IsHidden(contents.Table.NameOf(type.Number))) AddType(caret, type, use == TypeUse.New ? BehindNew(head) : "");
        if (!isAny) return;
        foreach (var name in TypeReader.PlainNames) AddBuiltIn(caret, name, CandidateKind.BuiltIn);
        if (use == TypeUse.Parameter) AddBuiltIn(caret, Known.Func, CandidateKind.BuiltIn);
    }

    static bool CanStand(Contents contents, Site site, TypeHead head, TypeUse use) => use switch
    {
        TypeUse.Interface => head.Kind == TypeKind.Interface,
        TypeUse.Const or TypeUse.OfEnum => head.Kind == TypeKind.Enum,
        TypeUse.New => head.Kind == TypeKind.Value
            || head.Kind == TypeKind.Class && !head.IsStatic && (site.Scope.IsLibrary || contents.ContainerOf(head.Self) == ContainerKind.None),
        TypeUse.Case => head.Kind != TypeKind.Interface && !head.IsStatic,
        TypeUse.Field or TypeUse.Parameter or TypeUse.Operand or TypeUse.Result or TypeUse.Local or TypeUse.Argument or TypeUse.Qualifier => !head.IsStatic,
    };

    // Behind `using`. A game has what the library is made of without it, or not at all.
    public static Candidates OfNamespaces(Names names, FileScope scope)
    {
        List<string> spaces = [];
        foreach (var type in names.InOrder)
            if (type.Space != "" && !spaces.Contains(type.Space) && (scope.IsLibrary || !Known.IsOfLibrary(type.Space))) spaces.Add(type.Space);
        return new Candidates(spaces.Select(space => new Candidate(space, CandidateKind.Namespace, "", "", "", "", null, false)), "", true, null);
    }

    // ---- Behind a point. `of` is what stands in front of it

    public static void Behind(BodyReader body, Caret caret, Owner owner, Place of)
    {
        switch (owner)
        {
            case Operand value:
                if (Conversions.Settle(body, value) is { } typed) AddOf(body, caret, typed.Type, true, false);
                if (caret.Offers.Count == 0 && caret.Why == "") caret.Why = WrongIn(body, of);
                break;
            case TypeOwner x: AddOf(body, caret, x.Type, false, true); break;
            case EitherOwner x: AddOf(body, caret, x.Type, true, true); break;
            case EnumOwner:
                caret.Add(new Offer("GetValues", CandidateKind.Method, "<E>()", TypeTable.Unknown, "", null, "<"));
                break;
        }
    }

    // What has been said about it, or "".
    static string WrongIn(BodyReader body, Place of)
    {
        foreach (var error in body.Contents.For.Errors ?? [])
            if (error.At.Start >= of.Start && error.At.End <= of.End) return error.Text;
        return "";
    }

    // What a value of the type has, and what the type itself has.
    static void AddOf(BodyReader body, Caret caret, TypeId type, bool ofValue, bool ofType)
    {
        var table = body.Table();
        if (ofType && Numbers.KindOf(type) is { } kind) AddLimits(body, caret, type, kind);
        if (ofValue && table.InMaybe(type) is { } inside) caret.Why = Lookup.WhyMaybe(body, inside);
        if (ofValue && table.Of(type) is Tuple tuple)
            for (var i = 0; i < tuple.Types.Count; i++) caret.Add(new Offer(tuple.Names[i], CandidateKind.Part, "", tuple.Types[i], "", null));
        var container = body.Contents.ContainerOf(type);
        if (ofValue && container != ContainerKind.None && container != ContainerKind.Grid && body.Purpose == Purpose.Run)
            caret.Add(new Offer("Count", CandidateKind.Field, "", Types.Int, "", null));
        if (table.Of(type) is Declared declared && caret.TypeOf(declared.Type) is { } known) AddMembers(body, caret, known, declared.Arguments, ofValue, ofType);
        if (ofValue) AddExtensions(body, caret, type);
    }

    static void AddLimits(BodyReader body, Caret caret, TypeId type, NumberKind kind)
    {
        foreach (var name in Lookup.LimitNames)
            if (Lookup.LimitOf(kind, name) != null) caret.Add(new Offer(name, CandidateKind.Const, "", type, "", null));
        if (Numbers.IsWhole(kind) || body.Purpose != Purpose.Run) return;
        foreach (var name in Calls.NumberTests) caret.Add(new Offer(name, CandidateKind.Method, $"({body.Table().Short(type)} x)", Types.Bool, "", null, "("));
    }

    // The members that can be read here, in the order of the text: first the values, then the methods.
    static void AddMembers(BodyReader body, Caret caret, DeclaredType type, List<TypeId> arguments, bool ofValue, bool ofType)
    {
        var table = body.Table();
        if (ofValue && body.Purpose != Purpose.Constant && type.Content is ValueContent content)
            for (var i = 0; i < content.Parts.Count; i++)
                caret.Add(new Offer(content.Parts[i].Name, CandidateKind.Part, "", table.Fill(content.Parts[i].Type, arguments), "", type.PartNames[i].At));
        if (ofType)
            foreach (var name in EnumNames(caret, type, "")) caret.Add(name);
        foreach (var field in type.Fields)
            if (CanRead(body, type, field, ofValue, ofType)) AddField(caret, field, table.Fill(field.Type, arguments));
        foreach (var method in type.Methods)
            if (method.Method is { } made && (made.Kind == MethodKind.Instance ? ofValue : ofType && IsOfType(made)) && CanCall(body, made))
                AddMethod(caret, method, made, [.. arguments, .. made.Variables.Skip(made.Variables.Count - made.OwnVariables)], 0);
    }

    static void AddField(Caret caret, DeclaredField field, TypeId type)
    {
        caret.Add(OfferOf(field, type, "", ""));
    }

    // `front` stands before its name.
    static Offer OfferOf(DeclaredField field, TypeId type, string front, string then)
    {
        var syntax = field.Syntax;
        return new Offer($"{front}{syntax.Name.Text}", syntax.Kind == FieldKind.Const ? CandidateKind.Const : CandidateKind.Field, "", type, syntax.Doc, syntax.Name.At, then);
    }

    // `front` stands before each of them.
    static List<Offer> EnumNames(Caret caret, DeclaredType type, string front)
    {
        List<Offer> names = [];
        if (type.Head is not { } head || caret.Declared.Names.DeclarationOf(type.Sources[0]) is not EnumDeclaration syntax) return names;
        foreach (var member in syntax.Members)
            if (member.Name.Text != "") names.Add(new Offer($"{front}{member.Name.Text}", CandidateKind.EnumName, "", head.Self, member.Doc, member.Name.At));
        return names;
    }

    static bool CanRead(BodyReader body, DeclaredType type, DeclaredField field, bool ofValue, bool ofType)
    {
        var syntax = field.Syntax;
        if (!Lookup.CanSee(body, syntax.Access, type.Number)) return false;
        if (syntax.Kind == FieldKind.Instance) return ofValue && body.Purpose == Purpose.Run;
        if (!ofType || syntax.Kind == FieldKind.Const || body.Purpose == Purpose.Run) return ofType;
        return body.Purpose == Purpose.Initial && field.Static is { } number
            && Lookup.WhyNotInitial(body, syntax.Name.Text, type.Number, new StaticMember(number, field.Type, syntax.Access, syntax.Kind == FieldKind.StaticReadonly)) == null;
    }

    static bool CanCall(BodyReader body, Method method) =>
        Lookup.CanSee(body, method.Access, method.In) && (body.Purpose == Purpose.Run || body.Purpose == Purpose.Initial && method.IsForInitial);

    // `types` stand for its T's. Its first parameters, `given` of them, have their values already.
    static void AddMethod(Caret caret, DeclaredMethod declared, Method method, List<TypeId> types, int given)
    {
        var table = caret.Declared.Table;
        var signature = declared.Syntax.Signature;
        var parameters = TextsOf(caret, signature.Parameters.Skip(given), method.Parameters.Skip(given).Select(parameter => table.Fill(parameter.Type, types)));
        var offer = new Offer(method.Name, CandidateKind.Method, $"({parameters.Join(", ")})", table.Fill(method.Result, types), signature.Doc, signature.Name.At, parameters.Count == 0 ? "()" : "(");
        // With < > behind it the name is the method, also beside a local that is called the same.
        if (method.OwnVariables > 0) caret.Offers.Add(offer);
        else caret.Add(offer);
    }

    // Parameters as they are written, with these types.
    public static List<string> TextsOf(Caret caret, List<ParameterSyntax> parameters, List<TypeId> types)
    {
        List<string> texts = [];
        for (var i = 0; i < parameters.Count; i++)
            texts.Add($"{caret.Declared.Table.Short(types[i])} {parameters[i].Name.Text}{(parameters[i].Default is { } value ? $" = {TextOf(caret, value.At)}" : "")}");
        return texts;
    }

    static string TextOf(Caret caret, Place at) => caret.Declared.Names.Files[at.File].Parsed.Text.Slice(at.Start, at.End - at.Start);

    // The methods that extend the type, by the steps in which Calls looks for one.
    static void AddExtensions(BodyReader body, Caret caret, TypeId type)
    {
        foreach (var spaces in body.Where().Scope.Levels())
        {
            caret.GoOut();
            foreach (var home in caret.Declared.Names.InOrder)
                if (home.Extensions.Count > 0 && spaces.Contains(home.Space))
                    foreach (var method in home.Methods)
                        if (method.Method is { } made && made.Kind == MethodKind.Extension && !caret.IsHidden(made.Name) && CanCall(body, made)
                            && Inference.Extended(body, made, type, []) is { } types)
                        {
                            if (TakesNull(body, made, type, types)) AddMethod(caret, method, made, types, 1);
                            else caret.Hide(made.Name);
                        }
        }
    }

    // Whether a call on the value goes on when the method has been found: also of what may be null, and when what is in it has no member of the name.
    static bool TakesNull(BodyReader body, Method method, TypeId type, List<TypeId> types) =>
        Conversions.CanChange(body.Contents, type, body.Table().Fill(method.Parameters[0].Type, types))
        && !(body.Table().InMaybe(type) is { } inside && Lookup.MemberIn(body, inside, method.Name) != null);

    // ---- Behind break and continue

    public static void OfLoops(BodyReader body, Caret caret)
    {
        for (var i = body.Exits.Count - 1; i >= 0; i--)
            if (body.Exits[i].Label is { } label) caret.Add(new Offer(label.Text, CandidateKind.Loop, "", TypeTable.Unknown, "", label.At));
    }

    // ---- What a value can turn out to be, in a pattern

    public static void OfCases(BodyReader body, Caret caret, TypeId on, PatternPlace place)
    {
        var table = body.Table();
        var inside = table.InMaybe(on) ?? on;
        if (body.Contents.CasesOf(inside) is { } cases)
        {
            for (var i = 0; i < cases.Count; i++)
                if (!IsTaken(caret, Fits.Case(i), on != inside)) AddCase(caret, cases[i]);
            return;
        }
        caret.Wanted = inside;
        // What belongs to a type stands behind its point.
        var types = place == PatternPlace.Switch ? TypesIn(caret, body.Where().Scope).Where(type => CanName(body, type)) : [];
        if (body.Contents.EnumOf(inside) is { } content && types.FirstOrNull(type => type.Head is { } head && head.Self == inside) is { } asked)
        {
            var names = EnumNames(caret, asked, $"{table.Short(inside)}.");
            for (var i = 0; i < names.Count; i++)
                if (i < content.Names.Count && !IsTaken(caret, Fits.Known(new EnumConstant(content.Names[i].Number, inside)), on != inside)) caret.Add(names[i]);
        }
        if (caret.TypeOf(body.Where().In) is { } own)
            foreach (var field in own.Fields)
                if (CanMatch(body, caret, own, field, on)) AddField(caret, field, field.Type);
        foreach (var type in types)
            if (IsEnum(type) && type.Head is { } head && Conversions.CanChange(body.Contents, head.Self, inside) || type.Fields.Any(field => CanMatch(body, caret, type, field, on))) AddType(caret, type);
        if (caret.Offers.Count == 0 && on != TypeTable.Unknown) caret.Why = Patterns.WhyNoCases(body, on);
    }

    // Whether a pattern can ask a value of the type for the const, and none above does so.
    static bool CanMatch(BodyReader body, Caret caret, DeclaredType type, DeclaredField field, TypeId on)
    {
        if (field.Syntax.Kind != FieldKind.Const || !Lookup.CanSee(body, field.Syntax.Access, type.Number)) return false;
        if (field.Value is not { } value || body.Contents.ValueOf(value.Number) is not Constant known) return false;
        var inside = body.Table().InMaybe(on) ?? on;
        var operand = Operands.Known(field.Syntax.Name.At, field.Type, known);
        return inside == TypeTable.Unknown
            || Conversions.Can(body, operand, inside) && Constants.Of(body, operand, inside) is { } constant && !IsTaken(caret, Fits.Known(constant), on != inside);
    }

    static void AddCase(Caret caret, TypeId type)
    {
        var table = caret.Declared.Table;
        if (table.Of(type) is not Declared declared || caret.TypeOf(declared.Type) is not { } known || known.Head is not { } head)
        {
            AddBuiltIn(caret, table.Short(type), CandidateKind.BuiltIn);
            return;
        }
        var heading = Names.HeadingOf(caret.Declared.Names.DeclarationOf(known.Sources[0]));
        caret.Add(new Offer(table.Short(type), KindOf(head), "", TypeTable.Unknown, heading.Doc, heading.Name.At));
    }

    // Whether the patterns above, and those in front in the same one, take every value with this head. isMaybe: it stands behind the head of a T?.
    static bool IsTaken(Caret caret, Head head, bool isMaybe) => caret.Above.Any(fit => Takes(fit, head, isMaybe));

    static bool Takes(Fit fit, Head head, bool isMaybe) => fit switch
    {
        AnyFit => true,
        OneFit x => isMaybe
            ? x.Head == Fits.Case(1) && x.Inside.Any(inside => Takes(inside, head, false))
            : x.Head == head && x.Inside.All(inside => Fits.IsEverything(inside)),
        EitherFit x => x.Ways.Any(way => Takes(way, head, isMaybe)),
    };

    // ---- The names in front of a = or a :

    // What a new object can get and has not got yet, and first what it needs.
    public static void OfFields(BodyReader body, Caret caret, TypeId type, List<string> given)
    {
        caret.IsForSetting = true;
        if (body.Table().Of(type) is not Declared declared || caret.TypeOf(declared.Type) is not { } known) return;
        foreach (var name in given) caret.Hide(name);
        foreach (var field in known.Fields)
            if (field.Syntax.Initial == null) AddSetting(body, caret, known, field, declared.Arguments);
        foreach (var field in known.Fields)
            if (field.Syntax.Initial != null) AddSetting(body, caret, known, field, declared.Arguments);
    }

    const string Set = " = ";

    static void AddSetting(BodyReader body, Caret caret, DeclaredType type, DeclaredField field, List<TypeId> arguments)
    {
        if (field.Syntax.Kind == FieldKind.Instance && Lookup.CanSee(body, field.Syntax.Access, type.Number)) caret.Add(OfferOf(field, body.Table().Fill(field.Type, arguments), "", Set));
    }

    // What a copy of a record struct can get.
    public static void OfParts(BodyReader body, Caret caret, TypeId type, List<string> given)
    {
        caret.IsForSetting = true;
        foreach (var name in given) caret.Hide(name);
        foreach (var part in PartsOf(body, caret, type)) caret.Add(part with { Then = Set });
    }

    // Those of a record struct, in their order.
    public static List<Offer> PartsOf(BodyReader body, Caret caret, TypeId type)
    {
        List<Offer> parts = [];
        if (body.Table().Of(type) is not Declared declared || caret.TypeOf(declared.Type) is not { } known || known.Content is not ValueContent content) return parts;
        for (var i = 0; i < content.Parts.Count; i++)
            parts.Add(new Offer(content.Parts[i].Name, CandidateKind.Part, "", body.Table().Fill(content.Parts[i].Type, declared.Arguments), "", known.PartNames[i].At));
        return parts;
    }

    public static List<Offer> ParametersOf(Caret caret, Method method)
    {
        List<Offer> parameters = [];
        if (caret.TypeOf(method.In) is not { } home || home.Methods.FirstOrNull(one => one.Method == method) is not { } declared) return parameters;
        for (var i = 0; i < method.Parameters.Count; i++)
            parameters.Add(new Offer(method.Parameters[i].Name, CandidateKind.Argument, "", method.Parameters[i].Type, "", declared.Syntax.Signature.Parameters[i].Name.At));
        return parameters;
    }

    // Where the last argument begins there can also stand the name of what it is for: of one that has no value yet.
    public static void OfArguments(Caret caret, List<Offer> all, List<Given> arguments)
    {
        if (arguments.Count == 0 || arguments[arguments.Count - 1].At.Start != caret.At) return;
        var before = arguments.Take(arguments.Count - 1);
        foreach (var one in all.Skip(before.Count(argument => argument.Name == null)))
            if (!before.Any(argument => argument.Name is { } name && name.Text == one.Name)) caret.Offers.Add(one with { Name = $"{one.Name}:", Kind = CandidateKind.Argument, Then = " " });
    }

    // ---- All has been read

    public static Candidates Finish(Contents contents, Caret caret)
    {
        // Where an enum is asked for, its names stand in front of all others.
        List<Offer> offers = [.. OfWanted(contents, caret), .. caret.Offers];
        var table = contents.Table;
        return new Candidates(
            offers.Select(offer => new Candidate(
                offer.Name, offer.Kind, offer.Parameters, offer.Then, offer.Type == TypeTable.Unknown ? "" : table.Short(offer.Type), offer.Doc, offer.At,
                caret.IsForSetting || IsWanted(contents, caret, offer))),
            Words.Finished(new Error(new Place(0, 0, 0), caret.Why), table).Text,
            caret.IsForSetting || HasOnlyNames(contents, caret.Wanted),
            caret.Call);
    }

    // An enum has no members and no operators that make another value of it, so nobody sets a variable to its own.
    static bool IsWanted(Contents contents, Caret caret, Offer offer) =>
        offer.Kind != CandidateKind.Argument && caret.Wanted != TypeTable.Unknown && offer.Type != TypeTable.Unknown && offer.Type != Types.None && Conversions.CanChange(contents, offer.Type, caret.Wanted)
            && !(offer.Name == caret.Own && contents.IsEnum(offer.Type));

    static bool HasOnlyNames(Contents contents, TypeId type)
    {
        var inside = contents.Table.InMaybe(type) ?? type;
        return (contents.CasesOf(inside) ?? [inside]).All(one => contents.Table.Of(one) is Declared);
    }

    // What gives a value of the type that is asked for, without the name of one: the names of an enum, the values that are kept in a type, and a new one.
    static List<Offer> OfWanted(Contents contents, Caret caret)
    {
        var wanted = contents.Table.InMaybe(caret.Wanted) ?? caret.Wanted;
        if (caret.InValue is not { } body || !HasOnlyNames(contents, wanted)) return [];
        List<Offer> offers = [];
        foreach (var number in caret.Named)
        {
            if (caret.TypeOf(number) is not { } type || type.Head is not { } head) continue;
            var front = $"{contents.Table.NameOf(number)}.";
            if (head.Self == wanted)
                foreach (var name in EnumNames(caret, type, front)) offers.Add(name);
            // Of the own type its name alone is enough.
            if (type.Number != body.Where().In)
                foreach (var field in type.Fields)
                    if (field.Type == wanted && CanRead(body, type, field, false, true)) offers.Add(OfferOf(field, field.Type, front, ""));
        }
        foreach (var type in contents.CasesOf(wanted) ?? [wanted])
            if (Making.CanMake(body, type) && contents.Table.Of(type) is Declared declared && caret.Named.Contains(declared.Type)) offers.Add(OfferOfNew(contents, caret, type, declared));
        return offers;
    }

    static Offer OfferOfNew(Contents contents, Caret caret, TypeId type, Declared declared)
    {
        var syntax = caret.TypeOf(declared.Type) is { } known ? caret.Declared.Names.DeclarationOf(known.Sources[0]) : throw new Exception("a type that is not there");
        var heading = Names.HeadingOf(syntax);
        var name = $"new {contents.Table.Short(type)}";
        return syntax is ValueDeclaration value
            ? new Offer(name, CandidateKind.Value, $"({TextsOf(caret, value.Parts, contents.PartsOf(type) ?? []).Join(", ")})", type, heading.Doc, heading.Name.At, "(")
            : new Offer(name, CandidateKind.Class, "", type, heading.Doc, heading.Name.At, " { ");
    }
}
