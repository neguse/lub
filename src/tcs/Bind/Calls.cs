using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Calls: which method a name means, what stands for its T's, and its arguments.
static class Calls
{
    public static Operand Read(BodyReader body, Place at, InvocationSyntax syntax)
    {
        switch (syntax.Method.Form)
        {
            case NameSyntax x: return ReadOwn(body, at, syntax.Method.At, x, syntax.Arguments);
            case MemberSyntax x: return ReadOf(body, at, x, syntax.Arguments);
            // Parse has said that it is no method.
            default: return Lost(body, at, syntax.Arguments);
        }
    }

    // The arguments are read also when the method is not known, so that all that is wrong in them is said at once.
    static Operand Lost(BodyReader body, Place at, List<ArgumentSyntax> arguments)
    {
        Arguments.ReadLost(body, arguments);
        return Operands.Fail(at);
    }

    static Operand Wrong(BodyReader body, Place at, string text, List<ArgumentSyntax> arguments)
    {
        body.Wrong(at, text);
        return Lost(body, at, arguments);
    }

    static string WhyValue(string name) => $"{name} is no method; without the ( ) it is a value";

    // ---- F(...)

    static Operand ReadOwn(BodyReader body, Place at, Place nameAt, NameSyntax syntax, List<ArgumentSyntax> arguments)
    {
        var name = syntax.Name;
        if (name == "") return Lost(body, at, arguments);
        // A name with type arguments is no local, whatever is called the same.
        if (syntax.TypeArguments.Count == 0 && body.FindLocal(name, nameAt) is { } local) return ReadFunc(body, at, name, body.Load(local), arguments);
        if (Lookup.OwnMember(body, name) is not { } member) return Wrong(body, nameAt, $"there is no method {name} here", arguments);
        body.UseElsewhere(name);
        if (member is not MethodMember methods) return Wrong(body, nameAt, WhyValue(name), arguments);
        Receiver? receiver = null;
        if (methods.Methods[0].Kind == MethodKind.Instance)
        {
            if (body.LoadThis(nameAt) is not { } self) return Wrong(body, nameAt, $"{name} is called on an object, and there is no `this` here", arguments);
            receiver = new Receiver(nameAt, Lookup.OwnType(body), self);
        }
        return Finish(body, at, new Callee(name, nameAt, methods.Methods, body.Contents.ArgumentsOf(Lookup.OwnType(body)), receiver, false), Written(body, syntax.TypeArguments), arguments);
    }

    static Operand ReadFunc(BodyReader body, Place at, string name, Expression func, List<ArgumentSyntax> arguments)
    {
        var type = Types.Of(func);
        if (body.Table().InMaybe(type) is { } inside && body.Table().Of(inside) is Callable) return Wrong(body, at, $"{name} may be null; take the Func out with `is {{ }} x`", arguments);
        if (body.Table().Of(type) is not Callable callable) return type == TypeTable.Unknown ? Lost(body, at, arguments) : Wrong(body, at, $"{name} is {body.A(type)}, not a method", arguments);
        var given = Arguments.Read(body, arguments);
        if (body.Contents.Caret is { } caret) OpenCalls.OfFunc(body, caret, name, callable, given);
        if (given.FirstOrNull(argument => argument.Name != null) is { } named) return body.Fail(named.At, "the arguments of a Func have no names");
        if (Arguments.Arrange(body, at, name, "argument", callable.Parameters.Select(parameter => new Slot("", parameter, null)), given) is not { } arranged) return Operands.Fail(at);
        return Operands.Of(at, callable.Result, Writer.After(arranged.First, new CallFunc(func, arranged.Values, callable.Result)));
    }

    // ---- a.F(...)

    static Operand ReadOf(BodyReader body, Place at, MemberSyntax syntax, List<ArgumentSyntax> arguments)
    {
        var name = syntax.Name.Text;
        var owner = Lookup.ReadOwner(body, at.Start, syntax.Of);
        if (name == "" || owner is Operand failed && failed.Form is Failed) return Lost(body, at, arguments);
        switch (owner)
        {
            case Operand value: return Conversions.Settle(body, value) is { } typed ? ReadOnValue(body, at, syntax, new Receiver(syntax.Of.At, typed.Type, typed.Code), arguments) : Lost(body, at, arguments);
            case TypeOwner x: return ReadOnType(body, at, syntax, x.Type, arguments);
            case EnumOwner: return ReadGetValues(body, at, syntax, arguments);
            case EitherOwner x:
                var isOfType = Lookup.MemberIn(body, x.Type, name) is { } member && member is MethodMember methods && methods.Methods[0].Kind != MethodKind.Instance;
                if (isOfType) return ReadOnType(body, at, syntax, x.Type, arguments);
                return Expressions.Read(body, x.Value).Form is Typed held ? ReadOnValue(body, at, syntax, new Receiver(syntax.Of.At, held.Type, held.Code), arguments) : Lost(body, at, arguments);
        }
        throw new Exception("an owner that nobody reads");
    }

