using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The second step: what each type holds and what each method takes and gives. It looks into no body.
class DeclarationReader
{
    public required Declarations To;
    public required List<Error> Errors;
    public required List<Mention> Mentions;

    public static Declarations Read(Names names, List<Error> errors, List<Mention> mentions)
    {
        var types = TypeTable.Make(names);
        var to = new Declarations
        {
            Names = names,
            Table = types,
            Members = [],
            Methods = [],
            Statics = [],
            Consts = [],
            Extensions = [],
            GameInterface = null,
            ConstErrors = [],
        };
        var reader = new DeclarationReader { To = to, Errors = errors, Mentions = mentions };
        for (var i = 0; i < names.Types.Count; i++) reader.Prepare(new TypeNumber(i), names.Types[i]);
        for (var i = 0; i < names.Types.Count; i++) reader.ReadType(new TypeNumber(i), names.Types[i]);
        return to;
    }

    void Wrong(Place at, string text) => Errors.Add(new Error(at, text));

    TypeReader TypesFor(int file, TypeNumber type, List<TypeId> variables) => new TypeReader
    {
        Names = To.Names,
        Table = To.Table,
        Site = new Site(file, To.Names.Files[file].IsLibrary, type, variables),
        Errors = Errors,
        Mentions = Mentions,
    };

    // ---- The types themselves

    void Prepare(TypeNumber type, DeclaredType declared)
    {
        var variables = VariablesOf(declared.Heading.Parameters, []);
        foreach (var parameter in declared.Heading.Parameters)
            if (parameter.Name.Text == declared.Name) Wrong(parameter.Name.At, $"{declared.Name} is the name of the type itself");
        To.Members.Add(new TypeMembers { Self = To.Table.MakeDeclared(type, variables), Variables = variables, Content = new EnumContent([]) });
        if (declared.IsLibrary && declared.Name == "IGame" && declared.Declaration is InterfaceDeclaration) To.GameInterface = type;
    }

    // Behind the ones that are there already.
    List<TypeId> VariablesOf(List<TypeParameter> parameters, List<TypeId> before)
    {
        List<TypeId> variables = [.. before];
        foreach (var parameter in parameters)
        {
            if (variables.Any(other => To.Table.Show(other) == parameter.Name.Text)) Wrong(parameter.Name.At, $"there is already {Words.A(parameter.Name.Text)}");
            variables.Add(To.Table.MakeVariable(variables.Count, parameter.Name.Text, parameter.Constraint));
        }
        return variables;
    }

    void ReadType(TypeNumber type, DeclaredType declared)
    {
        var members = To.Members[type.Number];
        foreach (var source in declared.Sources)
        {
            var reader = TypesFor(source.File, type, members.Variables);
            switch (source.Declaration)
            {
                case ClassDeclaration d: ReadClass(type, d, members, reader); break;
                case ValueDeclaration d: ReadValue(type, d, members, reader); break;
                case UnionDeclaration d: ReadUnion(type, d, members, reader); break;
                case EnumDeclaration d: ReadEnum(type, d, members); break;
                case InterfaceDeclaration d: ReadInterface(type, d, members, reader); break;
            }
        }
    }

    void ReadClass(TypeNumber type, ClassDeclaration d, TypeMembers members, TypeReader reader)
    {
        if (d.IsStatic && d.Heading.Parameters.Count > 0) Wrong(d.Heading.Parameters[0].Name.At, "a static class has no type parameters; its methods have them");
        List<TypeId> interfaces = [];
        foreach (var syntax in d.Interfaces)
        {
            var asked = reader.Read(syntax, TypeUse.Argument);
            if (asked == TypeTable.Unknown) continue;
            if (!IsInterface(asked)) Wrong(syntax.At, $"{To.Table.Show(asked)} is no interface; a class only implements interfaces");
            else if (interfaces.Any(other => To.Table.Bare(other) == To.Table.Bare(asked))) Wrong(syntax.At, $"{To.Table.Show(asked)} stands here twice");
            else interfaces.Add(asked);
        }
        if (d.IsStatic && d.Interfaces.Count > 0) Wrong(d.Interfaces[0].At, "a static class has no objects that could implement an interface");

        List<InstanceField> fields = [];
        foreach (var field in d.Fields)
        {
            if (field.Kind != FieldKind.Instance) AddStatic(type, field, members, reader);
            else if (d.IsStatic) Wrong(field.Name.At, "a static class has no objects; write static in front of the field");
            else
            {
                AddMember(type, members, field.Name, new FieldMember(fields.Count));
                fields.Add(new InstanceField(field.Name, reader.Read(field.Type, TypeUse.Field), field.Access, field.Initial));
            }
        }
        foreach (var method in d.Methods)
        {
            var signature = method.Signature;
            if (method.Kind == MethodKind.Operator) Wrong(signature.Name.At, "only a record struct has operators");
            else if (method.Kind == MethodKind.Extension && !d.IsStatic) Wrong(signature.Name.At, "an extension method stands in a static class");
            else if (method.Kind == MethodKind.Instance && d.IsStatic) Wrong(signature.Name.At, "a static class has no objects; write static in front of the method");
            else AddMethod(type, method, members, reader);
        }
        members.Content = new ClassContent(d.IsStatic, fields, interfaces);
    }

