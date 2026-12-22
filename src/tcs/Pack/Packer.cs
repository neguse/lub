using Code;
using Common;
using Reload;
using Shapes;

namespace Pack;

// A Module and a Plan as bytes: everything in the order in which the contract declares it, so the reader needs no table. The number before a
// case is its place in the declaration of its union.
static class Packer
{
    // Goes up when the bytes of the same Module or Plan become other ones.
    const int Version = 1;

    public static List<byte> Pack(Module module)
    {
        var to = Start();
        to.WriteInt(module.Files.Count);
        foreach (var file in module.Files)
        {
            to.WriteString(file.Path);
            to.WriteInts(file.LineStarts);
        }
        to.WriteInt(module.Types.Count);
        foreach (var type in module.Types)
        {
            to.WriteString(type.Name);
            WriteShape(to, type.Shape);
        }
        to.WriteInt(module.Statics.Count);
        foreach (var one in module.Statics)
        {
            to.WriteString(one.Name);
            WriteType(to, one.Type);
            to.WriteBool(one.IsReadonly);
            to.WriteInt(one.Initial);
            to.WriteString(one.Written);
            to.WriteInts(one.Reads);
        }
        to.WriteInts(module.StaticOrder);
        to.WriteInt(module.Functions.Count);
        foreach (var function in module.Functions) WriteRoutine(to, function);
        to.WriteInt(module.Externals.Count);
        foreach (var external in module.Externals)
        {
            to.WriteString(external.Name);
            to.WriteBool(external.IsRuntime);
            WriteTypes(to, external.Parameters);
            WriteType(to, external.Result);
        }
        to.WriteInt(module.Games.Count);
        foreach (var game in module.Games)
        {
            to.WriteString(game.Name);
            to.WriteInt(game.Start);
            to.WriteInt(game.Frame);
        }
        to.WriteOptionalInt(module.Main);
        return to.Bytes;
    }

    public static List<byte> PackPlan(Plan plan)
    {
        var to = Start();
        to.WriteInt(plan.Statics.Count);
        foreach (var one in plan.Statics) WriteStaticPlan(to, one);
        to.WriteInt(plan.Types.Count);
        foreach (var type in plan.Types) WriteTypePlan(to, type);
        to.WriteInt(plan.Notes.Count);
        foreach (var note in plan.Notes) to.WriteString(note);
        return to.Bytes;
    }

    static ByteWriter Start()
    {
        var to = new ByteWriter { };
        foreach (var letter in "tcsb".Utf8()) to.WriteByte(letter);
        to.WriteInt(Version);
        return to;
    }

    // ---- Types

    static void WriteType(ByteWriter to, TypeId type)
    {
        to.WriteInt(type.Number);
    }

    static void WriteTypes(ByteWriter to, List<TypeId> types)
    {
        to.WriteInt(types.Count);
        foreach (var type in types) WriteType(to, type);
    }

    static void WriteLocals(ByteWriter to, List<Local> locals)
    {
        to.WriteInt(locals.Count);
        foreach (var local in locals)
        {
            to.WriteString(local.Name);
            WriteType(to, local.Type);
        }
    }

    static void WriteFuncShape(ByteWriter to, FuncShape shape)
    {
        WriteTypes(to, shape.Parameters);
        WriteType(to, shape.Result);
    }