    static Operand ReadOnType(BodyReader body, Place at, MemberSyntax syntax, TypeId type, List<ArgumentSyntax> arguments)
    {
        var name = syntax.Name;
        if (Numbers.KindOf(type) is { } kind) return ReadNumberTest(body, at, name, type, kind, arguments);
        if (body.Table().Of(type) is not Declared declared || Lookup.MemberIn(body, type, name.Text) is not { } member)
            return Wrong(body, name.At, NoMethod(body, type, name.Text, []), arguments);
        if (member is not MethodMember methods) return Wrong(body, name.At, WhyValue(name.Text), arguments);
        var method = methods.Methods[0];
        if (method.Kind == MethodKind.Instance) return Wrong(body, name.At, $"{name.Text} is called on a value of the type {body.Show(type)}, not on the type", arguments);
        if (!Lookup.CanSee(body, method.Access, declared.Type)) return Wrong(body, name.At, Lookup.WhyHidden(name.Text, declared.Type), arguments);
        return Finish(body, at, new Callee(name.Text, name.At, methods.Methods, declared.Arguments, null, false), Written(body, syntax.TypeArguments), arguments);
    }

    static string NoMethod(BodyReader body, TypeId type, string name, List<TypeId> written)
    {
        // Not every type has the == that stands in its place.
        var way = name == "Equals" && Operators.NoEquality(body, type) is { } why ? $"; {why}" : Habits.Instead(name);
        var types = written.Count == 0 ? "" : $"<{written.Select(one => body.Show(one)).Join(", ")}>";
        return $"{body.Show(type)} has no method {name}{types}{way}";
    }

    public static readonly List<string> NumberTests = ["IsNaN", "IsFinite"];

    // float.IsNaN(x), double.IsFinite(x)
    static Operand ReadNumberTest(BodyReader body, Place at, Name name, TypeId type, NumberKind kind, List<ArgumentSyntax> arguments)
    {
        if (Numbers.IsWhole(kind) || !NumberTests.Contains(name.Text)) return Wrong(body, name.At, NoMethod(body, type, name.Text, []), arguments);
        var given = Arguments.Read(body, arguments);
        if (body.Contents.Caret is { } caret) OpenCalls.OfNumberTest(body, caret, name.Text, type, given);
        if (Arguments.Arrange(body, at, name.Text, "argument", [new Slot("", type, null)], given) is not { } arranged) return Operands.Fail(at);
        if (body.Purpose != Purpose.Run) return body.Fail(at, $"an initial value does not ask {name.Text}");
        List<Statement> first = [];
        var x = body.Hold(first, at, arranged.Values[0]);
        // Only what is not a number differs from itself, and only what is neither that nor infinite is 0 away from itself.
        var itself = name.Text == "IsNaN"
            ? new Compare(Relation.Unequal, kind, x, x)
            : new Compare(Relation.Equal, kind, new Arithmetic(ArithmeticOperator.Subtract, kind, x, x), Numbers.Literal(Numbers.Change(0, kind), type));
        return Operands.Of(at, Types.Bool, Writer.After(first, itself));
    }

    static Operand ReadGetValues(BodyReader body, Place at, MemberSyntax syntax, List<ArgumentSyntax> arguments)
    {
        if (syntax.Name.Text != "GetValues" || syntax.TypeArguments.Count != 1 || arguments.Count > 0)
            return Wrong(body, at, Lookup.OnlyValues, arguments);
        var type = body.Reader.Read(syntax.TypeArguments[0], TypeUse.Argument);
        if (type == TypeTable.Unknown) return Operands.Fail(at);
        if (body.Contents.EnumOf(type) is not { } content) return body.Fail(syntax.TypeArguments[0].At, $"{body.Show(type)} is no enum");
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value does not call Enum.GetValues");
        var list = body.Table().MakeList(type);
        List<Expression> names = [];
        foreach (var name in content.Names) names.Add(new EnumLiteral(name.Number, type));
        return Operands.Of(at, list, new NewList(names, list));
    }

