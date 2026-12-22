using Code;
using Common;
using Reload;
using Shapes;

namespace Pack;

// A Patch as bytes. First the lists of the Module, in its order: how long the list is, how many entries of it the Patch names, and each of them
// behind its number. The Homes are as many as the functions. Then the order of the statics, the games, the Main and the Plan. Inside of an entry
// everything stands in the order in which the contract declares it, and the number before a case is its place in the declaration of its union.
static class Packer
{
    // Goes up when the bytes of the same Patch become other ones.
    const int Version = 3;

    public static List<byte> Pack(Patch patch)
    {
        var to = Start();
        var module = patch.Module;
        to.WriteInt(module.Files.Count);
        to.WriteInt(patch.Files.Count);
        foreach (var number in patch.Files) WriteFile(to, number, module.Files[number]);
        to.WriteInt(module.Types.Count);
        to.WriteInt(patch.Types.Count);
        foreach (var number in patch.Types) WriteInfo(to, number, module.Types[number]);
        to.WriteInt(module.Statics.Count);
        to.WriteInt(patch.Statics.Count);
        foreach (var number in patch.Statics) WriteStatic(to, number, module.Statics[number]);
        to.WriteInt(module.Functions.Count);
        to.WriteInt(patch.Functions.Count);
        foreach (var number in patch.Functions) WriteRoutine(to, number, module.Functions[number]);
        to.WriteInt(module.Homes.Count);
        to.WriteInt(patch.Homes.Count);
        foreach (var number in patch.Homes) WriteHome(to, number, module.Homes[number]);
        to.WriteInt(module.Externals.Count);
        to.WriteInt(patch.Externals.Count);
        foreach (var number in patch.Externals) WriteExternal(to, number, module.Externals[number]);
        to.WriteInts(module.StaticOrder);
        to.WriteInt(module.Games.Count);
        foreach (var game in module.Games)
        {
            to.WriteString(game.Name);
            to.WriteInt(game.Start);
            to.WriteInt(game.Frame);
        }
        to.WriteOptionalInt(module.Main);
        to.WriteBool(patch.Plan != null);
        if (patch.Plan is { } plan) WritePlan(to, plan);
        return to.Bytes;
    }

    static ByteWriter Start()
    {
        var to = new ByteWriter { };
        foreach (var letter in "tcsb".Utf8()) to.WriteByte(letter);
        to.WriteInt(Version);
        return to;
    }

    // ---- Entries, each behind its number

    static void WriteFile(ByteWriter to, int number, FileInfo file)
    {
        to.WriteInt(number);
        to.WriteString(file.Path);
        to.WriteInts(file.LineStarts);
    }

    static void WriteInfo(ByteWriter to, int number, TypeInfo type)
    {
        to.WriteInt(number);
        to.WriteString(type.Name);
        WriteShape(to, type.Shape);
    }

    static void WriteStatic(ByteWriter to, int number, Static one)
    {
        to.WriteInt(number);
        to.WriteString(one.Name);
        WriteType(to, one.Type);
        to.WriteBool(one.IsReadonly);
        to.WriteInt(one.Initial);
        to.WriteString(one.Written);
        to.WriteInts(one.Reads);
    }

    static void WriteHome(ByteWriter to, int number, Home? home)
    {
        to.WriteInt(number);
        to.WriteBool(home != null);
        if (home is not { } from) return;
        to.WriteInt(from.File);
        to.WriteInt(from.Start);
    }

    static void WriteExternal(ByteWriter to, int number, External external)
    {
        to.WriteInt(number);
        to.WriteString(external.Name);
        to.WriteBool(external.IsRuntime);
        WriteTypes(to, external.Parameters);
        WriteType(to, external.Result);
    }