    static void WriteShape(ByteWriter to, Shape shape)
    {
        switch (shape)
        {
            case Plain x:
                to.WriteInt(0);
                to.WriteInt(NumberOfPlain(x));
                break;
            case EnumShape x:
                to.WriteInt(1);
                to.WriteInt(x.Names.Count);
                foreach (var name in x.Names)
                {
                    to.WriteString(name.Name);
                    to.WriteInt(name.Number);
                }
                break;
            case ValueShape x:
                to.WriteInt(2);
                to.WriteInt(x.Parts.Count);
                foreach (var part in x.Parts)
                {
                    to.WriteString(part.Name);
                    WriteType(to, part.Type);
                    to.WriteOptionalInt(part.Default);
                }
                break;
            case MaybeShape x:
                to.WriteInt(3);
                WriteType(to, x.Of);
                break;
            case UnionShape x:
                to.WriteInt(4);
                to.WriteInt(x.Cases.Count);
                foreach (var one in x.Cases)
                {
                    WriteType(to, one.Type);
                    to.WriteBool(one.IsBoxed);
                }
                break;
            case ClassShape x:
                to.WriteInt(5);
                to.WriteInt(x.Fields.Count);
                foreach (var field in x.Fields)
                {
                    to.WriteString(field.Name);
                    WriteType(to, field.Type);
                    to.WriteBool(field.IsRequired);
                }
                to.WriteInt(x.Maker);
                to.WriteInt(x.Implements.Count);
                foreach (var implementation in x.Implements)
                {
                    WriteType(to, implementation.Interface);
                    to.WriteInts(implementation.Functions);
                }
                break;
            case InterfaceShape x:
                to.WriteInt(6);
                to.WriteInt(x.Methods.Count);
                foreach (var method in x.Methods) WriteFuncShape(to, method);
                break;
            case ListShape x:
                to.WriteInt(7);
                WriteType(to, x.Item);
                break;
            case FuncShape x:
                to.WriteInt(8);
                WriteFuncShape(to, x);
                break;
        }
    }

    // ---- Functions

    static void WriteRoutine(ByteWriter to, Routine function)
    {
        to.WriteString(function.Name);
        WriteLocals(to, function.Registers);
        to.WriteInt(function.ParameterCount);
        WriteType(to, function.Result);
        to.WriteInt(function.Instructions.Count);
        foreach (var instruction in function.Instructions) WriteInstruction(to, instruction);
        to.WriteInt(function.Places.Count);
        foreach (var place in function.Places)
        {
            to.WriteInt(place.File);
            to.WriteInt(place.Start);
            to.WriteInt(place.End);
        }
    }

    static void WriteTwo(ByteWriter to, int number, int first, int second)
    {
        to.WriteInt(number);
        to.WriteInt(first);
        to.WriteInt(second);
    }

    static void WriteThree(ByteWriter to, int number, int first, int second, int third)
    {
        WriteTwo(to, number, first, second);
        to.WriteInt(third);
    }