    static Operand ReadOnValue(BodyReader body, Place at, MemberSyntax syntax, Receiver receiver, List<ArgumentSyntax> arguments)
    {
        var name = syntax.Name;
        var type = receiver.Type;
        var inside = body.Table().InMaybe(type);
        if (inside is { } held && Lookup.MemberIn(body, held, name.Text) != null) return Wrong(body, syntax.Of.At, Lookup.WhyMaybe(body, held), arguments);
        if (body.Table().Of(type) is Declared declared && Lookup.MemberIn(body, type, name.Text) is { } member)
        {
            if (member is not MethodMember methods) return Wrong(body, name.At, WhyValue(name.Text), arguments);
            var method = methods.Methods[0];
            if (method.Kind != MethodKind.Instance) return Wrong(body, name.At, $"{name.Text} belongs to the type; write {body.Show(type)}.{name.Text}(...)", arguments);
            if (!Lookup.CanSee(body, method.Access, declared.Type)) return Wrong(body, name.At, Lookup.WhyHidden(name.Text, declared.Type), arguments);
            return Finish(body, at, new Callee(name.Text, name.At, methods.Methods, declared.Arguments, receiver, false), Written(body, syntax.TypeArguments), arguments);
        }
        var written = Written(body, syntax.TypeArguments);
        switch (FindExtension(body, receiver.Type, name.Text, written))
        {
            case MethodMember found: return Finish(body, at, new Callee(name.Text, name.At, found.Methods, [], receiver, true), written, arguments);
            case UnclearExtension why: return Wrong(body, name.At, why.Why, arguments);
            case NoExtension:
                if (written.Contains(TypeTable.Unknown)) return Lost(body, at, arguments);
                return inside is { } x ? Wrong(body, syntax.Of.At, Lookup.WhyMaybe(body, x), arguments) : Wrong(body, name.At, NoMethod(body, type, name.Text, written), arguments);
        }
        throw new Exception("neither found nor missing");
    }

    // The own namespace first, then outside of any, then all that are used: the first of the three that has one for this type.
    static Extension FindExtension(BodyReader body, TypeId type, string name, List<TypeId> written)
    {
        foreach (var spaces in body.Where().Scope.Levels())
        {
            List<MethodMember> found = [];
            foreach (var space in spaces)
                foreach (var home in body.Contents.ExtensionsOf(space, name))
                    if (body.Contents.MemberOf(home, name) is { } member && member is MethodMember methods && methods.Methods.Any(method => Extends(body, method, type, written))) found.Add(methods);
            if (found.Count > 1) return new UnclearExtension($"{name} is one of {Home(body, found[0])} or of {Home(body, found[1])}; write the type in front");
            // All of them, in the order of the kinds of numbers.
            if (found.Count > 0) return found[0];
        }
        return new NoExtension();
    }

    static bool Extends(BodyReader body, Method method, TypeId type, List<TypeId> written) =>
        method.Kind == MethodKind.Extension && Lookup.CanSee(body, method.Access, method.In) && Inference.Extended(body, method, type, written) != null;

    static string Home(BodyReader body, MethodMember methods) => body.Table().WholeNameOf(methods.Methods[0].In);

    // The types in the < > of a call. What a T stands for is only handed on, as a local is.
    static List<TypeId> Written(BodyReader body, List<TypeSyntax> types) => types.Select(syntax => body.Reader.Read(syntax, TypeUse.Local));

    // ---- The method is found

    static Operand Finish(BodyReader body, Place at, Callee callee, List<TypeId> written, List<ArgumentSyntax> syntaxes)
    {
        var first = body.To.Extent();
        List<Given> given = [];
        if (callee.IsExtension && callee.Receiver is { } extended) given.Add(new Given(null, extended.At, new Operand(extended.At, new Typed(extended.Type, extended.Code, null))));
        foreach (var argument in Arguments.Read(body, syntaxes)) given.Add(argument);
        var arguments = given.Select(argument => new CallArgument { At = argument.At, Value = argument.Value is Operand x ? x : null, Lambda = argument.Value is Waiting y ? y : null });
        var result = Fit(body, at, callee, written, given, arguments);
        foreach (var argument in arguments)
            if (argument.Lambda is { } lambda && argument.Read == null) Lambdas.ReadLost(body, lambda);
        if (result.Form is not Failed && callee.Receiver is { } receiver && !callee.IsExtension && FieldOf(body, receiver.Code) is { } field && body.Contents.CanHaveMethods(receiver.Type))
            body.To.Calls = Few.With(body.To.Calls, new WrittenCall(field, callee.Name, first, body.To.Extent(), receiver.At));
        return result;
    }