    static void WriteRoutine(ByteWriter to, int number, Routine function)
    {
        to.WriteInt(number);
        to.WriteString(function.Name);
        WriteLocals(to, function.Registers);
        to.WriteInt(function.ParameterCount);
        WriteType(to, function.Result);
        to.WriteInt(function.Instructions.Count);
        foreach (var instruction in function.Instructions) WriteInstruction(to, instruction);
        to.WriteInt(function.Places.Count);
        foreach (var place in function.Places)
        {
            to.WriteInt(place.Start);
            to.WriteInt(place.End);
        }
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

    // ---- Instructions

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
            case NewFilledOp x: WriteThree(to, 30, x.Into, x.Item, x.Count); break;
            case NewStringOp x:
                to.WriteInt(31);
                to.WriteInt(x.Into);
                to.WriteInts(x.Pieces);
                break;
            case NewFuncOp x:
                WriteTwo(to, 32, x.Into, x.Function);
                to.WriteInts(x.Keeps);
                break;
            case IsCaseOp x: WriteThree(to, 33, x.Into, x.Union, x.Case); break;
            case EnumNumberOp x: WriteTwo(to, 34, x.Into, x.Of); break;
            case AsInterfaceOp x: WriteTwo(to, 35, x.Into, x.Object); break;
            case CallOp x:
                WriteTwo(to, 36, x.Into, x.Function);
                to.WriteInts(x.Arguments);
                break;
            case CallExternalOp x:
                WriteTwo(to, 37, x.Into, x.External);
                to.WriteInts(x.Arguments);
                break;
            case CallInterfaceOp x:
                WriteThree(to, 38, x.Into, x.Object, x.Method);
                to.WriteInts(x.Arguments);
                break;
            case CallFuncOp x:
                WriteTwo(to, 39, x.Into, x.Func);
                to.WriteInts(x.Arguments);
                break;
            case JumpOp x:
                to.WriteInt(40);
                to.WriteInt(x.To);
                break;
            case JumpIfOp x:
                to.WriteInt(41);
                to.WriteInt(x.Condition);
                to.WriteBool(x.Wanted);
                to.WriteInt(x.To);
                break;
            case SwitchOp x:
                to.WriteInt(42);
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
                to.WriteInt(43);
                to.WriteInt(x.Value);
                break;
            case StopOp x:
                to.WriteInt(44);
                to.WriteInt(x.Text);
                break;
        }
    }

    // ---- The plan of a reload

    static void WritePlan(ByteWriter to, Plan plan)
    {
        to.WriteInts(plan.Again);
        to.WriteInt(plan.Types.Count);
        foreach (var one in plan.Types)
        {
            WriteType(to, one.Type);
            WriteChange(to, one.Change);
        }
        to.WriteInt(plan.Rehashes.Count);
        foreach (var one in plan.Rehashes)
        {
            WriteType(to, one.Class);
            to.WriteInt(one.Function);
        }
        to.WriteInt(plan.Notes.Count);
        foreach (var note in plan.Notes) to.WriteString(note);
    }

    // A case that holds only the reason.
    static void WriteWhy(ByteWriter to, int number, string why)
    {
        to.WriteInt(number);
        to.WriteString(why);
    }

    static void WriteChange(ByteWriter to, Change change)
    {
        switch (change)
        {
            case Lost x: WriteWhy(to, 0, x.Why); break;
            case Gone x: WriteWhy(to, 1, x.Why); break;
            case EnumPlan x:
                to.WriteInt(2);
                to.WriteInt(x.Names.Count);
                foreach (var name in x.Names) WriteNamePlan(to, name);
                break;
            case ValuePlan x:
                to.WriteInt(3);
                to.WriteInt(x.Parts.Count);
                foreach (var part in x.Parts) WritePartPlan(to, part);
                break;
            case UnionPlan x:
                to.WriteInt(4);
                to.WriteInt(x.Cases.Count);
                foreach (var one in x.Cases) WriteCasePlan(to, one);
                break;
            case ClassPlan x:
                to.WriteInt(5);
                to.WriteInts(x.AsMade);
                break;
            case InterfacePlan x:
                to.WriteInt(6);
                to.WriteInt(x.Refusals.Count);
                foreach (var refusal in x.Refusals) WriteWhy(to, refusal.Class.Number, refusal.Why);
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
