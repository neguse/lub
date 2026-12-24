using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// x => ..., a function of its own that keeps what it needs from the place where it stands.
static class Lambdas
{
    // Whether it has a name for each value that it is handed.
    public static bool TakesAll(BodyReader body, LambdaSyntax lambda, Callable func)
    {
        if (func.Parameters.Count == lambda.Parameters.Count) return true;
        body.Wrong(lambda.At, $"this lambda is handed {Words.Counted(func.Parameters.Count, "value")}, not {lambda.Parameters.Count}");
        return false;
    }

    public static ReadLambda Read(BodyReader body, Waiting lambda, List<TypeId> parameters)
    {
        var inside = BodyReader.Inside(body);
        var function = body.To.Functions.Count;
        body.To.Functions.Add(new Template([], [], 0, TypeTable.Unknown, []));
        inside.Scopes.Enter();
        for (var i = 0; i < parameters.Count; i++) _ = inside.Declare(lambda.Syntax.Parameters[i], parameters[i], new LocalRule(HasValue.Always, true));
        // It is read later than what stands behind it, and still knows only what was certain here.
        var here = body.Here;
        body.Here = lambda.Here;
        var value = Expressions.Read(inside, lambda.Syntax.Value);
        body.Here = here;
        return new ReadLambda(function, inside, parameters, value);
    }

    // A lambda that nobody can take. What is wrong in it is said all the same; nothing is known of what it is handed.
    public static void ReadLost(BodyReader body, Waiting lambda)
    {
        _ = Read(body, lambda, lambda.Syntax.Parameters.Select(parameter => TypeTable.Unknown));
    }

    // The function as a value of this type. `func` is the type without the ? that a parameter of the library may have.
    public static Expression Finish(BodyReader body, Place at, ReadLambda lambda, Callable func, TypeId type)
    {
        var code = Conversions.To(lambda.Inside, lambda.Value, func.Result);
        lambda.Inside.Finish(lambda.Function, [Writer.Make(lambda.Value.At, new Return(code))], func.Result, lambda.Parameters.Count);
        var made = new NewFunc(body.Use(new LambdaTarget(lambda.Function), [], at), lambda.Inside.Kept.Select(local => body.Load(local)), body.Table().InMaybe(type) ?? type);
        return body.Table().InMaybe(type) == null ? made : new NewCase(1, made, type);
    }
}

// A lambda whose value has been read. What it gives is converted when the type of its result is known.
record struct ReadLambda(int Function, BodyReader Inside, List<TypeId> Parameters, Operand Value);