    // Where the value stands to C# as well; null for a copy. Of a part C# makes one.
    static FieldKey? FieldOf(BodyReader body, Expression code) => code switch
    {
        LoadStatic x => new FieldKey(null, x.Static),
        LoadField x => body.FieldOf(x.Object, x.Field),
        _ => null,
    };

    static Operand Fit(BodyReader body, Place at, Callee callee, List<TypeId> written, List<Given> given, List<CallArgument> arguments)
    {
        var first = callee.Methods[0];
        if (body.Contents.Caret is { } caret)
        {
            Offers.OfArguments(caret, Offers.ParametersOf(caret, first), given);
            OpenCalls.OfMethod(body, caret, callee, first, [], given);
        }
        var slots = SlotsOf(first);
        if (Arguments.Place(body, at, callee.Name, "argument", slots, given) is not { } places) return Operands.Fail(at);
        if (FillVariables(body, at, callee, first, written, places.Select(place => slots[place].Type), arguments) is not { } types) return Operands.Fail(at);
        if (Choose(body, callee, places, types, arguments) is not { } method)
            return arguments.Any(argument => argument.IsWrong()) ? Operands.Fail(at) : body.Fail(at, $"there is no {callee.Name} for {arguments.Select(argument => Describe(body, argument)).Join(" and ")}");
        if (body.Contents.Caret is { } open) OpenCalls.OfMethod(body, open, callee, method, types, given);
        if (body.Purpose == Purpose.Initial && !method.IsForInitial)
            return body.Fail(at, $"an initial value does not call {callee.Name}; here stand new, [ ], calculations and the functions of the library that are marked [Initial]");

        var filled = SlotsOf(method).Select(slot => slot with { Type = body.Table().Fill(slot.Type, types) });
        List<Placed> placed = [];
        for (var i = 0; i < arguments.Count; i++)
            placed.Add(new Placed(places[i], arguments[i].At, Convert(body, arguments[i], filled[places[i]].Type)));
        if (callee.Receiver is { } receiver && !callee.IsExtension)
        {
            filled = [new Slot("this", receiver.Type, null), .. filled];
            placed = [new Placed(0, receiver.At, receiver.Code), .. placed.Select(one => one with { Slot = one.Slot + 1 })];
        }
        var arranged = Arguments.Fill(body, filled, placed);
        return Write(body, at, method, types, arranged);
    }

    static List<Slot> SlotsOf(Method method) => method.Parameters.Select(parameter => new Slot(parameter.Name, parameter.Type, parameter.Default));

    static List<TypeId>? FillVariables(BodyReader body, Place at, Callee callee, Method method, List<TypeId> written, List<TypeId> parameters, List<CallArgument> arguments)
    {
        List<TypeId> types = [];
        if (written.Count > 0)
        {
            if (written.Count != method.OwnVariables)
            {
                body.Wrong(callee.At, $"{callee.Name} takes {Words.Counted(method.OwnVariables, "type")}, not {written.Count}");
                return null;
            }
            types = [.. callee.OfType, .. written];
        }
        else if (method.OwnVariables == 0) types = callee.OfType;
        else if (Inference.Find(body, at, method, callee.OfType, parameters, arguments) is { } found) types = found;
        else return null;
        for (var i = 0; i < types.Count; i++)
            if (!Inference.Fits(body, types[i], method.Variables[i]))
            {
                body.Wrong(at, $"{callee.Name} is not for {body.Show(types[i])}");
                return null;
            }
        return types;
    }

    // The first method that takes the arguments. There are several only for several kinds of numbers, the narrowest first.
    static Method? Choose(BodyReader body, Callee callee, List<int> places, List<TypeId> types, List<CallArgument> arguments)
    {
        if (callee.Methods.Count == 1) return callee.Methods[0];
        foreach (var method in callee.Methods)
        {
            var parameters = method.Parameters;
            var fits = true;
            for (var i = 0; i < arguments.Count; i++)
                if (fits && !Takes(body, arguments[i], body.Table().Fill(parameters[places[i]].Type, types))) fits = false;
            if (fits) return method;
        }
        return null;
    }

    static bool Takes(BodyReader body, CallArgument argument, TypeId type)
    {
        // At a caret nothing is wrong yet: the others say which method it is.
        if (argument.Value is { } value) return value.Form is Failed ? body.Contents.Caret != null : Conversions.Can(body, value, type);
        if (argument.Lambda is not { } lambda || Inference.FuncIn(body.Table(), type) is not { } func || func.Parameters.Count != lambda.Syntax.Parameters.Count) return false;
        var read = argument.Read ?? Lambdas.Read(body, lambda, func.Parameters);
        argument.Read = read;
        return read.Value.Form is not Failed && Conversions.Can(read.Inside, read.Value, func.Result);
    }