    bool IsInterface(TypeId type) => To.Table.Of(type) is Declared x && To.Names.Types[x.Type.Number].Declaration is InterfaceDeclaration;

    void ReadValue(TypeNumber type, ValueDeclaration d, TypeMembers members, TypeReader reader)
    {
        List<ValuePart> parts = [];
        foreach (var parameter in d.Parts)
        {
            if (parameter.Name.Text == "Deconstruct" || parameter.Name.Text == "PrintMembers") WrongName(parameter.Name);
            AddMember(type, members, parameter.Name, new PartMember(parts.Count));
            parts.Add(new ValuePart(parameter.Name, reader.Read(parameter.Type, TypeUse.Field), DefaultOf(parameter)));
        }
        AskDefaults(d.Parts, "part");
        members.Content = new ValueContent(parts);
        foreach (var field in d.Fields) AddStatic(type, field, members, reader);
        foreach (var method in d.Methods)
        {
            var name = method.Signature.Name;
            if (method.Kind == MethodKind.Extension) Wrong(name.At, "an extension method stands in a static class");
            else if (method.Kind == MethodKind.Operator) AddOperator(type, method, members, reader);
            else
            {
                if (name.Text == "Deconstruct" || name.Text == "PrintMembers") WrongName(name);
                AddMethod(type, method, members, reader);
            }
        }
    }

    void ReadUnion(TypeNumber type, UnionDeclaration d, TypeMembers members, TypeReader reader)
    {
        List<TypeId> cases = [];
        foreach (var syntax in d.Cases)
        {
            var one = reader.Read(syntax, TypeUse.Case);
            if (one == TypeTable.Unknown) continue;
            if (NoCase(To, To.Table, one) is { } why) Wrong(syntax.At, why);
            else if (cases.Any(other => To.Table.Bare(other) == To.Table.Bare(one))) Wrong(syntax.At, $"{To.Table.Show(one)} is a case already");
            else cases.Add(one);
        }
        members.Content = new UnionContent(cases);
        foreach (var field in d.Fields) AddStatic(type, field, members, reader);
        foreach (var method in d.Methods)
        {
            var name = method.Signature.Name;
            if (name.Text == "Value") WrongName(name);
            if (method.Kind == MethodKind.Extension) Wrong(name.At, "an extension method stands in a static class");
            else if (method.Kind == MethodKind.Operator) Wrong(name.At, "only a record struct has operators");
            else AddMethod(type, method, members, reader);
        }
    }

    // Why a union can not have this case. A T says it only when it is known what it stands for.
    public static string? NoCase(Declarations declarations, TypeTable types, TypeId type) => types.Of(type) switch
    {
        Maybe => $"{types.Show(type)} is no case; put the ? behind the union",
        Tuple => "a tuple is no case; declare a record struct",
        Callable => "a Func is no case",
        Declared x => declarations.Names.Types[x.Type.Number].Declaration is InterfaceDeclaration ? $"the interface {types.Show(type)} is no case; name the classes" : null,
        _ => null,
    };

