using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Why source is read. An initial value and a const can hold less than a method.
enum Purpose { Run, Initial, Constant }

// Where a local has a value: everywhere, only where its pattern fits, or not yet, because its own value is being read.
enum HasValue { Always, InPattern, NotYet }

record struct LocalRule(HasValue Has, bool IsFixed);

// The function that is being read: a method, a lambda in it or an initial value.
class BodyReader
{
    public required Written To;
    public required TypeReader Reader;
    public required Contents Contents;
    public required Purpose Purpose;
    public required BodyReader? Around; // where a lambda stands
    public required TypeId Result; // Unknown in a lambda
    public StaticNumber? Initial = null; // the static whose initial value is read
    public Scopes Scopes = new Scopes { };
    public List<Local> Locals = [];
    public List<LocalRule> Rules = [];
    public List<Place> Places = []; // where each local has its name
    public int? This = null;
    public Certain Here = new Certain([], Way.Real);
    public List<int> Assigned = []; // the locals that the assignments so far have set, one after the other
    public List<Exit> Exits = [];
    public int NextLoop = 0;
    // The locals of Around that the lambda keeps, and the locals here that hold them.
    public List<int> Kept = [];
    public List<int> Keeps = [];

    // `name` is where the name of the piece stands. `isTold`: whether what each expression turned out to be is kept for the tests.
    public static BodyReader Start(Contents contents, Site site, Place name, Purpose purpose, TypeId result, bool isTold)
    {
        var body = new BodyReader
        {
            To = new Written { Name = name, Findings = isTold ? [] : null },
            Purpose = purpose,
            Around = null,
            Result = result,
            Contents = contents,
            Reader = new TypeReader { Contents = contents, Site = site },
        };
        body.Scopes.Enter();
        return body;
    }

    public static BodyReader Inside(BodyReader around) => new BodyReader
    {
        To = around.To,
        Reader = around.Reader,
        Contents = around.Contents,
        Purpose = around.Purpose,
        Around = around,
        Result = TypeTable.Unknown,
    };

    public TypeTable Table() => Contents.Table;
    public string Show(TypeId type) => Contents.Table.Show(type);
    public string A(TypeId type) => Contents.Table.A(type);
    public Site Where() => Reader.Site;

    public void Wrong(Place at, string text)
    {
        Contents.For.Wrong(at, text);
    }

    public Operand Fail(Place at, string text)
    {
        Wrong(at, text);
        return Operands.Fail(at);
    }

    // ---- Locals

    // One that the writer has named. The name _ takes the value and nobody can read it.
    public int Declare(Name name, TypeId type, LocalRule rule)
    {
        var local = Add(name, type, rule);
        if (name.Text == "_" || name.Text == "") return local;
        if (Scopes.Declare(name.Text, local) is { } why) Wrong(name.At, why);
        else if (Where().Variables.Any(variable => Show(variable) == name.Text)) Wrong(name.At, $"{name.Text} is a type parameter");
        return local;
    }

    int Add(Name name, TypeId type, LocalRule rule)
    {
        Locals.Add(new Local(name.Text, type));
        Rules.Add(rule);
        Places.Add(name.At);
        return Locals.Count - 1;
    }

    // One without a name, for what is read more than once.
    public int AddTemporary(TypeId type) => Add(new Name(To.Name, ""), type, new LocalRule(HasValue.Always, true));

    public Expression Load(int local) => new LoadLocal(local, Locals[local].Type);

    // The value as something that can be read again and again; `first` gets the statement that keeps it.
    public Expression Hold(List<Statement> first, Place at, Expression code)
    {
        if (Writer.IsSteady(code)) return code;
        var local = AddTemporary(Types.Of(code));
        first.Add(Writer.Make(at, new StoreLocal(local, code)));
        return Load(local);
    }

    // The local of this name, here or around a lambda. There it becomes one that the lambda keeps.
    public int? FindLocal(string name, Place at)
    {
        if (FindOwn(name, at) is { } own)
        {
            AskValue(own, at);
            if (Inference.FuncIn(Table(), Locals[own].Type) != null) To.Funcs = Few.With(To.Funcs, name);
            return own;
        }
        if (Around is not { } around || around.FindLocal(name, at) is not { } outer) return null;
        Scopes.Use(name);
        return Keep(outer);
    }