    static void WriteInstruction(ByteWriter to, Instruction instruction)
    {
        switch (instruction)
        {
            case IntOp x: WriteTwo(to, 0, x.Into, x.Value); break;
            case LongOp x:
                to.WriteInt(1);
                to.WriteInt(x.Into);
                to.WriteLong(x.Value);
                break;
            case FloatOp x:
                to.WriteInt(2);
                to.WriteInt(x.Into);
                to.WriteFloat(x.Value);
                break;
            case DoubleOp x:
                to.WriteInt(3);
                to.WriteInt(x.Into);
                to.WriteDouble(x.Value);
                break;
            case StringOp x:
                to.WriteInt(4);
                to.WriteInt(x.Into);
                to.WriteString(x.Value);
                break;
            case CopyOp x: WriteTwo(to, 5, x.Into, x.From); break;
            case LoadStaticOp x: WriteTwo(to, 6, x.Into, x.Static); break;
            case StoreStaticOp x: WriteTwo(to, 7, x.Static, x.From); break;
            case LoadFieldOp x: WriteThree(to, 8, x.Into, x.Object, x.Field); break;
            case StoreFieldOp x: WriteThree(to, 9, x.Object, x.Field, x.From); break;
            case LoadPartOp x: WriteThree(to, 10, x.Into, x.Value, x.Part); break;
            case LoadItemOp x: WriteThree(to, 11, x.Into, x.List, x.At); break;
            case StoreItemOp x: WriteThree(to, 12, x.List, x.At, x.From); break;
            case LoadCountOp x: WriteTwo(to, 13, x.Into, x.List); break;
            case LoadCaseOp x: WriteThree(to, 14, x.Into, x.Union, x.Case); break;
            case AddItemOp x: WriteTwo(to, 15, x.List, x.From); break;
            case AddItemsOp x: WriteTwo(to, 16, x.List, x.From); break;
            case InsertItemOp x: WriteThree(to, 17, x.List, x.At, x.From); break;
            case RemoveItemOp x: WriteTwo(to, 18, x.List, x.At); break;
            case ClearListOp x:
                to.WriteInt(19);
                to.WriteInt(x.List);
                break;
            case ArithmeticOp x:
                WriteThree(to, 20, x.Into, NumberOfOperator(x.Operator), NumberOfKind(x.Number));
                to.WriteInt(x.Left);
                to.WriteInt(x.Right);
                break;
            case NegateOp x: WriteThree(to, 21, x.Into, NumberOfKind(x.Number), x.Of); break;
            case ConvertOp x:
                WriteThree(to, 22, x.Into, NumberOfKind(x.From), NumberOfKind(x.To));
                to.WriteInt(x.Of);
                break;
            case CompareOp x:
                WriteThree(to, 23, x.Into, NumberOfRelation(x.Relation), NumberOfKind(x.Number));
                to.WriteInt(x.Left);
                to.WriteInt(x.Right);
                break;
            case EqualOp x: WriteThree(to, 24, x.Into, x.Left, x.Right); break;
            case NotOp x: WriteTwo(to, 25, x.Into, x.Of); break;
            case NewValueOp x:
                to.WriteInt(26);
                to.WriteInt(x.Into);
                to.WriteInts(x.Parts);
                break;
            case NewCaseOp x: WriteThree(to, 27, x.Into, x.Case, x.Of); break;
            case NewObjectOp x:
                to.WriteInt(28);
                to.WriteInt(x.Into);
                break;
            case NewListOp x:
                to.WriteInt(29);
                to.WriteInt(x.Into);
                to.WriteInts(x.Items);
                break;
            case NewStringOp x:
                to.WriteInt(30);
                to.WriteInt(x.Into);
                to.WriteInts(x.Pieces);
                break;
            case NewFuncOp x:
                WriteTwo(to, 31, x.Into, x.Function);
                to.WriteInts(x.Keeps);
                break;
            case IsCaseOp x: WriteThree(to, 32, x.Into, x.Union, x.Case); break;
            case EnumNumberOp x: WriteTwo(to, 33, x.Into, x.Of); break;
            case AsInterfaceOp x: WriteTwo(to, 34, x.Into, x.Object); break;
            case CallOp x:
                WriteTwo(to, 35, x.Into, x.Function);
                to.WriteInts(x.Arguments);
                break;
            case CallExternalOp x:
                WriteTwo(to, 36, x.Into, x.External);
                to.WriteInts(x.Arguments);
                break;
            case CallInterfaceOp x:
                WriteThree(to, 37, x.Into, x.Object, x.Method);
                to.WriteInts(x.Arguments);
                break;
            case CallFuncOp x:
                WriteTwo(to, 38, x.Into, x.Func);
                to.WriteInts(x.Arguments);
                break;
            case JumpOp x:
                to.WriteInt(39);
                to.WriteInt(x.To);
                break;
            case JumpIfOp x:
                to.WriteInt(40);
                to.WriteInt(x.Condition);
                to.WriteBool(x.Wanted);
                to.WriteInt(x.To);
                break;
            case SwitchOp x:
                to.WriteInt(41);
                to.WriteInt(x.On);
                to.WriteInt(x.Targets.Count);
                foreach (var target in x.Targets)
                {
                    to.WriteInt(target.Number);
                    to.WriteInt(target.To);
                }
                to.WriteInt(x.Else);
                break;
            case ReturnOp x:
                to.WriteInt(42);
                to.WriteInt(x.Value);
                break;
            case StopOp x:
                to.WriteInt(43);
                to.WriteInt(x.Text);
                break;
        }
    }

    // ---- The plan of a reload

    // A case that holds only the reason.
    static void WriteWhy(ByteWriter to, int number, string why)
    {
        to.WriteInt(number);
        to.WriteString(why);
    }

