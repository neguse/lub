using Il;
using Shapes;

namespace Bind;

// Every type in what a piece became that has a T in it.
class OpenTypes
{
    public required TypeTable Table;
    public List<TypeId> Found = [];
    HashSet<TypeId> seen = [];

    public static List<TypeId> In(TypeTable table, Written written)
    {
        var types = new OpenTypes { Table = table };
        foreach (var function in written.Functions)
        {
            foreach (var local in function.Locals) types.Add(local.Type);
            types.Add(function.Result);
            types.All(function.Body);
        }
        return types.Found;
    }

    void Add(TypeId type)
    {
        if (!Table.IsOpen(type) || seen.Contains(type)) return;
        seen.Add(type);
        Found.Add(type);
    }

    void All(List<Statement> statements)
    {
        foreach (var statement in statements)
            switch (statement.Form)
            {
                case StoreLocal x: Value(x.Value); break;
                case StoreStatic x: Value(x.Value); break;
                case StoreField x: Every([x.Object, x.Value]); break;
                case StoreItem x: Every([x.List, x.At, x.Value]); break;
                case AddItem x: Every([x.List, x.Value]); break;
                case AddItems x: Every([x.List, x.From]); break;
                case AddMemory x: Every([x.List, x.From]); break;
                case InsertItem x: Every([x.List, x.At, x.Value]); break;
                case RemoveItem x: Every([x.List, x.At]); break;
                case ClearList x: Value(x.List); break;
                case Evaluate x: Value(x.Value); break;
                case If x:
                    Value(x.Condition);
                    All(x.Then);
                    All(x.Else);
                    break;
                case Switch x:
                    Value(x.On);
                    foreach (var arm in x.Arms) All(arm.Body);
                    All(x.Else ?? []);
                    break;
                case Loop x:
                    All(x.Body);
                    All(x.Step);
                    break;
                case Return x: Value(x.Value); break;
                case Stop x: Value(x.Text); break;
                case Break or Continue: break;
            }
    }

    void Every(List<Expression> all)
    {
        foreach (var one in all) Value(one);
    }

    void Value(Expression code)
    {
        Add(Types.Of(code));
        switch (code)
        {
            case IntLiteral or LongLiteral or FloatLiteral or DoubleLiteral or BoolLiteral or StringLiteral or EnumLiteral or LoadLocal or LoadStatic: break;
            case LoadField x: Value(x.Object); break;
            case LoadPart x: Value(x.Value); break;
            case LoadItem x: Every([x.List, x.At]); break;
            case LoadCount x: Value(x.List); break;
            case LoadCase x: Value(x.Union); break;
            case Arithmetic x: Every([x.Left, x.Right]); break;
            case Negate x: Value(x.Of); break;
            case Convert x: Value(x.Of); break;
            case Compare x: Every([x.Left, x.Right]); break;
            case Equal x: Every([x.Left, x.Right]); break;
            case Not x: Value(x.Of); break;
            case And x: Every([x.Left, x.Right]); break;
            case Or x: Every([x.Left, x.Right]); break;
            case Conditional x: Every([x.Condition, x.Then, x.Else]); break;
            case NewValue x: Every(x.Parts); break;
            case NewCase x: Value(x.Of); break;
            case NewObject x:
                foreach (var field in x.Fields) Value(field.Value);
                break;
            case NewList x: Every(x.Items); break;
            case NewFilled x: Every([x.Item, x.Count]); break;
            case NewString x: Every(x.Pieces); break;
            case NewFunc x: Every(x.Keeps); break;
            case IsCase x: Value(x.Union); break;
            case EnumNumber x: Value(x.Of); break;
            case AsInterface x: Value(x.Object); break;
            case Call x: Every(x.Arguments); break;
            case CallExternal x: Every(x.Arguments); break;
            case CallInterface x:
                Value(x.Object);
                Every(x.Arguments);
                break;
            case CallFunc x:
                Value(x.Func);
                Every(x.Arguments);
                break;
            case Sequence x:
                All(x.First);
                Value(x.Then);
                break;
        }
    }
}