    static string Describe(BodyReader body, CallArgument argument)
    {
        if (argument.Value is { } value && value.Form is Typed typed) return body.Show(typed.Type);
        return argument.Read is { } read && read.Value.Form is Typed given ? $"a lambda that gives {body.A(given.Type)}" : "this";
    }

    static Expression Convert(BodyReader body, CallArgument argument, TypeId type)
    {
        if (argument.Value is { } value) return Conversions.To(body, value, type);
        if (argument.Lambda is not { } lambda || type == TypeTable.Unknown) return Writer.Broken;
        if (Inference.FuncIn(body.Table(), type) is not { } func)
        {
            body.Wrong(argument.At, $"{body.A(type)} stands here, not a lambda");
            return Writer.Broken;
        }
        if (!Lambdas.TakesAll(body, lambda.Syntax, func)) return Writer.Broken;
        var read = argument.Read ?? Lambdas.Read(body, lambda, func.Parameters);
        argument.Read = read;
        return Lambdas.Finish(body, argument.At, read, func, type);
    }

    // ---- The IL of the call

    static Operand Write(BodyReader body, Place at, Method method, List<TypeId> types, Arranged arguments)
    {
        var result = body.Table().Fill(method.Result, types);
        var values = arguments.Values;
        if (method.Asked is { } wanted) body.To.Asks = Few.With(body.To.Asks, new Ask(method.In, wanted));
        if (method.Kind == MethodKind.Instance && method.In == body.Table().Library.List)
            return new Operand(at, new NoResult(method.Name, [.. arguments.First, OnList(at, method.Name, values)]));
        Expression code = method.Asked is { } place
            ? new CallInterface(values[0], place, values.Skip(1), result)
            : IsFilled(body.Table(), method) ? new NewFilled(values[0], values[1], result)
            : new Call(body.Use(TargetOf(body.Table(), method), types, at), values, result);
        return result == Types.None
            ? new Operand(at, new NoResult(method.Name, [.. arguments.First, Writer.Make(at, new Evaluate(code))]))
            : Operands.Of(at, result, Writer.After(arguments.First, code));
    }

    // The one method that Lists leaves to the runtime.
    static bool IsFilled(TypeTable table, Method method) =>
        !method.HasBody && table.WholeNameOf(method.In) == $"{Known.Library}.Lists";

    static Statement OnList(Place at, string name, List<Expression> values) => Writer.Make(at, name switch
    {
        "Add" => new AddItem(values[0], values[1]),
        "Insert" => new InsertItem(values[0], values[1], values[2]),
        "RemoveAt" => new RemoveItem(values[0], values[1]),
        "Clear" => new ClearList(values[0]),
        _ => throw new Exception($"nobody writes {name} of a List"),
    });

    // The questions of Keys are answered for each type by a function that Bind writes.
    static Target TargetOf(TypeTable table, Method method)
    {
        if (method.HasBody || table.WholeNameOf(method.In) != $"{Known.Inside}.Keys") return method;
        return method.Name switch
        {
            "Same" => Ability.Same,
            "Hash" => Ability.Hash,
            "Order" => Ability.Order,
            _ => method,
        };
    }

    // A method of one of the containers, for what the language writes in another way: Get, Set, Size, Add.
    public static Expression OnObject(BodyReader body, Place at, Expression container, TypeId type, string name, List<Expression> arguments)
    {
        if (body.Table().Of(type) is not Declared declared) throw new Exception($"{body.Show(type)} is no container");
        var method = body.Contents.MethodIn(declared.Type, name);
        var types = body.Contents.ArgumentsOf(type);
        var result = body.Table().Fill(method.Result, types);
        return new Call(body.Use(method, types, at), [container, .. arguments], result);
    }
}

// What a method is called on.
record struct Receiver(Place At, TypeId Type, Expression Code);

// The methods that a name means. OfType stands for the T's of their type. An extension takes its receiver as the first argument.
record struct Callee(string Name, Place At, List<Method> Methods, List<TypeId> OfType, Receiver? Receiver, bool IsExtension);

// An argument on its way: a value, or a lambda that is read as soon as the types of its parameters are known.
class CallArgument
{
    public required Place At;
    public required Operand? Value;
    public required Waiting? Lambda;
    public ReadLambda? Read = null;

    public bool IsWrong() => Value is { } value && value.Form is Failed || Read is { } read && read.Value.Form is Failed;
}

union Extension(MethodMember, UnclearExtension, NoExtension);
record struct UnclearExtension(string Why);
record struct NoExtension();