    void ReadEnum(TypeNumber type, EnumDeclaration d, TypeMembers members)
    {
        List<EnumName> names = [];
        var next = 0;
        foreach (var member in d.Members)
        {
            if (member.Number is { } number) next = NumberOf(number) ?? next;
            if (member.Name.Text == "value__") WrongName(member.Name);
            if (members.ByName.ContainsKey(member.Name.Text)) Wrong(member.Name.At, $"there is already {Words.A(member.Name.Text)}");
            else
            {
                members.ByName[member.Name.Text] = new EnumNameMember(next);
                names.Add(new EnumName(member.Name.Text, next));
            }
            next++;
        }
        members.Content = new EnumContent(names);
    }

    // The number behind a name of an enum, only in the library: a literal, with a minus or without.
    int? NumberOf(ExpressionSyntax syntax)
    {
        var number = syntax.Form switch
        {
            NumberSyntax x => Literals.Read(x.Text, false),
            UnarySyntax x => x.Operator == UnaryOperator.Minus && x.Of.Form is NumberSyntax of ? Literals.Read(of.Text, true) : null,
            _ => null,
        };
        if (number is { } known && known is int fits) return fits;
        Wrong(syntax.At, "the number of a name is a whole number of the kind int");
        return null;
    }

    void ReadInterface(TypeNumber type, InterfaceDeclaration d, TypeMembers members, TypeReader reader)
    {
        List<MethodNumber> methods = [];
        foreach (var signature in d.Methods)
        {
            if (signature.TypeParameters.Count > 0) Wrong(signature.TypeParameters[0].Name.At, "a method of an interface has no type parameters");
            foreach (var parameter in signature.Parameters)
                if (parameter.Default is { } value) Wrong(value.At, "a method of an interface has no values for what is left out");
            methods.Add(Add(type, signature, MethodKind.Instance, Access.Public, new NoBody(), members, reader));
        }
        members.Content = new InterfaceContent(methods);
    }

    // ---- Members

    void WrongName(Name name) => Wrong(name.At, $"{name.Text} is a name that C# gives by itself; take another one");

    void AddMember(TypeNumber type, TypeMembers members, Name name, Member member)
    {
        if (Reserved.IsMember(name.Text, To.Names.Types[type.Number].Declaration)) WrongName(name);
        else if (name.Text == To.Names.Types[type.Number].Name) Wrong(name.At, $"{name.Text} is the name of the type itself");
        else if (members.ByName.ContainsKey(name.Text) || members.Variables.Any(variable => To.Table.Show(variable) == name.Text))
            Wrong(name.At, $"there is already {Words.A(name.Text)} in {To.Names.Types[type.Number].Name}");
        else members.ByName[name.Text] = member;
    }

    void AddStatic(TypeNumber type, FieldDeclaration field, TypeMembers members, TypeReader reader)
    {
        if (members.Variables.Count > 0) Wrong(field.Name.At, "a type with type parameters has no static fields and no consts; put them into a static class");
        var read = reader.Read(field.Type, TypeUse.Field);
        var known = read == TypeTable.Unknown || CanBeConst(read);
        if (field.Initial is not { } initial) return;
        if (field.Kind == FieldKind.Const)
        {
            if (!known) Wrong(field.Type.At, "a const is a number, a bool, a string or a name of an enum; write static readonly");
            AddMember(type, members, field.Name, new ConstMember(new ConstNumber(To.Consts.Count)));
            To.Consts.Add(new ConstField { Name = field.Name, In = type, File = reader.Site.File, Type = read, Access = field.Access, Initial = initial, Value = known ? new NotRead() : new NoConstant() });
            return;
        }
        if (field.Kind == FieldKind.StaticReadonly && known && read != TypeTable.Unknown) Wrong(field.Name.At, $"write const for {To.Table.A(read)}");
        AddMember(type, members, field.Name, new StaticMember(new StaticNumber(To.Statics.Count)));
        To.Statics.Add(new StaticField(field.Name, type, reader.Site.File, read, field.Access, field.Kind == FieldKind.StaticReadonly, initial));
    }

    bool CanBeConst(TypeId type) => To.Table.Of(type) switch
    {
        Plain => true,
        Declared x => To.Names.Types[x.Type.Number].Declaration is EnumDeclaration,
        _ => false,
    };

    void AddMethod(TypeNumber type, MethodDeclaration method, TypeMembers members, TypeReader reader)
    {
        _ = Add(type, method.Signature, method.Kind, method.Access, method.Body, members, reader);
    }