    public void AskValue(int local, Place at)
    {
        switch (Rules[local].Has)
        {
            case HasValue.Always: break;
            case HasValue.InPattern:
                if (!IsSet(local)) Wrong(at, $"{Locals[local].Name} has no value here; it has one only where its pattern fits");
                break;
            case HasValue.NotYet: Wrong(at, $"{Locals[local].Name} has no value yet; this is where it gets one"); break;
        }
    }

    // Whether it has its value here.
    public bool IsSet(int local) => Rules[local].Has switch
    {
        HasValue.Always => true,
        HasValue.InPattern => Here.IsSet(local),
        HasValue.NotYet => false,
    };

    public int? FindOwn(string name, Place at)
    {
        if (Scopes.IsElsewhere(name)) Wrong(at, $"{name} belongs to another section of this switch; declare it in front of the switch, or give this one another name");
        return Scopes.Find(name);
    }

    public bool HasLocal(string name) => TypeOfLocal(name) != null;

    // The type of the local of this name, without using the local; null when there is none.
    public TypeId? TypeOfLocal(string name) => Scopes.Find(name) is { } own ? Locals[own].Type : Around is { } around ? around.TypeOfLocal(name) : null;

    // The name stands for something else than a local here, so no local further down in the same block can have it.
    public void UseElsewhere(string name)
    {
        Scopes.Use(name);
        if (Around is { } around) around.UseElsewhere(name);
    }

    int Keep(int outer)
    {
        for (var i = 0; i < Kept.Count; i++)
            if (Kept[i] == outer) return Keeps[i];
        if (Around is not { } around) throw new Exception("only a lambda keeps something");
        var local = Add(new Name(around.Places[outer], around.Locals[outer].Name), around.Locals[outer].Type, new LocalRule(HasValue.Always, true));
        Kept.Add(outer);
        Keeps.Add(local);
        return local;
    }

    // The object or the value that the method belongs to; null where there is none.
    public Expression? LoadThis(Place at)
    {
        if (This is { } own) return Load(own);
        if (Around is not { } around || around.LoadThis(at) is not { } outer) return null;
        if (!Contents.IsClass(Types.Of(outer))) Wrong(at, "a lambda in a method of a value can not use the value itself; put what it needs into a local first");
        if (outer is LoadLocal load) return Load(Keep(load.Local));
        return null;
    }

    // Whether there is a `this`, without using it.
    public bool HasThis() => This != null || Around is { } around && around.HasThis();

    // ---- What is written

    public Operand Note(Operand operand)
    {
        if (To.Findings is { } findings)
        {
            if (operand.Form is Typed typed) findings.Add(new Finding(operand.At, typed.Type, typed.Constant, false));
            if (operand.Form is SwitchOperand choice && choice.IsSmall) findings.Add(new Finding(operand.At, Types.Int, null, false));
        }
        return operand;
    }

    public void NotePlace(Place at, TypeId type)
    {
        if (To.Findings is { } findings) findings.Add(new Finding(at, type, null, true));
        if (Contents.Caret is { } caret) caret.Want(at, type);
    }

    // The field of the object that the code gives.
    public FieldKey? FieldOf(Expression code, int field) => Table().Of(Types.Of(code)) is Declared x ? new FieldKey(x.Type, field) : null;

    // A call of a function with these types for its T's, as a number in Uses.
    public int Use(Target target, List<TypeId> arguments, Place at)
    {
        To.Uses.Add(new Use(target, arguments, at));
        return To.Uses.Count - 1;
    }

    public void Finish(int function, List<Statement> code, TypeId result, int parameters)
    {
        To.Functions[function] = new Template(Locals, Order(), parameters + Keeps.Count, result, code);
    }

    // What a lambda keeps comes first.
    List<int> Order()
    {
        if (Keeps.Count == 0) return [];
        var order = Lists.Repeat(-1, Locals.Count);
        for (var i = 0; i < Keeps.Count; i++) order[Keeps[i]] = i;
        var next = Keeps.Count;
        for (var i = 0; i < order.Count; i++)
            if (order[i] < 0)
            {
                order[i] = next;
                next++;
            }
        return order;
    }
}