    static void WriteStaticPlan(ByteWriter to, StaticPlan plan)
    {
        switch (plan)
        {
            case Keep x:
                to.WriteInt(0);
                to.WriteInt(x.Old);
                break;
            case Again: to.WriteInt(1); break;
        }
    }

    static void WriteTypePlan(ByteWriter to, TypePlan plan)
    {
        switch (plan)
        {
            case Lost x: WriteWhy(to, 0, x.Why); break;
            case Gone x: WriteWhy(to, 1, x.Why); break;
            case AsItIs: to.WriteInt(2); break;
            case EnumPlan x:
                WriteTwo(to, 3, x.Type, x.Names.Count);
                foreach (var name in x.Names) WriteNamePlan(to, name);
                break;
            case ValuePlan x:
                WriteTwo(to, 4, x.Type, x.Parts.Count);
                foreach (var part in x.Parts) WritePartPlan(to, part);
                break;
            case MaybePlan x:
                to.WriteInt(5);
                to.WriteInt(x.Type);
                break;
            case UnionPlan x:
                WriteTwo(to, 6, x.Type, x.Cases.Count);
                foreach (var one in x.Cases) WriteCasePlan(to, one);
                break;
            case ListPlan x:
                to.WriteInt(7);
                to.WriteInt(x.Type);
                break;
            case ClassPlan x:
                WriteTwo(to, 8, x.Type, x.Fields.Count);
                foreach (var field in x.Fields) WriteFieldPlan(to, field);
                to.WriteOptionalInt(x.Renew);
                break;
            case ByItsClass x:
                WriteTwo(to, 9, x.Type, x.Refusals.Count);
                foreach (var refusal in x.Refusals) WriteWhy(to, refusal.Class, refusal.Why);
                break;
        }
    }

    static void WriteNamePlan(ByteWriter to, NamePlan plan)
    {
        switch (plan)
        {
            case To x:
                to.WriteInt(0);
                to.WriteInt(x.Number);
                break;
            case Instead x:
                to.WriteInt(1);
                WriteWhy(to, x.Number, x.Why);
                break;
        }
    }

    static void WriteCasePlan(ByteWriter to, CasePlan plan)
    {
        switch (plan)
        {
            case To x:
                to.WriteInt(0);
                to.WriteInt(x.Number);
                break;
            case Gone x: WriteWhy(to, 1, x.Why); break;
        }
    }

    static void WritePartPlan(ByteWriter to, PartPlan plan)
    {
        switch (plan)
        {
            case From x:
                to.WriteInt(0);
                to.WriteInt(x.Old);
                break;
            case Fill x:
                to.WriteInt(1);
                to.WriteInt(x.Function);
                break;
            case Lost x: WriteWhy(to, 2, x.Why); break;
        }
    }

    static void WriteFieldPlan(ByteWriter to, FieldPlan plan)
    {
        switch (plan)
        {
            case From x:
                to.WriteInt(0);
                to.WriteInt(x.Old);
                break;
            case AsMade: to.WriteInt(1); break;
            case Lost x: WriteWhy(to, 2, x.Why); break;
        }
    }

    // ---- The numbers of the names of the enums of the contract

    static int NumberOfPlain(Plain plain) => plain switch
    {
        Plain.None => 0,
        Plain.Bool => 1,
        Plain.Byte => 2,
        Plain.Int => 3,
        Plain.Long => 4,
        Plain.Float => 5,
        Plain.Double => 6,
        Plain.String => 7,
    };

    static int NumberOfKind(NumberKind kind) => kind switch
    {
        NumberKind.Byte => 0,
        NumberKind.Int => 1,
        NumberKind.Long => 2,
        NumberKind.Float => 3,
        NumberKind.Double => 4,
    };

    static int NumberOfRelation(Relation relation) => relation switch
    {
        Relation.Equal => 0,
        Relation.Unequal => 1,
        Relation.Less => 2,
        Relation.LessOrEqual => 3,
        Relation.Greater => 4,
        Relation.GreaterOrEqual => 5,
    };

    static int NumberOfOperator(ArithmeticOperator by) => by switch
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
