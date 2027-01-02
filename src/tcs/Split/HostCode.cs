using Il;
using Shapes;

namespace Split;

enum NodeKind
{
    Int, Float, Written, Bool, Name, Text, Local, Static, Field, Part, Item, Count, Case, IsCase, Arithmetic, Negate, Convert, Compare, Equal, Not, And, Or, Conditional,
    Value, OfCase, List, Filled, Number, Call, External, Interface, Pair,
}
record struct NodeKey(NodeKind Kind, int A, int B, int C);
record struct Repeated(int Item, int Count); // nodes of a list with the same item so many times

// The expressions that the CPU calculates before a draw. What says the same has the same number, so nothing is calculated or sent twice.
class HostCode
{
    public const int None = -1;
    public List<Expression> Nodes = [];
    public List<NodeKey> Keys = [];
    Dictionary<NodeKey, int> numbers = [];
    Dictionary<string, int> texts = [];
    Dictionary<int, List<int>> children = []; // of a Value and of a List

    int Add(NodeKind kind, int a, int b, int c, Expression node)
    {
        var key = new NodeKey(kind, a, b, c);
        if (numbers.GetOrNull(key) is { } known) return known;
        Nodes.Add(node);
        Keys.Add(key);
        numbers[key] = Nodes.Count - 1;
        return Nodes.Count - 1;
    }

    public TypeId TypeOf(int node) => Types.Of(Nodes[node]);

    // ---- Literals

    public int Int(int value) => Add(NodeKind.Int, value, 0, 0, new IntLiteral(value));
    public int Float(float value) => Add(NodeKind.Float, Bits.OfFloat(value), 0, 0, new FloatLiteral(value));
    public int Bool(bool value) => Add(NodeKind.Bool, value ? 1 : 0, 0, 0, new BoolLiteral(value));
    public int Name(EnumLiteral x) => Add(NodeKind.Name, x.Number, x.Type.Number, 0, x);
    public int Nothing() => Value([], Types.None);

    public int Text(string value)
    {
        var number = texts.GetOrNull(value) ?? texts.Count;
        texts[value] = number;
        return Add(NodeKind.Text, number, 0, 0, new StringLiteral(value));
    }

    // A float where the writer of the game wrote it. The host function has its value in a local, so it is itself, whatever it says.
    public int? WrittenOrNull(int function, int which) => numbers.GetOrNull(new NodeKey(NodeKind.Written, function, which, 0));
    public int Written(int function, int which, int local) => Add(NodeKind.Written, function, which, 0, new LoadLocal(local, Types.Float));

    public bool? KnownBool(int node) => Keys[node].Kind == NodeKind.Bool ? Keys[node].A == 1 : null;
    public int? KnownInt(int node) => Keys[node].Kind == NodeKind.Int ? Keys[node].A : null;
    public List<int>? KnownItems(int node) => Keys[node].Kind == NodeKind.List ? children[node] : null;
    public Repeated? KnownRepeated(int node) => Keys[node].Kind == NodeKind.Filled && KnownInt(Keys[node].C) is { } count ? new Repeated(Keys[node].B, count) : null;
    public bool IsLiteral(int node) => Keys[node].Kind switch { NodeKind.Int or NodeKind.Float or NodeKind.Bool or NodeKind.Name => true, _ => false };

    // ---- What reads

    public int Local(int local, TypeId type) => Add(NodeKind.Local, local, 0, 0, new LoadLocal(local, type));
    public int Static(LoadStatic x) => Add(NodeKind.Static, x.Static, 0, 0, x);
    public int Field(int of, int field, TypeId type) => Add(NodeKind.Field, of, field, 0, new LoadField(Nodes[of], field, type));
    public int Item(int list, int at, TypeId type) => KnownRepeated(list) is { } same ? same.Item : Add(NodeKind.Item, list, at, 0, new LoadItem(Nodes[list], Nodes[at], type));
    public int Count(int list) => KnownRepeated(list) is { } same ? Int(same.Count) : Add(NodeKind.Count, list, 0, 0, new LoadCount(Nodes[list]));
    public int Part(int of, int part, TypeId type) => children.GetOrNull(of) is { } parts ? parts[part] : Add(NodeKind.Part, of, part, 0, new LoadPart(Nodes[of], part, type));
    public int Case(int of, int number, TypeId type) => Keys[of].Kind == NodeKind.OfCase ? Keys[of].C : Add(NodeKind.Case, of, number, 0, new LoadCase(Nodes[of], number, type));
    public int IsCase(int of, int number) => Keys[of].Kind == NodeKind.OfCase ? Bool(Keys[of].B == number) : Add(NodeKind.IsCase, of, number, 0, new IsCase(Nodes[of], number));
    public int Number(int name) => Nodes[name] is EnumLiteral x ? Int(x.Number) : Add(NodeKind.Number, name, 0, 0, new EnumNumber(Nodes[name]));

    // ---- What calculates

    public int Arithmetic(ArithmeticOperator operation, NumberKind number, int left, int right)
    {
        if (number == NumberKind.Int && KnownInt(left) is { } a && KnownInt(right) is { } b)
            switch (operation)
            {
                case ArithmeticOperator.Add: return Int(a + b);
                case ArithmeticOperator.Subtract: return Int(a - b);
                case ArithmeticOperator.Multiply: return Int(a * b);
                default: break;
            }
        return Add(NodeKind.Arithmetic, OfOperator(operation) * 8 + OfNumber(number), left, right, new Arithmetic(operation, number, Nodes[left], Nodes[right]));
    }