    MethodNumber Add(TypeNumber type, Signature signature, MethodKind kind, Access access, Body body, TypeMembers members, TypeReader reader)
    {
        var number = new MethodNumber(To.Methods.Count);
        To.Methods.Add(MethodOf(type, signature, kind, access, body, members, reader));
        members.Methods.Add(number);
        var name = signature.Name;
        if (members.ByName.GetOrNull(name.Text) is { } there && there is MethodMember same && AreForNumbers(same.Methods[0], number) && !HasSame(same.Methods, number)) AddByWidth(same.Methods, number);
        else AddMember(type, members, name, new MethodMember([number]));
        if (kind == MethodKind.Extension) AddExtension(type, number);
        return number;
    }

    Method MethodOf(TypeNumber type, Signature signature, MethodKind kind, Access access, Body body, TypeMembers members, TypeReader reader)
    {
        var declared = To.Names.Types[type.Number];
        var variables = signature.TypeParameters.Count == 0 ? members.Variables : VariablesOf(signature.TypeParameters, members.Variables);
        foreach (var own in signature.TypeParameters)
            if (own.Name.Text == signature.Name.Text) Wrong(own.Name.At, $"{own.Name.Text} is the name of the method itself");
        var types = signature.TypeParameters.Count == 0 ? reader : TypesFor(reader.Site.File, type, variables);
        List<Parameter> parameters = [];
        foreach (var parameter in signature.Parameters)
        {
            var name = parameter.Name;
            if (parameters.Any(other => other.Name.Text == name.Text)) Wrong(name.At, $"there are two parameters {name.Text}");
            if (signature.TypeParameters.Any(own => own.Name.Text == name.Text)) Wrong(name.At, $"{name.Text} is a type parameter");
            parameters.Add(new Parameter(name, types.Read(parameter.Type, TypeUse.Parameter), DefaultOf(parameter)));
        }
        AskDefaults(signature.Parameters, "parameter");
        var result = signature.Result is { } written ? types.Read(written, TypeUse.Result) : Types.None;
        var isForInitial = signature.IsForInitial || declared.Sources.Any(source => NameTable.HeadingOf(source.Declaration).IsForInitial);
        return new Method(signature.Name, type, reader.Site.File, kind, access, variables, signature.TypeParameters.Count, parameters, result, body, isForInitial);
    }

    static DefaultValue? DefaultOf(ParameterSyntax parameter) =>
        parameter.Default is { } value ? new DefaultValue { Syntax = value } : null;

    void AskDefaults(List<ParameterSyntax> parameters, string what)
    {
        var isLeftOut = false;
        foreach (var parameter in parameters)
        {
            if (parameter.Default != null) isLeftOut = true;
            else if (isLeftOut) Wrong(parameter.Name.At, $"a {what} without a value stands in front of those that have one");
        }
    }

    // ---- Several methods of one name: only in the library, where only the kinds of numbers differ

    bool HasSame(List<MethodNumber> methods, MethodNumber number)
    {
        var parameters = To.Methods[number.Number].Parameters.Select(parameter => parameter.Type);
        return methods.Any(other => AreSame(To.Methods[other.Number].Parameters.Select(parameter => parameter.Type), parameters));
    }

    bool AreSame(List<TypeId> ones, List<TypeId> others)
    {
        for (var i = 0; i < ones.Count; i++)
            if (To.Table.Bare(ones[i]) != To.Table.Bare(others[i])) return false;
        return true;
    }

    bool AreForNumbers(MethodNumber one, MethodNumber other)
    {
        var a = To.Methods[one.Number];
        var b = To.Methods[other.Number];
        if (!To.Names.Types[a.In.Number].IsLibrary || a.Kind != b.Kind || a.OwnVariables != b.OwnVariables || a.Parameters.Count != b.Parameters.Count) return false;
        for (var i = 0; i < a.Parameters.Count; i++)
            if (!AreAlike(a.Parameters[i].Type, b.Parameters[i].Type)) return false;
        return true;
    }

    // The narrower kinds of numbers come first, so that the first method that takes the arguments is the right one.
    void AddByWidth(List<MethodNumber> methods, MethodNumber number)
    {
        var width = WidthOf(To.Methods[number.Number]);
        var at = 0;
        while (at < methods.Count && WidthOf(To.Methods[methods[at].Number]) <= width) at++;
        methods.Insert(at, number);
    }