    public int Compare(Relation relation, NumberKind number, int left, int right)
    {
        if (number == NumberKind.Int && left == right) return Bool(relation == Relation.Equal || relation == Relation.LessOrEqual || relation == Relation.GreaterOrEqual);
        if (number == NumberKind.Int && KnownInt(left) is { } a && KnownInt(right) is { } b)
            return Bool(relation switch
            {
                Relation.Equal => a == b,
                Relation.Unequal => a != b,
                Relation.Less => a < b,
                Relation.LessOrEqual => a <= b,
                Relation.Greater => a > b,
                Relation.GreaterOrEqual => a >= b,
            });
        return Add(NodeKind.Compare, OfRelation(relation) * 8 + OfNumber(number), left, right, new Compare(relation, number, Nodes[left], Nodes[right]));
    }

    public int Negate(NumberKind number, int of) => Add(NodeKind.Negate, OfNumber(number), of, 0, new Negate(number, Nodes[of]));
    public int Convert(NumberKind from, NumberKind to, int of) => Add(NodeKind.Convert, OfNumber(from) * 8 + OfNumber(to), of, 0, new Convert(from, to, Nodes[of]));
    public int Equal(int left, int right) => Add(NodeKind.Equal, left, right, 0, new Equal(Nodes[left], Nodes[right]));
    public int Not(int of) => KnownBool(of) is { } known ? Bool(!known) : Add(NodeKind.Not, of, 0, 0, new Not(Nodes[of]));

    public int And(int left, int right)
    {
        if (left == right) return left;
        if (KnownBool(left) is { } a) return a ? right : left;
        if (KnownBool(right) is { } b) return b ? left : right;
        return Add(NodeKind.And, left, right, 0, new And(Nodes[left], Nodes[right]));
    }

    public int Or(int left, int right)
    {
        if (left == right) return left;
        if (KnownBool(left) is { } a) return a ? left : right;
        if (KnownBool(right) is { } b) return b ? right : left;
        return Add(NodeKind.Or, left, right, 0, new Or(Nodes[left], Nodes[right]));
    }

    public int Conditional(int condition, int then, int otherwise)
    {
        if (then == otherwise) return then;
        if (KnownBool(condition) is { } known) return known ? then : otherwise;
        return Add(NodeKind.Conditional, condition, then, otherwise, new Conditional(Nodes[condition], Nodes[then], Nodes[otherwise]));
    }

    // ---- What makes something of many

    public int Value(List<int> parts, TypeId type)
    {
        var node = Add(NodeKind.Value, type.Number, All(parts), 0, new NewValue(Each(parts), type));
        children[node] = parts;
        return node;
    }

    public int OfCase(int number, int of, TypeId type) => Add(NodeKind.OfCase, type.Number, number, of, new NewCase(number, Nodes[of], type));
    public int List(List<int> items, TypeId type)
    {
        var node = Add(NodeKind.List, type.Number, All(items), 0, new NewList(Each(items), type));
        children[node] = items;
        return node;
    }

    public int Filled(int item, int count, TypeId type) => Add(NodeKind.Filled, type.Number, item, count, new NewFilled(Nodes[item], Nodes[count], type));
    public int Call(int function, List<int> arguments, TypeId type) => Add(NodeKind.Call, function, All(arguments), 0, new Call(function, Each(arguments), type));
    public int External(int external, List<int> arguments, TypeId type) => Add(NodeKind.External, external, All(arguments), 0, new CallExternal(external, Each(arguments), type));
    public int AsInterface(int of, TypeId type) => Add(NodeKind.Interface, of, type.Number, 0, new AsInterface(Nodes[of], type));

    List<Expression> Each(List<int> nodes) => nodes.Select(node => Nodes[node]);

    // One number for a whole row of them.
    int All(List<int> nodes)
    {
        var all = None;
        foreach (var node in nodes) all = Add(NodeKind.Pair, all, node, 0, new IntLiteral(0));
        return all;
    }

    // Both conditions. None is one that always holds.
    public int Both(int one, int other)
    {
        if (one == None || KnownBool(one) == true) return other == None || KnownBool(other) == true ? None : other;
        return other == None || KnownBool(other) == true ? one : And(one, other);
    }

    static int OfNumber(NumberKind number) => number switch { NumberKind.Byte => 0, NumberKind.Int => 1, NumberKind.Long => 2, NumberKind.Float => 3, NumberKind.Double => 4 };
    static int OfRelation(Relation relation) => relation switch { Relation.Equal => 0, Relation.Unequal => 1, Relation.Less => 2, Relation.LessOrEqual => 3, Relation.Greater => 4, Relation.GreaterOrEqual => 5 };
    static int OfOperator(ArithmeticOperator operation) => operation switch
    {
        ArithmeticOperator.Add => 0,
        ArithmeticOperator.Subtract => 1,
        ArithmeticOperator.Multiply => 2,
        ArithmeticOperator.Divide => 3,
        ArithmeticOperator.Remainder => 4,
        ArithmeticOperator.And => 5,
        ArithmeticOperator.Or => 6,
        ArithmeticOperator.Xor => 7,
        ArithmeticOperator.ShiftLeft => 8,
        ArithmeticOperator.ShiftRight => 9,
        ArithmeticOperator.ShiftRightUnsigned => 10,
    };
}