    int WidthOf(Method method) => method.Parameters.Sum(parameter => WidthIn(parameter.Type));

    int WidthIn(TypeId type)
    {
        if (Numbers.KindOf(type) is { } kind) return kind switch { NumberKind.Byte => 1, NumberKind.Int => 2, NumberKind.Long => 3, NumberKind.Float => 4, NumberKind.Double => 5 };
        return To.Table.Of(type) switch
        {
            Declared x => x.Arguments.Sum(argument => WidthIn(argument)),
            Maybe x => WidthIn(x.Of),
            Callable x => WidthIn(x.Result) + x.Parameters.Sum(parameter => WidthIn(parameter)),
            _ => 0,
        };
    }

    bool AreAlike(TypeId one, TypeId other)
    {
        if (one == other || Numbers.KindOf(one) != null && Numbers.KindOf(other) != null) return true;
        return To.Table.Of(one) switch
        {
            Declared a => To.Table.Of(other) is Declared b && a.Type == b.Type && AreAllAlike(a.Arguments, b.Arguments),
            Maybe a => To.Table.Of(other) is Maybe b && AreAlike(a.Of, b.Of),
            Callable a => To.Table.Of(other) is Callable b && AreAlike(a.Result, b.Result) && AreAllAlike(a.Parameters, b.Parameters),
            _ => false,
        };
    }

    bool AreAllAlike(List<TypeId> ones, List<TypeId> others)
    {
        if (ones.Count != others.Count) return false;
        for (var i = 0; i < ones.Count; i++)
            if (!AreAlike(ones[i], others[i])) return false;
        return true;
    }

    // ---- Extensions and operators

    void AddExtension(TypeNumber type, MethodNumber number)
    {
        var method = To.Methods[number.Number];
        if (method.Parameters.Count == 0) return;
        var extended = method.Parameters[0].Type;
        if (To.Table.Of(extended) is Variable) Wrong(method.Name.At, "an extension method for every type is not possible; name a type behind this");
        var declared = To.Names.Types[type.Number];
        if (!declared.IsLibrary && Reserved.IsExtension(method.Name.Text, new Contents { Declarations = To, Table = To.Table }, extended)) WrongName(method.Name);
        var space = To.Names.Files[method.File].Namespace;
        if (!To.Extensions.ContainsKey(space)) To.Extensions[space] = [];
        var byName = To.Extensions[space];
        if (byName.GetOrNull(method.Name.Text) is { } others) others.Add(number);
        else byName[method.Name.Text] = [number];
    }

    void AddOperator(TypeNumber type, MethodDeclaration declaration, TypeMembers members, TypeReader reader)
    {
        var signature = declaration.Signature;
        var at = signature.Name.At;
        var count = signature.Parameters.Count;
        if (signature.TypeParameters.Count > 0) Wrong(at, "an operator has no type parameters");
        if (signature.Parameters.FirstOrNull(parameter => parameter.Default != null) is { } left) Wrong(left.Name.At, "an operator takes both sides; no value stands for one");
        var method = MethodOf(type, signature, MethodKind.Operator, Access.Public, declaration.Body, members, reader);
        if (method.Result == Types.None) Wrong(at, "an operator gives a result");
        if (count != 2 && !(count == 1 && signature.Name.Text == "-")) Wrong(at, $"{signature.Name.Text} takes two values; only - can also stand in front of one");
        else if (!method.Parameters.Any(parameter => parameter.Type == members.Self || parameter.Type == TypeTable.Unknown))
            Wrong(at, $"one side of the operator is {To.Table.A(members.Self)}");
        else if (members.Operators.Any(other => IsSameOperator(To.Methods[other.Number], method))) Wrong(at, $"there is already a {signature.Name.Text} for these types");
        members.Operators.Add(new MethodNumber(To.Methods.Count));
        members.Methods.Add(new MethodNumber(To.Methods.Count));
        To.Methods.Add(method);
    }

    bool IsSameOperator(Method one, Method other) =>
        one.Name.Text == other.Name.Text && one.Parameters.Count == other.Parameters.Count
        && AreSame(one.Parameters.Select(parameter => parameter.Type), other.Parameters.Select(parameter => parameter.Type));
}
